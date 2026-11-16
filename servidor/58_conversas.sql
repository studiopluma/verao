-- ============================================================================
--  58 — Conversas: chat da equipe, comentários de projeto e de tarefa (N1, 1.0)
--
--  Decisões do dono (13/11/2026, PLANO-1.0 seções 15 e 17): todos do escritório veem tudo;
--  dá para editar e apagar a PRÓPRIA mensagem; o administrador NÃO apaga a de outra pessoa;
--  menção (@pessoa); aviso de mensagem nova; 90 dias guardados no computador.
--
--  Duas tabelas:
--
--  mensagem          UMA tabela para as três conversas. `escopo` diz de onde ela é: 'geral' (o
--                    chat do escritório), 'projeto' ou 'tarefa' (a conversa presa ao item), com
--                    `projeto_id` ou `tarefa_id`. Assim há um componente de conversa só.
--  leitura_conversa  até onde CADA PESSOA leu CADA conversa (um marcador, e não uma linha por
--                    mensagem lida). "Não lidas" = mensagens de outras pessoas depois do marcador.
--                    Cada pessoa só enxerga e grava o PRÓPRIO marcador.
--
--  NADA É APAGADO DE VERDADE (mesma razão das Sugestões): o aviso de remoção do sincronismo é
--  por escritório, e uma linha sumida sem explicação confunde. Apagar marca `apagada` e
--  esvazia o texto ("mensagem apagada"); editar grava `editada_em` ("(editada)"), e quem
--  escreve esse instante é o SERVIDOR, não o relógio do computador.
--
--  O que o gatilho `mensagem_proteger` garante (e a tela não consegue desfazer): o autor muda
--  só o texto, as menções e o apagar. Não muda escritório, conversa, autor nem a data; mensagem
--  apagada não volta nem recebe texto; data no futuro (relógio errado) vira "agora".
--
--  ATENÇÃO (lições do 56 e do 54, as duas já custaram caro):
--   * as duas tabelas têm chave primária PRÓPRIA (`id`) e chaves estrangeiras para `perfil` e
--     `empresa`: chave composta aqui criaria um segundo caminho entre as duas e derrubaria a
--     entrada de todo mundo ("Could not embed...");
--   * `instalar_conferencia_de_pais()` roda no fim: a mensagem não pode apontar para projeto ou
--     tarefa de outro escritório.
--
--  Rodar ANTES do aplicativo que usa as conversas (o espelho pede estas tabelas). Versões
--  antigas não conhecem e continuam funcionando. Pode rodar mais de uma vez.
--
--  Para desfazer:  drop table if exists mensagem, leitura_conversa;
--  (e rodar de novo 53_fases_grupos_de_templates.sql, que recria tabelas_com_mudanca.)
-- ============================================================================

create table if not exists mensagem (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,
    escopo      text not null default 'geral',
    projeto_id  uuid references projeto(id) on delete cascade,
    tarefa_id   uuid references tarefa(id) on delete cascade,
    autor_id    uuid references perfil(id) on delete set null,
    texto       text not null default '',
    mencoes     text not null default '',      -- ids das pessoas mencionadas, separados por vírgula
    apagada     boolean not null default false,
    criada_em   timestamptz not null default now(),
    editada_em  timestamptz,
    constraint mensagem_escopo check (
        (escopo = 'geral'   and projeto_id is null     and tarefa_id is null) or
        (escopo = 'projeto' and projeto_id is not null and tarefa_id is null) or
        (escopo = 'tarefa'  and tarefa_id is not null  and projeto_id is null)),
    constraint mensagem_texto check (apagada or length(btrim(texto)) > 0),
    constraint mensagem_tamanho check (char_length(texto) <= 4000)
);

create index if not exists ix_mensagem_conversa on mensagem (empresa_id, escopo, projeto_id, tarefa_id, criada_em);

create table if not exists leitura_conversa (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,
    usuario_id  uuid not null references perfil(id) on delete cascade,
    conversa    text not null,                 -- 'geral', 'projeto:<id>' ou 'tarefa:<id>'
    lida_ate    timestamptz not null default now(),
    constraint leitura_conversa_unica unique (empresa_id, usuario_id, conversa)
);

alter table mensagem         enable row level security;
alter table leitura_conversa enable row level security;

