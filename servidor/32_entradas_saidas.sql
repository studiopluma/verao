-- ============================================================================
--  Entradas/Saídas — fluxo de caixa do escritório (0.9.x)
--
--  Cada linha é um lançamento: dinheiro que entrou (honorário, adiantamento)
--  ou saiu (despesa, boleto, conta). A maior parte chega automaticamente pelo
--  robô de WhatsApp que lê comprovante de Pix/boleto/conta e confirma com a
--  pessoa antes de gravar (ver n8n) — por isso a coluna `origem` e o registro
--  do texto lido, que serve de trilha caso precise conferir depois.
--
--  Rode depois do 31_lead_pasta_local.sql. Pode rodar mais de uma vez.
-- ============================================================================

create table if not exists entradas_saidas (
    id                uuid primary key default gen_random_uuid(),
    empresa_id        uuid not null references empresa(id) on delete cascade,

    tipo              text not null check (tipo in ('entrada', 'saida')),
    valor             numeric not null,
    descricao         text not null default '',

    -- Quem pagou (numa entrada) ou quem recebeu (numa saída). Pode faltar
    -- quando o lançamento é digitado à mão sem essa informação.
    nome_contraparte  text,
    banco_origem      text,
    data_transacao    date,

    -- 'manual' (digitado na tela) ou 'whatsapp' (lido de comprovante).
    -- texto_ocr só existe na segunda: é o texto bruto que a Azure leu do
    -- comprovante, guardado para conferência caso a leitura tenha errado algo.
    origem            text not null default 'manual' check (origem in ('manual', 'whatsapp')),
    texto_ocr         text,

    criado_em         timestamptz not null default now()
);

create index if not exists ix_entradas_saidas_empresa on entradas_saidas (empresa_id, data_transacao);

-- ---------------------------------------------------------------------------
--  Regras de acesso
-- ---------------------------------------------------------------------------

alter table entradas_saidas enable row level security;

-- Uso normal pela equipe: mesma regra simples de sempre. "to authenticated"
-- é obrigatório aqui — sem ele, essa regra também seria avaliada para o
-- n8n_lancamentos (regra sem "to" vale para qualquer papel), que não tem
-- permissão de chamar empresa_do_usuario() e travaria com "permission
-- denied for function" mesmo o INSERT dele estando certo.
drop policy if exists entradas_saidas_do_escritorio on entradas_saidas;
create policy entradas_saidas_do_escritorio on entradas_saidas
    for all
    to authenticated
    using (empresa_id = empresa_do_usuario())
    with check (empresa_id = empresa_do_usuario());

grant select, insert, update, delete on entradas_saidas to authenticated;

-- ---------------------------------------------------------------------------
--  Usuário restrito para o robô de WhatsApp (n8n)
--
--  Não usa a service_role (proibida neste projeto — ver "Antes de qualquer
--  coisa" no CLAUDE.md). Em vez disso, um usuário de banco que só sabe
--  inserir nesta tabela, e só para o escritório do Escritório de Exemplo — nunca lê,
--  nunca apaga, não enxerga nenhuma outra tabela.
--
--  A senha abaixo só serve para inserir linha nesta tabela, para esta
--  empresa — não lê, não apaga, não vê nenhuma outra tabela. Ainda assim,
--  troque por outra sua se preferir, editando esta linha antes de rodar.
-- ---------------------------------------------------------------------------

do $$
begin
    if not exists (select 1 from pg_roles where rolname = 'n8n_lancamentos') then
        create role n8n_lancamentos login password 'TROQUE-ESTA-SENHA';
    end if;
end $$;

grant usage on schema public to n8n_lancamentos;

drop policy if exists entradas_saidas_robo_whatsapp on entradas_saidas;
create policy entradas_saidas_robo_whatsapp on entradas_saidas
    for insert
    to n8n_lancamentos
    with check (empresa_id = '00000000-0000-0000-0000-000000000000'::uuid); -- ESCRITORIO DE EXEMPLO

grant insert on entradas_saidas to n8n_lancamentos;

-- O node de Insert do n8n sempre pede "RETURNING *" depois de gravar, pra
-- devolver a linha criada — e isso exige SELECT na tabela mesmo sendo parte
-- de um INSERT, senão o Postgres recusa a instrução inteira antes de gravar
-- qualquer coisa. Sem essa permissão, o INSERT nunca funciona pelo n8n.
grant select on entradas_saidas to n8n_lancamentos;

drop policy if exists entradas_saidas_robo_whatsapp_leitura on entradas_saidas;
create policy entradas_saidas_robo_whatsapp_leitura on entradas_saidas
    for select
    to n8n_lancamentos
    using (empresa_id = '00000000-0000-0000-0000-000000000000'::uuid); -- ESCRITORIO DE EXEMPLO

-- ---------------------------------------------------------------------------
--  Sincronismo — mesmo mecanismo genérico de sempre
-- ---------------------------------------------------------------------------

alter table entradas_saidas add column if not exists atualizado_em timestamptz
    not null default now();

create index if not exists ix_entradas_saidas_atualizado on entradas_saidas (empresa_id, atualizado_em);

drop trigger if exists entradas_saidas_marcar on entradas_saidas;
create trigger entradas_saidas_marcar before insert or update on entradas_saidas
    for each row execute function marcar_atualizacao();

drop trigger if exists entradas_saidas_removido on entradas_saidas;
create trigger entradas_saidas_removido after delete on entradas_saidas
    for each row execute function anotar_remocao();

do $$
begin
    if not exists (
        select 1 from pg_publication_tables
         where pubname = 'supabase_realtime'
           and schemaname = 'public'
           and tablename = 'entradas_saidas')
    then
        alter publication supabase_realtime add table entradas_saidas;
    end if;
end $$;
