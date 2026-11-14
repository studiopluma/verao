-- ============================================================================
--  Acompanhamento vira Kanban — o CRM
--
--  "briefing_resposta" não pode virar o cartão do quadro sozinha: o
--  comentário de 18_briefing_publicacao.sql já avisava disso ("não precisa
--  nem deve virar a tabela 'lead' em si") — ela é só o que o visitante
--  anônimo enviou, gravada por uma função pública, sem coluna de etapa nem
--  de posição. O quadro precisa de uma segunda tabela, escrita pelo próprio
--  escritório, que liga cada resposta a uma etapa do funil.
--
--  "coluna_crm" é do mesmo formato de "coluna" (Tarefas), mas é uma tabela
--  própria — os dois quadros não compartilham raia: mover um lead de etapa
--  não pode empurrar uma tarefa de projeto para outra coluna sem querer.
-- ============================================================================

create table if not exists coluna_crm (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,
    nome        text not null,
    ordem       int not null default 0
);

create table if not exists lead_crm (
    id                     uuid primary key default gen_random_uuid(),
    empresa_id             uuid not null references empresa(id) on delete cascade,
    briefing_resposta_id   uuid not null references briefing_resposta(id) on delete cascade,
    coluna_id              uuid references coluna_crm(id) on delete set null,
    ordem                  int not null default 0,
    constraint lead_crm_unico unique (briefing_resposta_id)
);

alter table coluna_crm enable row level security;
alter table lead_crm   enable row level security;

drop policy if exists coluna_crm_da_empresa on coluna_crm;
create policy coluna_crm_da_empresa on coluna_crm
    for all using (empresa_id = empresa_do_usuario())
    with check (empresa_id = empresa_do_usuario());

drop policy if exists lead_crm_da_empresa on lead_crm;
create policy lead_crm_da_empresa on lead_crm
    for all using (empresa_id = empresa_do_usuario())
    with check (empresa_id = empresa_do_usuario());

grant select, insert, update, delete on coluna_crm, lead_crm to authenticated;

-- ---------------------------------------------------------------------------
--  Sincronismo — mesmo mecanismo genérico de sempre.
-- ---------------------------------------------------------------------------
do $$
declare
    t text;
begin
    foreach t in array array['coluna_crm', 'lead_crm']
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
