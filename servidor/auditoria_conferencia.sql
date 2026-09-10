-- ============================================================================
--  Conferência de segurança — SÓ LEITURA
--
--  Não é migração e não altera nada. Roda no editor SQL do painel do Supabase.
--  Deve ser rodado toda vez que uma tabela nova nascer: é aí que furo de
--  isolamento aparece.
--
--  Por que ele existe: parte das políticas deste projeto nasce dentro de
--  "do $$ ... execute format(...)", e nenhuma leitura do código enxerga isso.
--  Só o banco sabe o que está de fato ligado.
--
--  É UMA consulta só, de propósito: o editor do Supabase mostra apenas o
--  resultado do último comando, então oito consultas separadas esconderiam
--  sete respostas.
--
--  RESULTADO ESPERADO: uma linha só, dizendo "tudo certo".
--  Qualquer outra linha é problema, e a coluna "achado" diz qual.
-- ============================================================================

with problemas as (

    -- 1. Tabela sem proteção de linha ligada. A mais grave: sem isto, as
    --    políticas não valem nada e qualquer pessoa autenticada lê os dados
    --    de todos os escritórios.
    select 1 as ordem, 'SEM RLS LIGADA' as achado, tablename as onde, '' as detalhe
      from pg_tables
     where schemaname = 'public' and not rowsecurity

    -- 2. RLS ligada e nenhuma política: não vaza dado (nega tudo), mas
    --    quebra o aplicativo em silêncio.
    union all
    select 2, 'RLS SEM POLITICA', t.tablename, ''
      from pg_tables t
     where t.schemaname = 'public' and t.rowsecurity
       and not exists (select 1 from pg_policies p
                        where p.schemaname = 'public' and p.tablename = t.tablename)

    -- 3. Tabela com empresa_id cuja política não filtra por empresa. É o
    --    furo de isolamento clássico: a política existe, mas deixa passar.
    union all
    select 3, 'POLITICA NAO FILTRA EMPRESA', p.tablename, p.policyname || ' (' || p.cmd || ')'
      from pg_policies p
     where p.schemaname = 'public'
       and exists (select 1 from information_schema.columns c
                    where c.table_schema = 'public' and c.table_name = p.tablename
                      and c.column_name = 'empresa_id')
       and coalesce(p.qual, '') || coalesce(p.with_check, '') not like '%empresa_do_usuario%'

    -- 4. Política de escrita sem "with check": deixa GRAVAR linha carimbada
    --    com outra empresa. Lê certo e escreve errado.
    union all
    select 4, 'ESCRITA SEM WITH CHECK', tablename, policyname || ' (' || cmd || ')'
      from pg_policies
     where schemaname = 'public' and cmd in ('INSERT', 'UPDATE', 'ALL')
       and with_check is null

    -- 5. Qualquer permissão dada ao visitante não autenticado. O papel "anon"
    --    é o de quem só tem a chave pública, que está dentro do executável.
    union all
    select 5, 'ANON TEM PERMISSAO', table_name, privilege_type
      from information_schema.role_table_grants
     where table_schema = 'public' and grantee = 'anon'

    union all
    -- Atenção: função nasce executável por PUBLIC, e anon é membro de
    --    PUBLIC. Revogar "from anon" não resolve; tem de ser "from public".
    select 5, 'ANON EXECUTA FUNCAO', p.proname,
           case when has_function_privilege('public', p.oid, 'execute')
                then 'herdado de PUBLIC' else 'concedido direto ao anon' end
      from pg_proc p join pg_namespace n on n.oid = p.pronamespace
     where n.nspname = 'public' and has_function_privilege('anon', p.oid, 'execute')

    -- 6. Função "security definer" sem search_path fixo. Ela roda com o poder
    --    de quem a criou; sem caminho de busca fixo dá para sequestrar o
    --    schema e fazer a função chamar outra coisa no lugar.
    union all
    select 6, 'DEFINER SEM SEARCH_PATH', p.proname, ''
      from pg_proc p join pg_namespace n on n.oid = p.pronamespace
     where n.nspname = 'public' and p.prosecdef
       and coalesce(array_to_string(p.proconfig, ','), '') not like '%search_path%'

    -- 6b. Quem pode escrever na coluna que decide quem manda. Só as funções
    --     "security definer" deveriam; se "authenticated" aparecer aqui,
    --     qualquer pessoa do escritório se promove a administradora.
    union all
    select 6, 'PODE ESCREVER EM perfil.admin', grantee, privilege_type
      from information_schema.column_privileges
     where table_name = 'perfil' and column_name = 'admin'
       and grantee in ('authenticated', 'anon', 'public')

    -- 7. Tabela sem empresa_id. Nem toda precisa ter, e as exceções estão
    --    listadas aqui de propósito: "empresa" porque o id dela JÁ é a
    --    empresa, "perfil" e "convite" porque têm política própria, e as do
    --    Supabase, que não são nossas. Exceção nova tem de aparecer.
    union all
    select 7, 'SEM COLUNA empresa_id', t.tablename, ''
      from pg_tables t
     where t.schemaname = 'public'
       and t.tablename not in ('empresa', 'perfil', 'convite', 'removido', 'bloqueio')
       and not exists (select 1 from information_schema.columns c
                        where c.table_schema = 'public' and c.table_name = t.tablename
                          and c.column_name = 'empresa_id')
)
select achado, onde, detalhe from problemas

union all
select 'tudo certo', '', 'nenhum problema encontrado'
 where not exists (select 1 from problemas)

order by 1, 2;
