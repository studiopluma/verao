-- ============================================================================
--  Conferência: roda depois dos três arquivos e mostra se ficou tudo no lugar.
--  Não altera nada — só lê o estado do banco.
-- ============================================================================

select
    t.tablename                                as tabela,
    case when t.rowsecurity then 'sim' else '>>> NAO <<<' end  as protegida,
    (select count(*) from pg_policies p
      where p.schemaname = 'public' and p.tablename = t.tablename) as regras,
    case
        when not t.rowsecurity then 'PROBLEMA: sem protecao'
        when (select count(*) from pg_policies p
               where p.schemaname = 'public' and p.tablename = t.tablename) = 0
            then 'PROBLEMA: sem regra'
        else 'ok'
    end                                        as situacao
from pg_tables t
where t.schemaname = 'public'
order by t.tablename;
