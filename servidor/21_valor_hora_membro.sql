-- ============================================================================
--  Quanto cada pessoa vale por hora — para o contador de dinheiro do
--  cronômetro (Verão — o que falta, "Em seguida")
--
--  Não é um campo novo: é o que já existe no Passo 2 da Calculadora de Custo
--  Fixo Inicial ("linha_produtividade" — jornada, dias por semana e
--  remuneração, fixa por mês ou por hora). Criar um segundo lugar para
--  digitar o mesmo valor garantiria os dois desencontrarem na primeira troca
--  de salário. A conta que converte pró-labore fixo em valor por hora já
--  existe em Verao.Core.Modelos.LinhaProdutividade.CustoMensal e é reusada
--  tal e qual — este arquivo só abre a leitura.
--
--  "linha_produtividade" nasceu só-administrador em tudo
--  (15_financeiro_precificacao.sql), porque a tabela inteira é a folha de
--  pagamento do escritório. O cronômetro da PRÓPRIA pessoa não precisa da
--  folha inteira — precisa só da própria linha, que ela já sabe de cor (é o
--  próprio salário). A política abaixo abre exatamente essa exceção: quem
--  não administra continua sem ver a linha dos colegas.
-- ============================================================================

drop policy if exists linha_produtividade_propria on linha_produtividade;
create policy linha_produtividade_propria on linha_produtividade
    for select using (
        empresa_id = empresa_do_usuario()
        and membro_id in (select id from membro where usuario_id = auth.uid())
    );

-- Gravação continua só de administrador: a política "for all" de
-- 15_financeiro_precificacao.sql (linha_produtividade_so_admin) já cobre
-- insert/update/delete, e como é permissiva, some com a "propria" só no
-- select — nada muda ali.
