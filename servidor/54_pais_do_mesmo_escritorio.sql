-- ============================================================================
--  54 — Toda referência tem de apontar para um registro DO MESMO escritório (1.0)
--
--  O defeito (achado em 13/11, antes de vender o acesso):
--      As regras de acesso de cada tabela conferem só "empresa_id = o meu". Uma linha com o MEU
--      empresa_id podia apontar para um registro de OUTRO escritório (tarefa -> projeto, tarefa ->
--      coluna, registro_tempo -> tarefa, checklist_item -> tarefa, projeto -> contato...). A chave
--      estrangeira só confere que o registro EXISTE, e confere ignorando as regras de acesso.
--      Precisa saber o UUID do alheio (não dá para adivinhar), mas um escritório poderia, com uma
--      linha plantada, travar a exclusão de uma coluna de outro, ou fazer o outro ver dado seu.
--      Provado por .previa/sondar_referencias.py. Hoje NÃO há nenhuma linha cruzada no servidor.
--
--  A correção: um gatilho GENÉRICO, instalado em toda tabela que tem empresa_id e uma chave
--  estrangeira para outra tabela que também tem empresa_id. Ele confere, depois de gravar a linha,
--  que o registro apontado tem o mesmo empresa_id; se não tiver, recusa com 23503 (violação de
--  chave estrangeira — o aplicativo trata como recusa DEFINITIVA, desfaz e avisa, ver CLAUDE.md).
--
--  Por que gatilho e não reescrever cada política: as políticas já aplicadas não se reescrevem, e
--  uma lista escrita à mão esquece a tabela que nascer amanhã. O gatilho é gerado a partir das
--  chaves estrangeiras que EXISTEM (pg_constraint). Tabela nova com chave estrangeira: rode
--      select instalar_conferencia_de_pais();
--  no fim da migração dela (é idempotente).
--
--  Decisões que não se enxergam no código:
--   * AFTER, não BEFORE: um lote que traz pai e filho no mesmo comando (tarefa com depende_de na
--     mesma tabela) só enxerga o pai depois de gravado. A chave estrangeira também confere no fim.
--   * SECURITY DEFINER com search_path fixo: o gatilho precisa ver o pai de verdade, mesmo o que
--     as regras de acesso escondem de quem grava (o ponto é justamente pegar o pai de fora). A
--     mensagem de erro é a mesma para "pai de outro escritório" e "pai que não existe": não revela
--     que o UUID existe em outro lugar.
--   * Na ALTERAÇÃO só se confere a coluna que MUDOU (ou o empresa_id): linha antiga que um dia
--     tenha ficado cruzada não impede de editar um título.
--   * FICAM DE FORA, de propósito: pai = empresa e pai = perfil (perfil muda de escritório; a
--     pessoa que criou algo continua sendo ela), e sugestao_voto (voto atravessa escritórios: a
--     tabela Sugestões é a única lista compartilhada, ver CLAUDE.md).
--
--  Rodar ANTES do aplicativo? Não precisa: nenhuma coluna nova. Aplicativo antigo continua
--  funcionando, e só deixa de conseguir gravar a referência cruzada que ninguém legítimo faz.
--
--  Para desfazer:
--      select desinstalar_conferencia_de_pais();
--      drop function instalar_conferencia_de_pais(), desinstalar_conferencia_de_pais(), conferir_pais_do_escritorio();
--
--  Pode rodar mais de uma vez.
-- ============================================================================

create or replace function conferir_pais_do_escritorio()
returns trigger
language plpgsql
security definer
set search_path = public, pg_temp
as $$
declare
    i      integer := 0;
    coluna text;
    pai    text;
    col_pai text;
    novo   uuid;
    velho  uuid;
    dono   uuid;
begin
    -- Os argumentos vêm em trios: coluna do filho, tabela pai, coluna do pai.
    while i < TG_NARGS loop
        coluna  := TG_ARGV[i];
        pai     := TG_ARGV[i + 1];
        col_pai := TG_ARGV[i + 2];
        i := i + 3;

        novo := nullif(to_jsonb(NEW) ->> coluna, '')::uuid;
        if novo is null then continue; end if;

        if TG_OP = 'UPDATE' then
            velho := nullif(to_jsonb(OLD) ->> coluna, '')::uuid;
            if velho is not distinct from novo and OLD.empresa_id is not distinct from NEW.empresa_id then
                continue;
            end if;
        end if;

        execute format('select empresa_id from %I where %I = $1', pai, col_pai) into dono using novo;

        if dono is distinct from NEW.empresa_id then
            raise exception 'Referência inválida: % em % não aponta para um registro deste escritório.', coluna, TG_TABLE_NAME
                using errcode = '23503';
        end if;
    end loop;

    return null;   -- gatilho AFTER: o valor devolvido é ignorado
end;
$$;

-- Ninguém chama isto à mão: só o gatilho.
revoke all on function conferir_pais_do_escritorio() from public, anon, authenticated;


create or replace function instalar_conferencia_de_pais()
returns integer
language plpgsql
security definer
set search_path = public, pg_temp
as $$
declare
    t         record;
    argumentos text;
    quantas   integer := 0;
begin
    for t in
        select c.conrelid::regclass::text as tabela,
               string_agg(quote_literal(a.attname) || ',' || quote_literal(c.confrelid::regclass::text) || ',' || quote_literal(af.attname),
                          ',' order by a.attname) as args
        from pg_constraint c
        join pg_attribute a  on a.attrelid  = c.conrelid  and a.attnum  = c.conkey[1]
        join pg_attribute af on af.attrelid = c.confrelid and af.attnum = c.confkey[1]
        where c.contype = 'f'
          and c.connamespace = 'public'::regnamespace
          and array_length(c.conkey, 1) = 1
          and c.confrelid::regclass::text not in ('empresa', 'perfil')
          and c.conrelid::regclass::text <> 'sugestao_voto'
          and exists (select 1 from pg_attribute x where x.attrelid = c.conrelid  and x.attname = 'empresa_id' and not x.attisdropped)
          and exists (select 1 from pg_attribute x where x.attrelid = c.confrelid and x.attname = 'empresa_id' and not x.attisdropped)
        group by c.conrelid
    loop
        execute format('drop trigger if exists conferir_pais_do_escritorio on %s', t.tabela);
        execute format(
            'create trigger conferir_pais_do_escritorio after insert or update on %s '
            'for each row execute function conferir_pais_do_escritorio(%s)',
            t.tabela, t.args);
        quantas := quantas + 1;
    end loop;
    return quantas;
end;
$$;

revoke all on function instalar_conferencia_de_pais() from public, anon, authenticated;


create or replace function desinstalar_conferencia_de_pais()
returns void
language plpgsql
security definer
set search_path = public, pg_temp
as $$
declare t record;
begin
    for t in
        select event_object_table as tabela
        from information_schema.triggers
        where trigger_schema = 'public' and trigger_name = 'conferir_pais_do_escritorio'
        group by 1
    loop
        execute format('drop trigger if exists conferir_pais_do_escritorio on %I', t.tabela);
    end loop;
end;
$$;

revoke all on function desinstalar_conferencia_de_pais() from public, anon, authenticated;

select instalar_conferencia_de_pais();
