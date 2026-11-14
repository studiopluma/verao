-- ============================================================================
--  Lançamentos previstos (0.9.3)
--
--  Além do que já aconteceu, o fluxo de caixa passa a guardar o que se espera
--  que aconteça: a parcela que um cliente ainda vai pagar, a conta fixa do
--  mês que vem. É uma entrada ou uma saída como outra qualquer, só que marcada
--  como "prevista" — e que a pessoa troca por "realizada" quando o dinheiro
--  de fato entra ou sai.
--
--  Por que uma marca em cima de entrada/saída e não dois tipos novos
--  ('entrada_prevista', 'saida_prevista'): a coluna `tipo` tem uma regra
--  (check) que só aceita 'entrada' e 'saida', e é exatamente nela que o robô
--  de WhatsApp escreve. Mexer nessa regra arriscaria o robô; uma coluna nova,
--  com padrão "não prevista", não toca em nada do que já funciona.
--
--  Rode ANTES de instalar a versão 0.9.3 em qualquer máquina — o aplicativo
--  novo passa a mandar e a pedir a coluna `previsto`, e sem esta migração o
--  servidor recusa. Rode depois do 34_categorias_lancamento.sql. Pode rodar
--  mais de uma vez.
-- ============================================================================

alter table entradas_saidas
    add column if not exists previsto boolean not null default false;
