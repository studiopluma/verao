-- ============================================================================
--  Financeiro — base de cálculo da precificação (0.8.0)
--
--  Ponte entre o custo por hora (VHT) e o preço por metro quadrado, descrita
--  em claude/verao-financeiro-precificacao-base.md. Duas famílias de dados
--  bem separadas, porque a sensibilidade é diferente:
--
--  1. Custo Fixo Inicial (Passos 1 a 4 da calculadora): custos mensais,
--     produtividade da equipe, pedágio e markup. É dinheiro — pró-labore,
--     salário, o que cada pessoa "vale" por hora embutido no rateio. Só
--     administrador vê, pela mesma razão que já valeu para `valor_hora` em
--     `membro`: hoje qualquer membro lê a tabela inteira, e isto aqui é o
--     mesmo problema um nível acima.
--
--  2. Tipo de Projeto e o fator m²/hora: não é dinheiro, é produtividade.
--     Fica visível a qualquer membro — é o que faz sentido mostrar a
--     sugestão automática sem reabrir a discussão de permissão.
--
--  Rode depois do 14_perfil_so_nome.sql. Pode rodar mais de uma vez.
-- ============================================================================

-- ---------------------------------------------------------------------------
--  1. Tipo de Projeto — o catálogo que o financeiro e o futuro formulário
--     público de precificação (Precificador/) vão compartilhar.
-- ---------------------------------------------------------------------------

create table if not exists tipo_projeto (
    id                           uuid primary key default gen_random_uuid(),
    empresa_id                   uuid not null references empresa(id) on delete cascade,
    nome                         text not null,

    -- O que está em uso agora. Só muda quando alguém aplica a sugestão.
    fator_m2_hora                numeric not null default 0,

    -- O que o histórico de projetos concluídos indicaria, se recalibrasse
    -- agora. Nulo enquanto não houver projetos concluídos o bastante deste
    -- tipo. Nunca aplicado sozinho — ver "tipo_projeto_fator_historico".
    fator_sugerido               numeric,
    fator_sugerido_amostra       int not null default 0,
    fator_sugerido_calculado_em  timestamptz,

    ativo                        boolean not null default true,
    criado_em                    timestamptz not null default now()
);

create index if not exists ix_tipo_projeto_empresa on tipo_projeto (empresa_id);

-- Registro de cada troca do fator vigente. Existe para responder "por que o
-- orçamento de julho e o de outubro deram valores diferentes" sem depender
-- de memória. Só cresce: não há política de update nem de delete.
create table if not exists tipo_projeto_fator_historico (
    id               uuid primary key default gen_random_uuid(),
    empresa_id       uuid not null references empresa(id) on delete cascade,
    tipo_projeto_id  uuid not null references tipo_projeto(id) on delete cascade,
    fator_anterior   numeric,
    fator_novo       numeric not null,
    aplicado_em      timestamptz not null default now()
);

create index if not exists ix_fator_historico_tipo on tipo_projeto_fator_historico (tipo_projeto_id, aplicado_em);

-- ---------------------------------------------------------------------------
--  2. Projeto ganha tipo e área construída
-- ---------------------------------------------------------------------------

alter table projeto add column if not exists tipo_projeto_id uuid
    references tipo_projeto(id) on delete set null;

-- Começa com a estimativa usada para orçar; corrigível a qualquer momento,
-- e o uso esperado é corrigir para a área real quando o projeto termina —
-- é o que a recalibração do fator vai medir.
alter table projeto add column if not exists area_construida numeric;

-- ---------------------------------------------------------------------------
--  3. Custo Fixo Inicial — as quatro peças da calculadora, uma tabela cada
-- ---------------------------------------------------------------------------

-- Passo 1: custos fixos mensais (aluguel, pró-labore, salários, licenças...).
create table if not exists custo_fixo_item (
    id            uuid primary key default gen_random_uuid(),
    empresa_id    uuid not null references empresa(id) on delete cascade,
    descricao     text not null,
    valor_mensal  numeric not null default 0,
    ordem         int not null default 0
);

