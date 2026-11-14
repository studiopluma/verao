-- ============================================================================
--  Configuração do robô de WhatsApp por escritório (0.9.x)
--
--  Até aqui, o nome verificado nos comprovantes e o id do grupo de WhatsApp
--  estavam fixos dentro do próprio fluxo do n8n — funcionava para o MP
--  Arquitetura porque só existia um escritório usando a leitura automática de
--  comprovante. Esta tabela tira isso do código: cada escritório tem sua
--  própria linha, com os nomes que contam como "é do escritório" nos
--  comprovantes e os números de WhatsApp autorizados a mandar comprovante.
--
--  O escritório mesmo edita nomes e números pela tela de Configurações do
--  Verão (fala direto com o servidor, mesma exceção da tabela empresa/perfil
--  — ver decisão 1 do CLAUDE.md). O "grupo_whatsapp_id" fica de fora dessa
--  edição: é quem configura o robô (hoje, só o Escritório de Exemplo) que liga um
--  grupo de WhatsApp a um escritório, gravando isso à parte.
--
--  Rode depois do 32_entradas_saidas.sql. Pode rodar mais de uma vez.
-- ============================================================================

create table if not exists whatsapp_escritorio_config (
    id                  uuid primary key default gen_random_uuid(),
    empresa_id          uuid not null references empresa(id) on delete cascade,

    -- Só quem monta a ligação entre o robô e o escritório grava isto — a
    -- tela de Configurações nunca mexe aqui. Nulo até o escritório ter um
    -- grupo de WhatsApp de verdade conectado.
    grupo_whatsapp_id   text,

    -- Nomes que aparecem nos comprovantes como sendo "do escritório" (quem
    -- recebe = entrada, quem paga = saída). Geralmente o nome de quem
    -- recebe o Pix na conta do escritório.
    nomes_verificacao   text[] not null default '{}',

    -- Números de WhatsApp (só dígitos, com DDI+DDD) autorizados a mandar
    -- comprovante nesse grupo. Vazio = ninguém autorizado ainda.
    numeros_permitidos  text[] not null default '{}',

    ativo               boolean not null default true,
    criado_em           timestamptz not null default now(),

    constraint whatsapp_escritorio_config_empresa_unica unique (empresa_id)
);

-- Nulo não conflita com nulo numa constraint unique comum, mas um índice
-- parcial deixa a regra explícita: dois escritórios nunca podem apontar
-- para o mesmo grupo de WhatsApp.
create unique index if not exists ix_whatsapp_escritorio_config_grupo
    on whatsapp_escritorio_config (grupo_whatsapp_id)
    where grupo_whatsapp_id is not null;

alter table whatsapp_escritorio_config enable row level security;

-- Uso normal pela tela de Configurações: cada escritório só vê e edita a
-- própria linha.
drop policy if exists whatsapp_escritorio_config_do_escritorio on whatsapp_escritorio_config;
create policy whatsapp_escritorio_config_do_escritorio on whatsapp_escritorio_config
    for all
    to authenticated
    using (empresa_id = empresa_do_usuario())
    with check (empresa_id = empresa_do_usuario());

grant select, insert, update, delete on whatsapp_escritorio_config to authenticated;

-- Leitura pro robô do n8n: ele precisa olhar TODAS as linhas (de todos os
-- escritórios) para achar, a partir do grupo que mandou a mensagem, qual
-- empresa/nomes/números usar. Reaproveita o mesmo usuário restrito criado em
-- 32_entradas_saidas.sql — só leitura aqui, nunca grava esta tabela.
grant select on whatsapp_escritorio_config to n8n_lancamentos;

drop policy if exists whatsapp_escritorio_config_robo_leitura on whatsapp_escritorio_config;
create policy whatsapp_escritorio_config_robo_leitura on whatsapp_escritorio_config
    for select
    to n8n_lancamentos
    using (true);

-- Linha do Escritório de Exemplo, ligando o grupo que já está em produção à empresa
-- ESCRITORIO DE EXEMPLO — os mesmos nomes e o mesmo (por enquanto, só seu)
-- número que já valiam fixos no código do n8n.
insert into whatsapp_escritorio_config (empresa_id, grupo_whatsapp_id, nomes_verificacao, numeros_permitidos)
values (
    '00000000-0000-0000-0000-000000000000',
    'ID-DO-GRUPO@g.us',
    array['Mayckon', 'Studio Pluma', 'Verão'],
    array[]::text[] -- vazio = sem restrição ainda; preencha pela tela de Configurações do Verão
)
on conflict (empresa_id) do nothing;
