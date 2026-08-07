-- ============================================================================
--  Sincronismo contínuo: saber o que mudou e o que sumiu
--
--  Até aqui, atualizar era apagar o espelho local e trazer tudo de novo. Isso
--  serve para a primeira carga e para pouco mais: com duas pessoas no mesmo
--  quadro, refazer o banco inteiro de minuto em minuto é desperdício, e — pior
--  — apagar o local antes de baixar destrói qualquer coisa que ainda não tenha
--  subido.
--
--  Para baixar só o que mudou, o servidor precisa responder duas perguntas que
--  hoje ele não sabe responder:
--
--    1. "Quais linhas mudaram depois de tal momento?"
--       Resolve-se com uma coluna atualizado_em mantida por gatilho. Por
--       gatilho, e não pelo aplicativo, porque o aplicativo esquece — e uma
--       gravação feita pelo painel do Supabase também precisa contar.
--
--    2. "O que foi apagado depois de tal momento?"
--       Esta é a difícil: linha apagada não deixa vestígio. Sem rastro, uma
--       exclusão feita por um colega nunca chegaria nas outras máquinas — a
--       tarefa continuaria no quadro de todo mundo, para sempre. Por isso um
--       gatilho de exclusão anota o que sumiu numa tabela à parte.
--
--  Pode rodar mais de uma vez sem estragar nada.
-- ============================================================================

-- ---------------------------------------------------------------------------
--  1. Quando cada linha mudou pela última vez
-- ---------------------------------------------------------------------------

create or replace function marcar_atualizacao()
returns trigger language plpgsql as $$
begin
    new.atualizado_em := now();
    return new;
end $$;

do $$
declare
    t text;
begin
    foreach t in array array[
        'membro', 'contato', 'projeto', 'coluna', 'tarefa',
        'checklist_item', 'dia_sem_trabalho', 'config'
    ]
    loop
        execute format(
            'alter table %I add column if not exists atualizado_em timestamptz
                 not null default now()', t);

        -- Índice composto: a consulta é sempre "da minha empresa, depois de tal
        -- momento". Sem ele, cada sincronismo varreria a tabela inteira.
        execute format(
            'create index if not exists ix_%s_atualizado on %I (empresa_id, atualizado_em)',
            t, t);

        execute format('drop trigger if exists %s_marcar on %I', t, t);
        execute format(
            'create trigger %s_marcar before insert or update on %I
                 for each row execute function marcar_atualizacao()', t, t);
    end loop;
end $$;

-- ---------------------------------------------------------------------------
--  2. Rastro do que foi apagado
-- ---------------------------------------------------------------------------

--  Sem chave estrangeira para empresa, de propósito. Apagar um escritório
--  cascateia para as tabelas de dados, e cada exclusão dispara este gatilho —
--  que tentaria gravar aqui uma linha apontando para o escritório que está
--  justamente sendo apagado. A chave estrangeira recusa, e a remoção inteira
--  falha. Testado: era o único caso que quebrava.
--
--  O preço é rastro órfão quando um escritório some. É pouco, e a limpeza lá
--  embaixo o recolhe.
create table if not exists removido (
    empresa_id  uuid not null,
    tabela      text not null,
    linha_id    uuid not null,
    em          timestamptz not null default now(),
    primary key (empresa_id, tabela, linha_id)
);

alter table removido drop constraint if exists removido_empresa_id_fkey;

create index if not exists ix_removido_empresa on removido (empresa_id, em);

create or replace function anotar_remocao()
returns trigger language plpgsql security definer set search_path = public as $$
begin
    insert into removido (empresa_id, tabela, linha_id)
    values (old.empresa_id, tg_table_name, old.id)
    on conflict (empresa_id, tabela, linha_id) do update set em = now();

    return old;
end $$;

do $$
declare
    t text;
begin
    foreach t in array array[
        'membro', 'contato', 'projeto', 'coluna', 'tarefa',
        'checklist_item', 'dia_sem_trabalho', 'config'
    ]
    loop
        execute format('drop trigger if exists %s_removido on %I', t, t);
        execute format(
            'create trigger %s_removido after delete on %I
                 for each row execute function anotar_remocao()', t, t);
    end loop;
end $$;

-- O rastro segue a mesma regra de todo o resto: cada escritório vê o seu.
alter table removido enable row level security;

drop policy if exists removido_da_empresa on removido;
create policy removido_da_empresa on removido
    for select using (empresa_id = empresa_do_usuario());

-- Ninguém escreve aqui pela API: quem escreve é o gatilho, que roda com
-- privilégio. Sem insert, update ou delete, não há como forjar uma exclusão
-- no escritório alheio nem apagar o rastro da própria.
revoke all on removido from anon, authenticated;
grant select on removido to authenticated;

-- ---------------------------------------------------------------------------
--  3. Limpeza do rastro
-- ---------------------------------------------------------------------------
--
--  O rastro cresce para sempre se ninguém o varrer. Noventa dias é folga
--  larga: uma máquina que ficou mais que isso sem abrir faz carga completa de
--  novo, e aí não precisa do rastro. Chamar isto é opcional — de tempos em
--  tempos, pelo painel.

create or replace function limpar_rastro_antigo()
returns bigint language plpgsql security definer set search_path = public as $$
declare
    apagados bigint;
begin
    delete from removido
     where em < now() - interval '90 days'
        or empresa_id not in (select id from empresa);

    get diagnostics apagados = row_count;
    return apagados;
end $$;

revoke all on function limpar_rastro_antigo() from public, anon, authenticated;
