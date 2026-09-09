-- ============================================================================
--  Fecha a execução de funções para quem não está autenticado
--
--  O QUE FOI ENCONTRADO
--
--  A conferência de segurança acusou que o papel "anon" — o de quem só tem a
--  chave pública, que viaja dentro do executável — podia executar quatro
--  funções: empresa_do_usuario, usuario_e_admin, marcar_atualizacao e
--  anotar_remocao.
--
--  A CAUSA
--
--  No PostgreSQL, função nasce com permissão de execução para PUBLIC. O
--  02_acesso.sql faz "revoke all on all functions ... from anon", mas anon é
--  MEMBRO de PUBLIC: tirar dele não desfaz o que foi dado a todos. Por isso
--  as funções que tinham "revoke ... from public" explícito (criar_convite,
--  travar, soltar) não apareceram na lista, e estas quatro apareceram.
--
--  A GRAVIDADE
--
--  Não havia vazamento. empresa_do_usuario e usuario_e_admin dependem de
--  auth.uid(), que para um visitante é nulo: devolvem nulo e falso. As outras
--  duas são funções de gatilho, e o banco recusa chamá-las fora de um gatilho.
--
--  O motivo de fechar não são estas quatro: é que toda função nova nasceria
--  aberta do mesmo jeito, e a próxima pode não ser inofensiva.
--
--  O CUIDADO
--
--  empresa_do_usuario() é chamada DENTRO das políticas de acesso de todas as
--  tabelas. Revogar de PUBLIC sem devolver a "authenticated" pararia o
--  aplicativo inteiro na hora. Por isso cada revogação abaixo vem com a
--  concessão correspondente, no mesmo bloco.
--
--  Revoga-se por nome, e não com "all functions": no schema public do Supabase
--  moram funções de extensões, e um revoke geral quebraria o que não é nosso.
--
--  SE ALGO DER ERRADO, o desfazer é uma linha:
--      grant execute on function empresa_do_usuario() to public;
--  Isso devolve o estado anterior e o aplicativo volta a funcionar.
-- ============================================================================

-- --------------------------------------------------------------------------
--  As duas que respondem "de quem é esta linha". Vivem dentro das políticas,
--  então authenticated PRECISA continuar executando.
-- --------------------------------------------------------------------------
revoke all on function empresa_do_usuario() from public;
grant execute on function empresa_do_usuario() to authenticated;

revoke all on function usuario_e_admin() from public;
grant execute on function usuario_e_admin() to authenticated;

-- --------------------------------------------------------------------------
--  As duas de gatilho. Não são chamáveis de fora, mas a permissão fica
--  explícita para authenticated de qualquer forma: custa nada e tira a dúvida
--  sobre gravar numa tabela que dispara gatilho.
-- --------------------------------------------------------------------------
revoke all on function marcar_atualizacao() from public;
grant execute on function marcar_atualizacao() to authenticated;

revoke all on function anotar_remocao() from public;
grant execute on function anotar_remocao() to authenticated;

-- --------------------------------------------------------------------------
--  A correção que importa mais que as quatro acima: daqui em diante, função
--  criada neste schema não nasce aberta para todo mundo.
--
--  Vale só para o que vier depois — não é retroativo. É por isso que a
--  conferência precisa ser rodada a cada tabela e função nova.
-- --------------------------------------------------------------------------
alter default privileges in schema public revoke execute on functions from public;
