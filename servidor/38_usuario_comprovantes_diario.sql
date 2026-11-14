-- ============================================================================
--  Usuário restrito da leitura diária de comprovantes (0.9.8)
--
--  Todo dia, uma tarefa agendada do Claude lê os comprovantes que o robô de
--  WhatsApp guardou numa pasta do Google Drive e lança cada um em
--  `entradas_saidas`. Para gravar ela precisa de um usuário de banco — e, como
--  a `service_role` é proibida neste projeto (ver CLAUDE.md), este é um
--  usuário que só sabe:
--    * inserir e ler `entradas_saidas`, e só do escritório ESCRITORIO DE EXEMPLO
--      ARQUITETURA (ler serve para não lançar duas vezes o mesmo comprovante);
--    * ler a configuração de WhatsApp desse mesmo escritório (os nomes que
--      contam como "do escritório", para decidir se é entrada ou saída).
--  Não apaga, não altera e não enxerga mais nada.
--
--  A SENHA NÃO ESTÁ NESTE ARQUIVO, de propósito. O usuário nasce sem senha e
--  sem conseguir entrar. Depois de rodar este arquivo, rode UMA VEZ, no SQL
--  Editor, o comando abaixo com uma senha que o senhor escolher (longa, só
--  sua, nunca colada em conversa nem em arquivo do repositório):
--
--      alter role comprovantes_diario with password 'ESCOLHA-UMA-SENHA-LONGA';
--
--  A senha vai só para um arquivo na máquina onde a tarefa roda (ver
--  automacao/LEIA-ME.md).
--
--  Rode depois do 33_whatsapp_escritorio_config.sql. Pode rodar mais de uma vez.
-- ============================================================================

do $$
begin
    if not exists (select 1 from pg_roles where rolname = 'comprovantes_diario') then
        create role comprovantes_diario login;
    end if;
end $$;

grant usage on schema public to comprovantes_diario;

-- Lançamentos: inserir e ler, só do escritório ESCRITORIO DE EXEMPLO.
grant select, insert on entradas_saidas to comprovantes_diario;

drop policy if exists entradas_saidas_comprovantes_gravar on entradas_saidas;
create policy entradas_saidas_comprovantes_gravar on entradas_saidas
    for insert
    to comprovantes_diario
    with check (empresa_id = '00000000-0000-0000-0000-000000000000'::uuid);

drop policy if exists entradas_saidas_comprovantes_leitura on entradas_saidas;
create policy entradas_saidas_comprovantes_leitura on entradas_saidas
    for select
    to comprovantes_diario
    using (empresa_id = '00000000-0000-0000-0000-000000000000'::uuid);

-- Configuração do robô: só a linha deste escritório.
grant select on whatsapp_escritorio_config to comprovantes_diario;

drop policy if exists whatsapp_escritorio_config_comprovantes_leitura on whatsapp_escritorio_config;
create policy whatsapp_escritorio_config_comprovantes_leitura on whatsapp_escritorio_config
    for select
    to comprovantes_diario
    using (empresa_id = '00000000-0000-0000-0000-000000000000'::uuid);
