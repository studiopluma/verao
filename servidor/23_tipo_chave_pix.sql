-- ============================================================================
--  A chave PIX precisa dizer que tipo ela é
--
--  CPF e celular têm o mesmo tanto de dígitos (11) depois de tirar pontuação
--  — "12345678900" pode ser um CPF ou um número de celular sem o "+55" na
--  frente, e o aplicativo não tem como adivinhar qual é qual só olhando os
--  números. Foi exatamente esse buraco que fez celular não funcionar: sem
--  saber que era celular, o "+55" nunca era acrescentado.
--
--  A correção não é adivinhar melhor — é parar de adivinhar. A pessoa diz o
--  tipo (CPF/CNPJ, e-mail, celular ou aleatória) e o aplicativo aplica a
--  formatação certa para aquele tipo, sempre.
-- ============================================================================

alter table chave_pix_membro add column if not exists tipo_chave text not null default 'CPF/CNPJ';