-- ---------------------------------------------------------------------------
--  Regras de acesso
-- ---------------------------------------------------------------------------
-- Todo o escritório lê tudo. Só o AUTOR escreve e altera, e nunca se apaga a linha.
-- O INSERT confere o autor porque o aplicativo grava por upsert (INSERT ... ON CONFLICT): quando
-- a mensagem já existe, o Postgres confere a política de INSERT na linha proposta antes de cair no
-- UPDATE (mesma armadilha do 49).
drop policy if exists mensagem_ler on mensagem;
create policy mensagem_ler on mensagem
    for select to authenticated using (empresa_id = empresa_do_usuario());

drop policy if exists mensagem_escrever on mensagem;
create policy mensagem_escrever on mensagem
    for insert to authenticated
    with check (empresa_id = empresa_do_usuario() and autor_id = auth.uid());

drop policy if exists mensagem_alterar on mensagem;
create policy mensagem_alterar on mensagem
    for update to authenticated
    using (empresa_id = empresa_do_usuario() and autor_id = auth.uid())
    with check (empresa_id = empresa_do_usuario() and autor_id = auth.uid());

-- Só o PRÓPRIO marcador: ninguém vê até onde o colega leu.
drop policy if exists leitura_conversa_propria on leitura_conversa;
create policy leitura_conversa_propria on leitura_conversa
    for all to authenticated
    using (empresa_id = empresa_do_usuario() and usuario_id = auth.uid())
    with check (empresa_id = empresa_do_usuario() and usuario_id = auth.uid());

grant select, insert, update on mensagem to authenticated;
grant select, insert, update on leitura_conversa to authenticated;
revoke all on mensagem, leitura_conversa from anon;

-- ---------------------------------------------------------------------------
--  O que o autor pode mudar
-- ---------------------------------------------------------------------------
create or replace function mensagem_proteger()
returns trigger
language plpgsql
set search_path = public, pg_temp
as $$
begin
    -- Data no futuro (relógio do computador adiantado) vira agora: a ordem da conversa é de todos.
    if new.criada_em > now() + interval '10 minutes' then
        new.criada_em := now();
    end if;

    if tg_op = 'INSERT' then
        return new;
    end if;

    if new.empresa_id is distinct from old.empresa_id
       or new.escopo is distinct from old.escopo
       or new.projeto_id is distinct from old.projeto_id
       or new.tarefa_id is distinct from old.tarefa_id
       or new.autor_id is distinct from old.autor_id
       or new.criada_em is distinct from old.criada_em then
        raise exception 'Só o texto da mensagem pode ser alterado.' using errcode = '42501';
    end if;

    if old.apagada then
        if not new.apagada or new.texto <> '' then
            raise exception 'Uma mensagem apagada não volta.' using errcode = '42501';
        end if;
        return new;
    end if;

    if new.apagada then
        new.texto := '';
        new.mencoes := '';
    elsif new.texto is distinct from old.texto then
        new.editada_em := now();   -- quem escreve é o servidor
    end if;

    return new;
end;
$$;

drop trigger if exists mensagem_proteger on mensagem;
create trigger mensagem_proteger
    before insert or update on mensagem
    for each row execute function mensagem_proteger();

-- ---------------------------------------------------------------------------
--  Sincronismo — o mesmo mecanismo genérico das outras tabelas
-- ---------------------------------------------------------------------------
do $$
declare
    t text;
