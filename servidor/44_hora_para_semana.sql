-- ============================================================================
--  Hora além da jornada: "da semana" ou "extra" (0.9.9)
--
--  Quem tem horas semanais a cumprir pode, ao parar o cronômetro, dizer que o
--  que passou da jornada do dia vale como hora DA SEMANA (abate o que ainda
--  falta da meta) em vez de hora extra. Essa escolha é guardada no próprio
--  registro: `para_semana`. Falso (o padrão) é o que sempre foi: o que passa da
--  jornada do dia é extra. Ver Verao.Core/BancoDeHoras.cs.
--
--  Rode ANTES de instalar a 0.9.9: o aplicativo novo passa a mandar a coluna, e
--  sem esta migração o servidor recusa e o sincronismo das horas para. Pode
--  rodar mais de uma vez.
-- ============================================================================

alter table registro_tempo add column if not exists para_semana boolean not null default false;
