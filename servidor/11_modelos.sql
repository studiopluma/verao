-- ============================================================================
--  Modelos de projeto, e a etapa da tarefa
--
--  Um modelo é uma lista de tarefas pronta — "projeto arquitetônico completo",
--  "legalização", "paisagismo" — com o checklist de cada uma. Aplicar um
--  modelo a um projeto cria todas as tarefas de uma vez.
--
--  Junto vem um conceito que faltava: a ETAPA. Os modelos do escritório já são
--  organizados assim ("Comercial e Contratação", "Levantamento", "Anteprojeto")
--  e sem esse campo aplicar um modelo despejaria trinta tarefas soltas numa
--  coluna só. A etapa é do trabalho, não do quadro: uma tarefa continua andando
--  de "a fazer" até "concluído" sem nunca mudar de etapa.
--
--  Rode depois do 10_tempo_real.sql. Pode rodar mais de uma vez.
-- ============================================================================

-- ---------------------------------------------------------------------------
--  1. A etapa da tarefa
-- ---------------------------------------------------------------------------

alter table tarefa add column if not exists etapa text not null default '';

-- ---------------------------------------------------------------------------
--  2. O modelo
-- ---------------------------------------------------------------------------

create table if not exists modelo (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,
    nome        text not null,
    descricao   text not null default '',
    criado_em   timestamptz not null default now()
);

create index if not exists ix_modelo_empresa on modelo (empresa_id);

-- As tarefas do modelo. São parecidas com tarefa, mas não são tarefa: não têm
-- data, responsável nem coluna de destino. O que elas guardam é a receita —
-- quanto tempo leva e o que precisa vir antes.
create table if not exists modelo_tarefa (
    id           uuid primary key default gen_random_uuid(),
    empresa_id   uuid not null references empresa(id) on delete cascade,
    modelo_id    uuid not null references modelo(id) on delete cascade,
    etapa        text not null default '',
    titulo       text not null,
    descricao    text not null default '',
    prioridade   int not null default 1,
    duracao_dias int not null default 1,
    folga_dias   int not null default 0,

    -- Aponta para outra tarefa do mesmo modelo. Sem "on delete cascade" de
    -- propósito: apagar a anterior não pode levar junto a seguinte, só
    -- desfazer o vínculo.
    depende_de   uuid references modelo_tarefa(id) on delete set null,

    ordem        int not null default 0
);

create index if not exists ix_modelo_tarefa_modelo on modelo_tarefa (modelo_id, ordem);

create table if not exists modelo_item (
    id               uuid primary key default gen_random_uuid(),
    empresa_id       uuid not null references empresa(id) on delete cascade,
    modelo_tarefa_id uuid not null references modelo_tarefa(id) on delete cascade,
    texto            text not null,
    ordem            int not null default 0
);

create index if not exists ix_modelo_item_tarefa on modelo_item (modelo_tarefa_id, ordem);

-- ---------------------------------------------------------------------------
--  3. Mesma regra de sempre: cada escritório vê o seu
-- ---------------------------------------------------------------------------

do $$
declare
    t text;
begin
    foreach t in array array['modelo', 'modelo_tarefa', 'modelo_item']
    loop
        execute format('alter table %I enable row level security', t);

        execute format('drop policy if exists %s_da_empresa on %I', t, t);
        execute format(
            'create policy %s_da_empresa on %I
                 for all using (empresa_id = empresa_do_usuario())
                 with check (empresa_id = empresa_do_usuario())', t, t);

        execute format(
            'grant select, insert, update, delete on %I to authenticated', t);
        execute format('revoke all on %I from anon', t);
    end loop;
end $$;

-- ---------------------------------------------------------------------------
--  4. Entram no sincronismo como todas as outras
-- ---------------------------------------------------------------------------

do $$
declare
    t text;
begin
    foreach t in array array['modelo', 'modelo_tarefa', 'modelo_item']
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
