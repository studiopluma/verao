-- ============================================================================
--  A leitura de comprovantes passa a classificar as saídas (0.9.8)
--
--  O usuário `comprovantes_diario` (38_usuario_comprovantes_diario.sql) lança
--  os comprovantes, e a pessoa pediu que ele também escolhesse a categoria da
--  saída — hoje isso é feito à mão, depois, na tela.
--
--  Para escolher, ele precisa LER a lista de categorias do escritório. Só
--  ler, e só as do ESCRITORIO DE EXEMPLO: não cria, não renomeia e não apaga
--  categoria. Quando nenhuma serve, o lançamento fica sem categoria e o
--  relatório da execução diz isso.
--
--  Nada mais muda: a regra de acesso das categorias para a equipe
--  (`authenticated`) continua exatamente como era.
--
--  Rode depois do 38_usuario_comprovantes_diario.sql. Pode rodar mais de uma vez.
-- ============================================================================

grant select on categoria_lancamento to comprovantes_diario;

drop policy if exists categoria_lancamento_comprovantes_leitura on categoria_lancamento;
create policy categoria_lancamento_comprovantes_leitura on categoria_lancamento
    for select
    to comprovantes_diario
    using (empresa_id = '00000000-0000-0000-0000-000000000000'::uuid);
