-- ============================================================================
--  GEA — esquema do servidor (Supabase / PostgreSQL)
--
--  Regra central: cada linha pertence a uma empresa, e ninguém enxerga linha
--  de empresa que não é a sua. Isso não é feito no aplicativo — é feito aqui,
--  no banco. A chave que o GEA.exe carrega é pública por natureza: qualquer
--  pessoa consegue extraí-la do executável. A segurança vem destas políticas.
-- ============================================================================

-- ---------------------------------------------------------------- empresa
create table if not exists empresa (
    id            uuid primary key default gen_random_uuid(),
    nome          text not null,
    cnpj          text not null default '',
    email         text not null default '',
    telefone      text not null default '',
    cep           text not null default '',
    logradouro    text not null default '',
    numero        text not null default '',
    complemento   text not null default '',
    bairro        text not null default '',
    cidade        text not null default '',
    uf            text not null default '',
    moeda         text not null default 'BRL',
    criado_em     timestamptz not null default now()
);

-- ----------------------------------------------------------------- perfil
--  Liga a conta de acesso (auth.users) a uma empresa. Um usuário pertence a
--  exatamente uma empresa.
create table if not exists perfil (
    id          uuid primary key,          -- mesmo id de auth.users
    empresa_id  uuid not null references empresa(id) on delete cascade,
    nome        text not null default '',
    email       text not null default '',
    admin       boolean not null default false,
    criado_em   timestamptz not null default now()
);

create index if not exists ix_perfil_empresa on perfil(empresa_id);

-- ---------------------------------------------------------------- convite
create table if not exists convite (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,
    email       text not null,
    codigo      text not null unique,
    criado_por  uuid references perfil(id) on delete set null,
    criado_em   timestamptz not null default now(),
    expira_em   timestamptz not null default (now() + interval '14 days'),
    aceito_em   timestamptz,
    aceito_por  uuid references perfil(id) on delete set null
);

create index if not exists ix_convite_empresa on convite(empresa_id);
create index if not exists ix_convite_email on convite(lower(email));

-- ------------------------------------------------------- dados do escritório
create table if not exists membro (
    id           uuid primary key default gen_random_uuid(),
    empresa_id   uuid not null references empresa(id) on delete cascade,
    usuario_id   uuid references perfil(id) on delete set null,
    nome         text not null,
    cargo        text not null default '',
    iniciais     text not null default '',
    email        text not null default '',
    telefone     text not null default '',
    documento    text not null default '',
    cep          text not null default '',
    logradouro   text not null default '',
    numero       text not null default '',
    complemento  text not null default '',
    bairro       text not null default '',
    cidade       text not null default '',
    uf           text not null default '',
    observacoes  text not null default '',
    ativo        boolean not null default true,
    criado_em    timestamptz not null default now()
);

create table if not exists contato (
    id           uuid primary key default gen_random_uuid(),
    empresa_id   uuid not null references empresa(id) on delete cascade,
    nome         text not null,
    tipo         int not null default 0,
    papel        int not null default 0,
    documento    text not null default '',
    email        text not null default '',
    telefone     text not null default '',
    cep          text not null default '',
    logradouro   text not null default '',
    numero       text not null default '',
    complemento  text not null default '',
    bairro       text not null default '',
    cidade       text not null default '',
    uf           text not null default '',
    observacoes  text not null default '',
    criado_em    timestamptz not null default now()
);

create table if not exists projeto (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,
    nome        text not null,
    codigo      text not null default '',
    cliente     text not null default '',
    contato_id  uuid references contato(id) on delete set null,
    situacao    int not null default 0,
    inicio      date,
    entrega     date,
    criado_em   timestamptz not null default now()
);

create table if not exists coluna (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,
    nome        text not null,
    ordem       int not null default 0,
    conclui     boolean not null default false
);

create table if not exists tarefa (
    id            uuid primary key default gen_random_uuid(),
    empresa_id    uuid not null references empresa(id) on delete cascade,
    titulo        text not null,
    descricao     text not null default '',
    projeto_id    uuid references projeto(id) on delete set null,
    membro_id     uuid references membro(id) on delete set null,
    coluna_id     uuid not null references coluna(id),
    prioridade    int not null default 1,
    prazo         date,
    inicio        date,
    duracao_dias  int not null default 1,
    depende_de    uuid references tarefa(id) on delete set null,
    folga_dias    int not null default 0,
    ordem         int not null default 0,
    criada_em     timestamptz not null default now(),
    concluida_em  timestamptz
);

create index if not exists ix_tarefa_empresa on tarefa(empresa_id);
create index if not exists ix_tarefa_coluna on tarefa(coluna_id, ordem);

create table if not exists checklist_item (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,
    tarefa_id   uuid not null references tarefa(id) on delete cascade,
    texto       text not null,
    feito       boolean not null default false,
    ordem       int not null default 0
);

-- Cada linha tem identificador próprio, como todas as outras: é por ele que
-- o aplicativo sincroniza. A chave natural vira restrição de unicidade.
create table if not exists dia_sem_trabalho (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,
    data        date not null,
    motivo      text not null default '',
    constraint dia_sem_trabalho_unico unique (empresa_id, data)
);

create table if not exists config (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,
    chave       text not null,
    valor       text not null,
    constraint config_unico unique (empresa_id, chave)
);
