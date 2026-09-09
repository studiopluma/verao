-- ============================================================================
--  Retrato das tabelas — SÓ LEITURA
--
--  Companheiro do auditoria_conferencia.sql. Aquele acusa problema; este
--  mostra o mapa, para ler com os olhos e reconhecer o que mudou.
-- ============================================================================

select t.tablename                                    as tabela,
       t.rowsecurity                                  as protegida,
       (select count(*) from pg_policies p
         where p.schemaname = 'public'
           and p.tablename = t.tablename)             as politicas,
       exists (select 1 from information_schema.columns c
                where c.table_schema = 'public'
                  and c.table_name = t.tablename
                  and c.column_name = 'empresa_id')   as tem_empresa
  from pg_tables t
 where t.schemaname = 'public'
 order by t.rowsecurity, t.tablename;
