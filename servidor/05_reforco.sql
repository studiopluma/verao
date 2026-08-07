-- ============================================================================
--  Reforço: tira do visitante não autenticado qualquer permissão de tabela.
--
--  Por que isso existe:
--
--  O Supabase concede acesso ao papel "anon" por padrão nas tabelas novas do
--  schema public. As políticas de linha já barravam tudo — testado contra o
--  servidor real, leitura volta vazia e gravação é recusada. Mas depender de
--  uma única camada é apostar que ela nunca falhe.
--
--  Com a permissão removida, uma política escrita errada no futuro deixa de
--  ser suficiente para vazar dado: o visitante nem chega à tabela.
-- ============================================================================

revoke all on all tables in schema public from anon;
revoke all on all sequences in schema public from anon;
revoke all on all functions in schema public from anon;

-- E que tabelas criadas daqui em diante também nasçam fechadas para ele.
alter default privileges in schema public revoke all on tables from anon;
alter default privileges in schema public revoke all on sequences from anon;
alter default privileges in schema public revoke all on functions from anon;

-- O papel autenticado continua com o que precisa; quem filtra o que ele
-- enxerga são as políticas de 02_acesso.sql.
grant usage on schema public to authenticated;

grant select, insert, update, delete on
    membro, contato, projeto, coluna, tarefa,
    checklist_item, dia_sem_trabalho, config
to authenticated;

grant select, update on empresa, perfil to authenticated;
grant select, insert, delete on convite to authenticated;
