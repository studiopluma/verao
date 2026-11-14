-- ============================================================================
--  Sincronismo: uma pergunta só em vez de vinte e seis (0.9.7)
--
--  A cada ciclo, cada aplicativo aberto perguntava ao servidor, tabela por
--  tabela, "mudou algo desde a última vez?" — 26 pedidos, quase sempre com
--  resposta vazia. Com poucos computadores abertos isso já passava de 570
--  pedidos por hora e estourava a cota de logs do plano gratuito.
--
--  Esta função responde à pergunta de uma vez, por dentro do servidor, onde
--  olhar 26 tabelas é barato: devolve uma linha por tabela, dizendo se ela
--  teve alteração (ou remoção) a partir do instante informado. O aplicativo só
--  busca os dados das tabelas que responderem "sim".
--
--  Não há nada novo para manter: ela lê o mesmo `atualizado_em` que cada
--  tabela já grava e a tabela `removido` que já existe. Por isso não tem como
--  ficar fora de compasso com os dados.
--
--  Roda com as regras de acesso de quem chama (é "security invoker", o padrão):
--  cada pessoa só enxerga linhas do próprio escritório, então a resposta
--  também só fala do próprio escritório. NÃO transforme em "security definer".
--
--  Quando uma tabela nova entrar no sincronismo, acrescente uma linha aqui. Se
--  esquecer, o aplicativo trata a tabela desconhecida como "sempre buscar" —
--  fica mais caro, mas nada deixa de sincronizar.
--
--  Pode ser rodado antes ou depois de instalar a 0.9.7: sem a função, o
--  aplicativo volta ao jeito antigo (consulta as 26 tabelas). Pode rodar mais
--  de uma vez.
-- ============================================================================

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
    union all select 'removido',                     exists (select 1 from removido where em >= p_desde)
$$;

revoke all on function tabelas_com_mudanca(timestamptz) from public, anon;
grant execute on function tabelas_com_mudanca(timestamptz) to authenticated;
