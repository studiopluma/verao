-- ============================================================================
--  Pasta do projeto no Drive
--
--  Guarda o id da pasta do Google Drive criada para o projeto, para "criar a
--  pasta" ser uma ação que só acontece uma vez — sem isto, cada clique
--  criaria uma pasta nova com o mesmo nome, e o Drive deixa duas pastas
--  terem o nome igual sem reclamar.
--
--  Texto puro, não uuid: o id de um arquivo/pasta do Google não é um uuid,
--  é uma string própria do Google (sensível a maiúscula/minúscula).
-- ============================================================================

alter table projeto add column if not exists pasta_drive_id text;
