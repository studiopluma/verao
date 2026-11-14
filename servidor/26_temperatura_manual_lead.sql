-- ============================================================================
--  Temperatura manual do lead
--
--  A temperatura calculada (média das perguntas com flag, ver
--  25_acompanhamento_crm.sql e CalculadorTemperaturaBriefing) é uma
--  estimativa a partir de respostas fechadas — ela não sabe que o cliente
--  ligou animadíssimo depois de enviar o formulário, nem que na verdade já
--  desistiu. "temperatura_manual" é a correção de quem está com o lead na
--  mão: quando preenchida, ela vale por cima do cálculo; nula, o cálculo
--  continua decidindo, do jeito que já funcionava.
-- ============================================================================

alter table lead_crm add column if not exists temperatura_manual smallint
    check (temperatura_manual between 1 and 5);