-- Passo 2: quem compõe as horas produtivas, e a que ritmo.
create table if not exists linha_produtividade (
    id                  uuid primary key default gen_random_uuid(),
    empresa_id          uuid not null references empresa(id) on delete cascade,

    -- Opcional: quando aponta para o cadastro de equipe, o nome vem de lá.
    -- Fica solto quando a pessoa não quer (ou não pode) ligar as duas coisas.
    membro_id           uuid references membro(id) on delete set null,
    nome                text not null default '',

    jornada_horas_dia   numeric not null default 8,
    dias_semana         int not null default 5,
    produtividade_pct   numeric not null default 100,
    ordem               int not null default 0
);

-- Passo 3: horas de pedágio — o que acontece em todo e qualquer projeto.
create table if not exists pedagio_item (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,
    nome        text not null,
    horas       numeric not null default 0,
    ordem       int not null default 0
);

-- Passo 4: markup. Uma linha só por empresa.
create table if not exists precificacao_config (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,
    markup      numeric not null default 2.0,
    constraint precificacao_config_unica unique (empresa_id)
);

-- ---------------------------------------------------------------------------
--  4. Regras de acesso
-- ---------------------------------------------------------------------------

alter table tipo_projeto                enable row level security;
alter table tipo_projeto_fator_historico enable row level security;
alter table custo_fixo_item             enable row level security;
alter table linha_produtividade         enable row level security;
alter table pedagio_item                enable row level security;
alter table precificacao_config         enable row level security;

-- Tipo de Projeto: qualquer um do escritório lê e usa para orçar; só
-- administrador cria, edita ou apaga — mudar o fator é decisão de negócio.
drop policy if exists tipo_projeto_ler on tipo_projeto;
create policy tipo_projeto_ler on tipo_projeto
    for select using (empresa_id = empresa_do_usuario());

drop policy if exists tipo_projeto_criar on tipo_projeto;
create policy tipo_projeto_criar on tipo_projeto
    for insert with check (empresa_id = empresa_do_usuario() and usuario_e_admin());

drop policy if exists tipo_projeto_atualizar on tipo_projeto;
create policy tipo_projeto_atualizar on tipo_projeto
    for update using (empresa_id = empresa_do_usuario() and usuario_e_admin())
    with check (empresa_id = empresa_do_usuario() and usuario_e_admin());

drop policy if exists tipo_projeto_apagar on tipo_projeto;
create policy tipo_projeto_apagar on tipo_projeto
    for delete using (empresa_id = empresa_do_usuario() and usuario_e_admin());

-- Histórico: todo mundo lê a trilha, só administrador grava — e ninguém
-- altera ou apaga uma linha já gravada (nenhuma política cobre essas ações).
drop policy if exists fator_historico_ler on tipo_projeto_fator_historico;
create policy fator_historico_ler on tipo_projeto_fator_historico
    for select using (empresa_id = empresa_do_usuario());

drop policy if exists fator_historico_inserir on tipo_projeto_fator_historico;
create policy fator_historico_inserir on tipo_projeto_fator_historico
    for insert with check (empresa_id = empresa_do_usuario() and usuario_e_admin());

-- Custo Fixo Inicial inteiro: só administrador, em qualquer operação —
-- mesma regra dos quatro, escrita uma vez.
do $$
declare
    t text;
begin
    foreach t in array array[
        'custo_fixo_item', 'linha_produtividade', 'pedagio_item', 'precificacao_config'
    ]
    loop
        execute format('drop policy if exists %I_so_admin on %I', t, t);
        execute format(
            'create policy %I_so_admin on %I
                 for all
                 using (empresa_id = empresa_do_usuario() and usuario_e_admin())
                 with check (empresa_id = empresa_do_usuario() and usuario_e_admin())', t, t);
    end loop;
end $$;

-- ---------------------------------------------------------------------------
--  5. Permissões de tabela — política de linha só entra em cena depois
-- ---------------------------------------------------------------------------

grant select, insert, update, delete on
    tipo_projeto, custo_fixo_item, linha_produtividade, pedagio_item, precificacao_config
to authenticated;

grant select, insert on tipo_projeto_fator_historico to authenticated;

-- ---------------------------------------------------------------------------
--  6. Sincronismo — mesmo mecanismo genérico de sempre
-- ---------------------------------------------------------------------------

do $$
declare
    t text;
begin
    foreach t in array array[
        'tipo_projeto', 'tipo_projeto_fator_historico',
        'custo_fixo_item', 'linha_produtividade', 'pedagio_item', 'precificacao_config'
    ]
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
