-- ============================================================================
--  Limpeza das contas e escritórios criados durante os testes.
--
--  Rode só depois que os testes tiverem passado. Remove exclusivamente o que
--  tem a marca de teste; nenhum dado real é tocado.
-- ============================================================================

-- Escritórios de teste (o cascade leva perfis, membros, contatos, projetos...)
delete from empresa
 where nome like '%(teste)%';

-- Contas de teste
delete from auth.users
 where email like 'teste.gea.%@exemplo-teste.com';

-- Confere que não sobrou nada
select
    (select count(*) from empresa)    as empresas,
    (select count(*) from perfil)     as perfis,
    (select count(*) from auth.users) as contas;
