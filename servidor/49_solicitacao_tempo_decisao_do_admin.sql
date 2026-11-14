-- ============================================================================
--  49 — O administrador consegue subir a decisão de um pedido de correção
--
--  O que estava errado (48): o aplicativo sobe toda linha com
--  INSERT ... ON CONFLICT (upsert). O Postgres confere a política de INSERT na
--  linha proposta ANTES de perceber que ela já existe. A única política de
--  INSERT do 48 (solicitacao_tempo_pedir) exige "pendente", "sem decisão" e
--  "solicitante = quem grava"; a decisão do administrador (aprovada/recusada,
--  com decidido_por preenchido, e solicitante sendo outra pessoa) reprovava ali,
--  e o servidor respondia "sem permissão" sem nunca chegar à política de UPDATE
--  que o permitiria. A decisão ficava na fila de envio e repetia a tentativa.
--
--  O que este arquivo faz: dá ao administrador do escritório uma política de
--  INSERT própria, só para o upsert passar. Ele já podia alterar essas linhas
--  (solicitacao_tempo_decidir); aqui não ganha poder novo, só o caminho certo.
--
--  Pode rodar mais de uma vez. Rodar ANTES de o administrador decidir de novo:
--  as decisões que ficaram na fila sobem sozinhas na próxima volta.
--
--  Para desfazer:
--      drop policy if exists solicitacao_tempo_decidir_upsert on solicitacao_tempo;
-- ============================================================================

drop policy if exists solicitacao_tempo_decidir_upsert on solicitacao_tempo;
create policy solicitacao_tempo_decidir_upsert on solicitacao_tempo
    for insert to authenticated
    with check (empresa_id = empresa_do_usuario() and usuario_e_admin());
