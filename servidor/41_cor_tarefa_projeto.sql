-- ============================================================================
--  Cor da tarefa e do projeto (0.9.8)
--
--  Cada tarefa e cada projeto passa a ter uma cor, mostrada como uma etiqueta
--  no cartão (nada de pintar o cartão inteiro) e, no caso da tarefa, como a
--  fatia dela na pizza da tela de Tempo. A cor vem da lista de 20 do
--  aplicativo (Verao.Core/Modelos/CoresDoAplicativo.cs) e a pessoa pode
--  escolher uma personalizada.
--
--  O que se guarda é um NÚMERO, e nunca o tom, porque o tom muda com a hora do
--  dia (cada cor é puxada até um contraste mínimo sobre o fundo daquele
--  momento):
--
--      0                  ninguém escolheu — o aplicativo usa uma automática
--      1 a 20             a posição na lista de cores
--      16777216 ou mais   cor personalizada: 16777216 (0x1000000) + o valor
--                         RGB de 24 bits. Cabe num integer, então não é
--                         preciso uma coluna de texto.
--
--  As categorias do Financeiro não precisam de migração: a coluna `cor` delas
--  já existia como integer (34_categorias_lancamento.sql) e passa a aceitar os
--  mesmos números.
--
--  O que isto faz com o que já existe: as tarefas e os projetos de cada
--  escritório recebem uma cor cada, em sequência pela data de criação
--  (1, 2, 3 ... 20, 1, 2 ...). Assim a pizza do Tempo já abre com fatias
--  diferentes umas das outras, em vez de todas "sem cor". As tarefas novas
--  recebem a cor menos usada, escolhida pelo aplicativo na hora de criar.
--
--  Rode ANTES de instalar a 0.9.8 em qualquer máquina: o aplicativo novo passa
--  a mandar e a pedir a coluna `cor`, e sem esta migração o servidor recusa e
--  o sincronismo de tarefa e de projeto para. Versões antigas do aplicativo
--  não sabem da coluna e continuam funcionando (a cor só não aparece nelas).
--  Pode rodar mais de uma vez: só preenche o que ainda está em zero.
-- ============================================================================

alter table tarefa  add column if not exists cor integer not null default 0;
alter table projeto add column if not exists cor integer not null default 0;

-- Um escritório por vez, na ordem em que as coisas foram criadas.
with ordem as (
    select id,
           ((row_number() over (partition by empresa_id order by criada_em, id) - 1) % 20 + 1) as nova
      from tarefa
     where cor = 0
)
update tarefa t set cor = o.nova from ordem o where t.id = o.id;

with ordem as (
    select id,
           ((row_number() over (partition by empresa_id order by criado_em, id) - 1) % 20 + 1) as nova
      from projeto
     where cor = 0
)
update projeto p set cor = o.nova from ordem o where p.id = o.id;
