-- ============================================================================
--  Conferência de segurança — SÓ LEITURA
--
--  Este arquivo NÃO é uma migração e não altera nada. Pode ser rodado a
--  qualquer momento, no editor SQL do painel do Supabase, e deve ser rodado
--  toda vez que uma tabela nova nascer.
--
--  Por que ele existe: as políticas de acesso deste projeto são criadas em
--  parte por "do $$ ... execute format(...)", e nenhuma leitura do código
--  enxerga isso. Só o banco sabe o que de fato está ligado.
--
--  Toda consulta abaixo foi escrita para devolver ZERO LINHAS quando está
--  tudo certo. Linha que aparecer é problema.
-- ============================================================================

-- 1. TABELA SEM PROTEÇÃO DE LINHA LIGADA
--    A mais grave: sem isto, as políticas não valem nada e qualquer pessoa
--    autenticada lê os dados de todos os escritórios.
select 'SEM RLS' as achado, tablename
  from pg_tables
 where schemaname = 'public'
   and not rowsecurity;

-- 2. TABELA COM RLS LIGADA E NENHUMA POLÍTICA
--    Não vaza dado (nega tudo), mas quebra o aplicativo em silêncio.
select 'RLS SEM POLITICA' as achado, t.tablename
  from pg_tables t
 where t.schemaname = 'public'
   and t.rowsecurity
   and not exists (select 1 from pg_policies p
                    where p.schemaname = 'public' and p.tablename = t.tablename);

-- 3. TABELA COM empresa_id CUJA POLÍTICA NÃO FILTRA POR EMPRESA
--    É o furo de isolamento clássico: a política existe, mas deixa passar.
select 'POLITICA NAO FILTRA EMPRESA' as achado, p.tablename, p.policyname,
       p.cmd, p.qual, p.with_check
  from pg_policies p
 where p.schemaname = 'public'
   and exists (select 1 from information_schema.columns c
                where c.table_schema = 'public' and c.table_name = p.tablename
                  and c.column_name = 'empresa_id')
   and coalesce(p.qual, '') || coalesce(p.with_check, '') not like '%empresa_do_usuario%';

-- 4. POLÍTICA DE ESCRITA SEM "with check"
--    Deixa gravar linha carimbada com OUTRA empresa. Lê certo, escreve errado.
select 'INSERT/UPDATE SEM WITH CHECK' as achado, tablename, policyname, cmd
  from pg_policies
 where schemaname = 'public'
   and cmd in ('INSERT', 'UPDATE', 'ALL')
   and with_check is null;

-- 5. QUALQUER PERMISSÃO DADA AO VISITANTE NÃO AUTENTICADO
--    O papel "anon" é o de quem só tem a chave pública. Deve ser zero.
select 'ANON TEM PERMISSAO' as achado, table_name, privilege_type
  from information_schema.role_table_grants
 where table_schema = 'public' and grantee = 'anon';

select 'ANON EXECUTA FUNCAO' as achado, p.proname
  from pg_proc p
  join pg_namespace n on n.oid = p.pronamespace
 where n.nspname = 'public'
   and has_function_privilege('anon', p.oid, 'execute');

-- 6. FUNÇÃO "security definer" SEM search_path FIXO
--    Roda com o poder de quem a criou. Sem caminho de busca fixo, dá para
--    sequestrar o schema e fazer a função chamar outra coisa.
select 'DEFINER SEM SEARCH_PATH' as achado, p.proname
  from pg_proc p
  join pg_namespace n on n.oid = p.pronamespace
 where n.nspname = 'public'
   and p.prosecdef
   and coalesce(array_to_string(p.proconfig, ','), '') not like '%search_path%';

-- 7. TABELA QUE O APLICATIVO ESCREVE MAS QUE NÃO TEM empresa_id
--    Nem toda tabela precisa ter, mas cada exceção deve ser consciente.
select 'SEM empresa_id' as achado, t.tablename
  from pg_tables t
 where t.schemaname = 'public'
   and not exists (select 1 from information_schema.columns c
                    where c.table_schema = 'public' and c.table_name = t.tablename
                      and c.column_name = 'empresa_id');

-- ============================================================================
--  Retrato geral. Este não devolve zero: é para ler com os olhos.
-- ============================================================================
select t.tablename,
       t.rowsecurity as rls,
       (select count(*) from pg_policies p
         where p.schemaname = 'public' and p.tablename = t.tablename) as politicas,
       exists (select 1 from information_schema.columns c
                where c.table_schema = 'public' and c.table_name = t.tablename
                  and c.column_name = 'empresa_id') as tem_empresa
  from pg_tables t
 where t.schemaname = 'public'
 order by t.rowsecurity, t.tablename;
