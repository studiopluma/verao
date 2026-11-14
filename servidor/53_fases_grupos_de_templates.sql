-- ============================================================================
--  53 — Fases: grupos de templates e fases contratadas por projeto (1.0, M4)
--
--  Uma FASE é um grupo de templates ("Estudo", "Anteprojeto", "Executivo"...). Pedido do dono,
--  13/11: quem contratou só a Fase 1 não recebe as tarefas da Fase 3.
--
--  modelo_grupo   o grupo (a fase): nome e ordem.
--  modelo.grupo_id  a fase a que o template pertence (nula = sem fase: sempre pode ser aplicado).
--                   Apagar o grupo NÃO apaga os templates: eles ficam sem fase (on delete set null).
--  projeto_fase   as fases que ESTE projeto contratou. Uma linha por (projeto, fase).
--                 O ESTADO da fase (executada, em andamento, falta) NÃO se guarda: o aplicativo
--                 calcula pelas tarefas do projeto (regra "valor derivado não se guarda").
--
--  Regra de acesso: do escritório, e — como o teste de servidor ensinou no 52 — o WITH CHECK
--  também exige que cada ponta da chave estrangeira (projeto, grupo) seja DESTE escritório.
--  A política de `modelo` é recriada só para acrescentar a mesma conferência ao grupo_id.
--
--  Rodar ANTES de instalar o aplicativo com Fases. Pode rodar mais de uma vez.
--
--  Para desfazer:
--      drop table if exists projeto_fase;
--      alter table modelo drop column if exists grupo_id;
--      drop table if exists modelo_grupo;
--  (e rodar de novo o 52, que recria tabelas_com_mudanca.)
-- ============================================================================

create table if not exists modelo_grupo (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,
    nome        text not null,
    ordem       integer not null default 0,
    constraint modelo_grupo_nome check (length(trim(nome)) > 0)
);

alter table modelo add column if not exists grupo_id uuid references modelo_grupo(id) on delete set null;

create index if not exists ix_modelo_grupo_id on modelo (grupo_id);

create table if not exists projeto_fase (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,
    projeto_id  uuid not null references projeto(id) on delete cascade,
    grupo_id    uuid not null references modelo_grupo(id) on delete cascade,
    constraint projeto_fase_unica unique (projeto_id, grupo_id)
);

alter table modelo_grupo enable row level security;
alter table projeto_fase enable row level security;

drop policy if exists modelo_grupo_da_empresa on modelo_grupo;
create policy modelo_grupo_da_empresa on modelo_grupo
    for all to authenticated
    using (empresa_id = empresa_do_usuario())
    with check (empresa_id = empresa_do_usuario());

drop policy if exists projeto_fase_da_empresa on projeto_fase;
create policy projeto_fase_da_empresa on projeto_fase
    for all to authenticated
    using (empresa_id = empresa_do_usuario())
    with check (empresa_id = empresa_do_usuario()
                and exists (select 1 from projeto p
                             where p.id = projeto_id and p.empresa_id = empresa_do_usuario())
                and exists (select 1 from modelo_grupo g
                             where g.id = grupo_id and g.empresa_id = empresa_do_usuario()));

-- `modelo`: a mesma política de antes, mais a conferência do grupo.
drop policy if exists modelo_da_empresa on modelo;
create policy modelo_da_empresa on modelo
    for all
    using (empresa_id = empresa_do_usuario())
    with check (empresa_id = empresa_do_usuario()
                and (grupo_id is null
                     or exists (select 1 from modelo_grupo g
                                 where g.id = grupo_id and g.empresa_id = empresa_do_usuario())));

grant select, insert, update, delete on modelo_grupo, projeto_fase to authenticated;
revoke all on modelo_grupo, projeto_fase from anon;

-- ---------------------------------------------------------------------------
--  Sincronismo — o mesmo mecanismo genérico das outras tabelas
-- ---------------------------------------------------------------------------
do $$
declare
    t text;
begin
    foreach t in array array['modelo_grupo', 'projeto_fase']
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
    union all select 'removido',                     exists (select 1 from removido where em >= p_desde)
$$;

revoke all on function tabelas_com_mudanca(timestamptz) from public, anon;
grant execute on function tabelas_com_mudanca(timestamptz) to authenticated;
