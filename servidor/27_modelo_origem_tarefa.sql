-- ============================================================================
--  De qual template uma tarefa veio
--
--  Até aqui, aplicar um template criava tarefas soltas: uma vez copiadas
--  para o projeto, ninguém mais sabia de qual template elas tinham vindo
--  (ver o comentário de RepositorioModelos.ExcluirModelo, que já dizia isso
--  de propósito). Passa a valer a pena guardar, porque agora dá para
--  aplicar mais de um template no mesmo projeto e, depois, tirar um deles —
--  e "tirar um template" só pode significar "apagar as tarefas que vieram
--  dele", o que exige saber quais são.
--
--  "on delete set null", e não cascade: apagar o template em si (na tela de
--  Templates) nunca apaga tarefa de projeto — isso já era uma regra hoje, e
--  continua sendo. A tarefa só perde a etiqueta de origem.
-- ============================================================================

alter table tarefa add column if not exists modelo_origem_id uuid
    references modelo(id) on delete set null;
