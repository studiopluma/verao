-- ============================================================================
--  Valor por hora separado para presencial e remoto, mais hora extra
--
--  Decisões do dono (registradas aqui porque não se enxergam lendo o
--  código): a localização não é detectada sozinha — pedir a localização do
--  Windows já tinha sido descartado uma vez para o céu (ver App.axaml /
--  Tema/Sol.cs), e o motivo pesa mais ainda aqui, com dinheiro em jogo; a
--  saída foi a própria pessoa dizer, ao apertar "Iniciar", se está no
--  escritório. Endereço IP não serve: não distingue "em casa" de "no
--  escritório" dentro da mesma cidade.
--
--  A hora extra é um multiplicador só por pessoa (não um por local), e o
--  "dia insuficiente" não vira um saldo à parte — o déficit apenas empurra
--  pra frente quanto essa pessoa precisa trabalhar antes de a hora extra
--  valer nos dias seguintes. A conta mora inteira no cliente
--  (Verao.Data.RepositorioSalario), porque cruza registro_tempo com
--  linha_produtividade dia a dia — não é algo que caiba numa política de
--  RLS nem precise rodar no servidor.
-- ============================================================================

alter table linha_produtividade add column if not exists valor_hora_remoto numeric not null default 0;
alter table linha_produtividade add column if not exists valor_hora_presencial numeric not null default 0;

-- Sobre o valor da hora que estava valendo no momento (remoto ou
-- presencial). 1 = nenhum acréscimo, até o administrador decidir outro.
alter table linha_produtividade add column if not exists multiplicador_hora_extra numeric not null default 1;

-- A própria pessoa confirma ao apertar "Iniciar" — nunca adivinhado.
alter table registro_tempo add column if not exists presencial boolean not null default true;
