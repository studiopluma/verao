-- Verão — Financeiro: remuneração da equipe entra no Custo Total Mensal.
--
-- Cada linha de produtividade (Passo 2 da Calculadora de Custo Fixo Inicial)
-- ganha quanto aquela pessoa custa: fixo por mês (pró-labore, salário) ou
-- por hora, multiplicado pelas horas produtivas dela no mês. Antes, a
-- calculadora só somava os itens de custo fixo soltos (Passo 1) — o custo de
-- cada pessoa da equipe ficava de fora da conta.

alter table linha_produtividade
    add column if not exists remuneracao_por_hora boolean not null default false;

alter table linha_produtividade
    add column if not exists valor_remuneracao numeric not null default 0;
