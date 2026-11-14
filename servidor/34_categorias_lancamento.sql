-- ============================================================================
--  Categorias de Entradas/Saídas (0.9.3)
--
--  Cada escritório tem a sua lista de categorias (Equipe, Marcenaria, Casa,
--  Material...), e cada lançamento pode apontar para uma. É por elas que o
--  gráfico de pizza da tela separa as saídas.
--
--  Lançamento sem categoria é um caso normal, e é o que o robô de WhatsApp
--  sempre grava: ele só lê o comprovante, quem classifica é a pessoa na tela.
--  Por isso a coluna é nula por padrão, e o robô (que só sabe inserir nas
--  colunas que já conhecia) continua funcionando sem mudar nada.
--
--  Rode ANTES de instalar a versão 0.9.3 em qualquer máquina: o aplicativo novo
--  passa a mandar e a pedir a coluna categoria_id, e sem esta migração o
--  servidor recusa — a sincronização das Entradas/Saídas para de funcionar.
--
--  Rode depois do 33_whatsapp_escritorio_config.sql. Pode rodar mais de uma vez.
-- ============================================================================

create table if not exists categoria_lancamento (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,
    nome        text not null,

    -- Posição na paleta de cores do aplicativo (1 a 8). Guarda-se o número, e
    -- não a cor, porque a cor muda com a hora do dia: o número é o que fica.
    cor         integer not null default 1,

    criado_em   timestamptz not null default now()
);

create index if not exists ix_categoria_lancamento_empresa on categoria_lancamento (empresa_id);

-- ---------------------------------------------------------------------------
--  Regras de acesso: a mesma de sempre, cada escritório vê as suas
-- ---------------------------------------------------------------------------

alter table categoria_lancamento enable row level security;

drop policy if exists categoria_lancamento_da_empresa on categoria_lancamento;
create policy categoria_lancamento_da_empresa on categoria_lancamento
    for all
    to authenticated
    using (empresa_id = empresa_do_usuario())
    with check (empresa_id = empresa_do_usuario());

grant select, insert, update, delete on categoria_lancamento to authenticated;
revoke all on categoria_lancamento from anon;

-- ---------------------------------------------------------------------------
--  Sincronismo — mesmo mecanismo genérico de sempre
-- ---------------------------------------------------------------------------

alter table categoria_lancamento add column if not exists atualizado_em timestamptz
    not null default now();

create index if not exists ix_categoria_lancamento_atualizado
    on categoria_lancamento (empresa_id, atualizado_em);

drop trigger if exists categoria_lancamento_marcar on categoria_lancamento;
create trigger categoria_lancamento_marcar before insert or update on categoria_lancamento
    for each row execute function marcar_atualizacao();

drop trigger if exists categoria_lancamento_removido on categoria_lancamento;
create trigger categoria_lancamento_removido after delete on categoria_lancamento
    for each row execute function anotar_remocao();

do $$
begin
    if not exists (
        select 1 from pg_publication_tables
         where pubname = 'supabase_realtime'
           and schemaname = 'public'
           and tablename = 'categoria_lancamento')
    then
        alter publication supabase_realtime add table categoria_lancamento;
    end if;
end $$;

-- ---------------------------------------------------------------------------
--  O lançamento aponta para a categoria
--
--  "on delete set null": apagar uma categoria não apaga os lançamentos dela,
--  só os deixa sem categoria.
-- ---------------------------------------------------------------------------

alter table entradas_saidas
    add column if not exists categoria_id uuid
        references categoria_lancamento(id) on delete set null;

create index if not exists ix_entradas_saidas_categoria on entradas_saidas (categoria_id);