begin
    foreach t in array array['mensagem', 'leitura_conversa']
    loop
        execute format(
            'alter table %I add column if not exists atualizado_em timestamptz
                 not null default now()', t);

        execute format(
            'create index if not exists ix_%s_atualizado on %I (empresa_id, atualizado_em)',
            t, t);

        execute format('drop trigger if exists %s_marcar on %I', t, t);
        execute format(
            'create trigger %s_marcar before insert or update on %I
                 for each row execute function marcar_atualizacao()', t, t);

        execute format('drop trigger if exists %s_removido on %I', t, t);
        execute format(
            'create trigger %s_removido after delete on %I
                 for each row execute function anotar_remocao()', t, t);

        if not exists (
            select 1 from pg_publication_tables
             where pubname = 'supabase_realtime'
               and schemaname = 'public'
               and tablename = t)
        then
            execute format('alter publication supabase_realtime add table %I', t);
        end if;
    end loop;
end $$;

-- A mensagem não aponta para projeto ou tarefa de outro escritório (SQL 54).
select instalar_conferencia_de_pais();

-- ---------------------------------------------------------------------------
--  A pergunta única do sincronismo, agora com as duas tabelas novas
-- ---------------------------------------------------------------------------
create or replace function tabelas_com_mudanca(p_desde timestamptz)
returns table (tabela text, mudou boolean)
language sql
stable
as $$
    select 'coluna'::text, exists (select 1 from coluna where atualizado_em >= p_desde)
    union all select 'membro',                       exists (select 1 from membro where atualizado_em >= p_desde)
    union all select 'tipo_projeto',                 exists (select 1 from tipo_projeto where atualizado_em >= p_desde)
    union all select 'contato',                      exists (select 1 from contato where atualizado_em >= p_desde)
    union all select 'projeto',                      exists (select 1 from projeto where atualizado_em >= p_desde)
    union all select 'tarefa',                       exists (select 1 from tarefa where atualizado_em >= p_desde)
    union all select 'checklist_item',               exists (select 1 from checklist_item where atualizado_em >= p_desde)
    union all select 'registro_tempo',               exists (select 1 from registro_tempo where atualizado_em >= p_desde)
    union all select 'dia_sem_trabalho',             exists (select 1 from dia_sem_trabalho where atualizado_em >= p_desde)
    union all select 'config',                       exists (select 1 from config where atualizado_em >= p_desde)
    union all select 'modelo',                       exists (select 1 from modelo where atualizado_em >= p_desde)
    union all select 'modelo_tarefa',                exists (select 1 from modelo_tarefa where atualizado_em >= p_desde)
    union all select 'modelo_item',                  exists (select 1 from modelo_item where atualizado_em >= p_desde)
    union all select 'tipo_projeto_fator_historico', exists (select 1 from tipo_projeto_fator_historico where atualizado_em >= p_desde)
    union all select 'custo_fixo_item',              exists (select 1 from custo_fixo_item where atualizado_em >= p_desde)
    union all select 'linha_produtividade',          exists (select 1 from linha_produtividade where atualizado_em >= p_desde)
    union all select 'pedagio_item',                 exists (select 1 from pedagio_item where atualizado_em >= p_desde)
    union all select 'precificacao_config',          exists (select 1 from precificacao_config where atualizado_em >= p_desde)
    union all select 'chave_pix_membro',             exists (select 1 from chave_pix_membro where atualizado_em >= p_desde)
    union all select 'pagamento_membro',             exists (select 1 from pagamento_membro where atualizado_em >= p_desde)
    union all select 'briefing_resposta',            exists (select 1 from briefing_resposta where atualizado_em >= p_desde)
    union all select 'coluna_crm',                   exists (select 1 from coluna_crm where atualizado_em >= p_desde)
    union all select 'lead_crm',                     exists (select 1 from lead_crm where atualizado_em >= p_desde)
    union all select 'categoria_lancamento',         exists (select 1 from categoria_lancamento where atualizado_em >= p_desde)
    union all select 'entradas_saidas',              exists (select 1 from entradas_saidas where atualizado_em >= p_desde)
    union all select 'documento_modelo',             exists (select 1 from documento_modelo where atualizado_em >= p_desde)
    union all select 'documento_gerado',             exists (select 1 from documento_gerado where atualizado_em >= p_desde)
    union all select 'sugestao',                     exists (select 1 from sugestao where atualizado_em >= p_desde)
    union all select 'sugestao_voto',                exists (select 1 from sugestao_voto where atualizado_em >= p_desde)
    union all select 'solicitacao_tempo',            exists (select 1 from solicitacao_tempo where atualizado_em >= p_desde)
    union all select 'reuniao',                      exists (select 1 from reuniao where atualizado_em >= p_desde)
    union all select 'acompanhamento_projeto',       exists (select 1 from acompanhamento_projeto where atualizado_em >= p_desde)
    union all select 'modelo_grupo',                 exists (select 1 from modelo_grupo where atualizado_em >= p_desde)
    union all select 'projeto_fase',                 exists (select 1 from projeto_fase where atualizado_em >= p_desde)
    union all select 'mensagem',                     exists (select 1 from mensagem where atualizado_em >= p_desde)
    union all select 'leitura_conversa',             exists (select 1 from leitura_conversa where atualizado_em >= p_desde)
    union all select 'removido',                     exists (select 1 from removido where em >= p_desde)
$$;

revoke all on function tabelas_com_mudanca(timestamptz) from public, anon;
grant execute on function tabelas_com_mudanca(timestamptz) to authenticated;
