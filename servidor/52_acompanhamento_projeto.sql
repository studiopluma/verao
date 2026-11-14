-- ============================================================================
--  52 — Acompanhamento por projeto: reuniões e propostas de layout (1.0)
--
--  Duas tabelas, ambas POR PROJETO e do escritório (empresa_id + RLS, como as demais):
--
--  reuniao
--      projeto_id    o projeto a que a reunião pertence
--      tipo          'video' | 'presencial' | 'telefone'
--      realizada_em  o dia da reunião
--      resumo        o que foi decidido (colado à mão, por enquanto; ver PLANO-1.0, Q3)
--      criado_por    quem registrou
--      O NÚMERO (VÍDEO 1, PRESENCIAL 2...) NÃO é gravado: o aplicativo o calcula pela ordem
--      das reuniões do mesmo tipo no mesmo projeto. Guardar o número faria dois computadores
--      que registram uma reunião ao mesmo tempo gravarem o mesmo número; calculando, isso
--      nunca acontece (regra "valor derivado não se guarda", CLAUDE.md).
--
--  acompanhamento_projeto
--      id            é o PRÓPRIO id do projeto: no máximo uma linha por projeto, e dois
--                    computadores que a criam ao mesmo tempo criam a MESMA linha (upsert),
--                    sem precisar de regra de unicidade para recusar a segunda.
--      propostas_enviadas     quantas propostas de layout já foram enviadas ao cliente
--      propostas_contratadas  quantas o contrato prevê (0 = não definido: sem limite)
--
--  Quem lê e grava: qualquer integrante do escritório, nos dados do próprio escritório.
--  Entram no sincronismo (atualizado_em, remoção anotada, tempo real, tabelas_com_mudanca).
--
--  Rodar ANTES de instalar o aplicativo que tem a aba Acompanhamento do projeto. Sem estas
--  tabelas o aplicativo novo fica com a fila de envio presa nelas (coluna ou tabela
--  desconhecida não é recusa definitiva: ver CLAUDE.md, "Gravação recusada pelo servidor").
--  Pode rodar mais de uma vez.
--
--  Para desfazer:  drop table if exists reuniao, acompanhamento_projeto;
--  (e rodar de novo 48_solicitacao_correcao_tempo.sql, que recria tabelas_com_mudanca.)
-- ============================================================================

create table if not exists reuniao (
    id            uuid primary key default gen_random_uuid(),
    empresa_id    uuid not null references empresa(id) on delete cascade,
    projeto_id    uuid not null references projeto(id) on delete cascade,
    tipo          text not null default 'video',
    realizada_em  date not null default current_date,
    resumo        text not null default '',
    criado_por    uuid references perfil(id) on delete set null,
    criado_em     timestamptz not null default now(),
    constraint reuniao_tipo check (tipo in ('video', 'presencial', 'telefone'))
);

create index if not exists ix_reuniao_projeto on reuniao (projeto_id, tipo, realizada_em);

create table if not exists acompanhamento_projeto (
    id                      uuid primary key references projeto(id) on delete cascade,
    empresa_id              uuid not null references empresa(id) on delete cascade,
    propostas_enviadas      integer not null default 0,
    propostas_contratadas   integer not null default 0,
    constraint acompanhamento_enviadas_nao_negativo check (propostas_enviadas >= 0),
    constraint acompanhamento_contratadas_nao_negativo check (propostas_contratadas >= 0)
);

alter table reuniao                enable row level security;
alter table acompanhamento_projeto enable row level security;

-- ATENÇÃO: conferir só "empresa_id = a minha" NÃO basta. Uma linha com o meu empresa_id podia
-- apontar (projeto_id) para um projeto de OUTRO escritório. O teste de servidor pegou isso. Por
-- isso o WITH CHECK também exige que o projeto seja deste escritório.
drop policy if exists reuniao_da_empresa on reuniao;
create policy reuniao_da_empresa on reuniao
    for all to authenticated
    using (empresa_id = empresa_do_usuario())
    with check (empresa_id = empresa_do_usuario()
                and exists (select 1 from projeto p
                             where p.id = projeto_id and p.empresa_id = empresa_do_usuario()));

drop policy if exists acompanhamento_projeto_da_empresa on acompanhamento_projeto;
create policy acompanhamento_projeto_da_empresa on acompanhamento_projeto
    for all to authenticated
    using (empresa_id = empresa_do_usuario())
    with check (empresa_id = empresa_do_usuario()
                and exists (select 1 from projeto p
                             where p.id = id and p.empresa_id = empresa_do_usuario()));

grant select, insert, update, delete on reuniao, acompanhamento_projeto to authenticated;
revoke all on reuniao, acompanhamento_projeto from anon;

-- ---------------------------------------------------------------------------
--  Sincronismo — o mesmo mecanismo genérico das outras tabelas
-- ---------------------------------------------------------------------------
do $$
declare
    t text;
begin
    foreach t in array array['reuniao', 'acompanhamento_projeto']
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
    union all select 'removido',                     exists (select 1 from removido where em >= p_desde)
$$;

revoke all on function tabelas_com_mudanca(timestamptz) from public, anon;
grant execute on function tabelas_com_mudanca(timestamptz) to authenticated;
