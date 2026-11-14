-- ============================================================================
--  Documentos: modelos .docx e o histórico do que foi gerado (0.9.9)
--
--  O escritório passa a ter uma biblioteca de modelos (contrato, proposta,
--  recibo, memorial, ou qualquer documento que ele queira) com campos que o
--  aplicativo preenche com os dados do cliente e do projeto.
--
--  documento_modelo   o modelo em si. O arquivo .docx mora aqui, na coluna
--                     `conteudo_base64` (texto), e não num bucket: são poucos
--                     arquivos, pequenos (o aplicativo recusa mais de 3 MB), e
--                     assim o modelo sincroniza como todo o resto, chega ao
--                     espelho de todo mundo e funciona com a conexão oscilando.
--                     SÓ ADMINISTRADOR cria, troca ou apaga: o contrato do
--                     escritório não pode ser editado por qualquer um.
--
--  documento_gerado   a lista do que já foi gerado (qual modelo, para qual
--                     projeto e cliente, o nome do arquivo, quem e quando). O
--                     arquivo em si fica na pasta do projeto no Drive, e não
--                     aqui. Qualquer pessoa do escritório gera e vê; só
--                     administrador apaga a linha (o arquivo não é tocado).
--
--  Também recria a função `tabelas_com_mudanca` (37_sincronismo_tabelas_com_
--  mudanca.sql) com as duas tabelas novas. Sem isso o aplicativo trataria as
--  tabelas como "desconhecidas" e as buscaria sempre — funciona, só gasta
--  pedidos.
--
--  Rode ANTES de instalar a 0.9.9 em qualquer máquina: o aplicativo novo passa
--  a pedir as duas tabelas, e sem esta migração o servidor recusa e o
--  sincronismo para. Versões antigas não sabem destas tabelas e continuam
--  funcionando (a tela de Documentos delas continua sendo só um plano). Pode
--  rodar mais de uma vez.
-- ============================================================================

create table if not exists documento_modelo (
    id               uuid primary key default gen_random_uuid(),
    empresa_id       uuid not null references empresa(id) on delete cascade,
    nome             text not null,
    categoria        text not null default 'Outro',
    descricao        text not null default '',
    nome_arquivo     text not null default 'modelo.docx',
    conteudo_base64  text not null default '',
    criado_em        timestamptz not null default now()
);

create index if not exists ix_documento_modelo_empresa on documento_modelo (empresa_id);

create table if not exists documento_gerado (
    id            uuid primary key default gen_random_uuid(),
    empresa_id    uuid not null references empresa(id) on delete cascade,
    modelo_id     uuid references documento_modelo(id) on delete set null,
    modelo_nome   text not null default '',
    projeto_id    uuid references projeto(id) on delete set null,
    contato_id    uuid references contato(id) on delete set null,
    nome_arquivo  text not null default '',
    gerado_por    uuid references perfil(id) on delete set null,
    gerado_em     timestamptz not null default now()
);

create index if not exists ix_documento_gerado_empresa on documento_gerado (empresa_id, gerado_em desc);
create index if not exists ix_documento_gerado_projeto on documento_gerado (projeto_id);

-- ---------------------------------------------------------------------------
--  Regras de acesso
-- ---------------------------------------------------------------------------

alter table documento_modelo  enable row level security;
alter table documento_gerado  enable row level security;

drop policy if exists documento_modelo_ler on documento_modelo;
create policy documento_modelo_ler on documento_modelo
    for select to authenticated
    using (empresa_id = empresa_do_usuario());

drop policy if exists documento_modelo_gravar on documento_modelo;
create policy documento_modelo_gravar on documento_modelo
    for all to authenticated
    using (empresa_id = empresa_do_usuario() and usuario_e_admin())
    with check (empresa_id = empresa_do_usuario() and usuario_e_admin());

drop policy if exists documento_gerado_ler on documento_gerado;
create policy documento_gerado_ler on documento_gerado
    for select to authenticated
    using (empresa_id = empresa_do_usuario());

drop policy if exists documento_gerado_incluir on documento_gerado;
create policy documento_gerado_incluir on documento_gerado
    for insert to authenticated
    with check (empresa_id = empresa_do_usuario());

drop policy if exists documento_gerado_apagar on documento_gerado;
create policy documento_gerado_apagar on documento_gerado
    for delete to authenticated
    using (empresa_id = empresa_do_usuario() and usuario_e_admin());

grant select, insert, update, delete on documento_modelo to authenticated;
grant select, insert, delete on documento_gerado to authenticated;
revoke all on documento_modelo from anon;
revoke all on documento_gerado from anon;

-- ---------------------------------------------------------------------------
--  Sincronismo — o mesmo mecanismo genérico de sempre
-- ---------------------------------------------------------------------------

alter table documento_modelo add column if not exists atualizado_em timestamptz not null default now();
alter table documento_gerado add column if not exists atualizado_em timestamptz not null default now();

create index if not exists ix_documento_modelo_atualizado on documento_modelo (empresa_id, atualizado_em);
create index if not exists ix_documento_gerado_atualizado on documento_gerado (empresa_id, atualizado_em);

drop trigger if exists documento_modelo_marcar on documento_modelo;
create trigger documento_modelo_marcar before insert or update on documento_modelo
    for each row execute function marcar_atualizacao();

drop trigger if exists documento_gerado_marcar on documento_gerado;
create trigger documento_gerado_marcar before insert or update on documento_gerado
    for each row execute function marcar_atualizacao();

drop trigger if exists documento_modelo_removido on documento_modelo;
create trigger documento_modelo_removido after delete on documento_modelo
    for each row execute function anotar_remocao();

drop trigger if exists documento_gerado_removido on documento_gerado;
create trigger documento_gerado_removido after delete on documento_gerado
    for each row execute function anotar_remocao();

do $$
declare
    t text;
begin
    foreach t in array array['documento_modelo', 'documento_gerado']
    loop
        if not exists (
            select 1 from pg_publication_tables
             where pubname = 'supabase_realtime' and schemaname = 'public' and tablename = t)
        then
            execute format('alter publication supabase_realtime add table %I', t);
        end if;
    end loop;
end $$;

-- ---------------------------------------------------------------------------
--  A pergunta única do sincronismo, agora com as duas tabelas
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
    union all select 'removido',                     exists (select 1 from removido where em >= p_desde)
$$;

revoke all on function tabelas_com_mudanca(timestamptz) from public, anon;
grant execute on function tabelas_com_mudanca(timestamptz) to authenticated;
