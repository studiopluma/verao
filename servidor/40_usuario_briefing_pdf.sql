-- ============================================================================
--  Usuário restrito do gerador de PDF do briefing (0.9.8)
--
--  Quando chega um briefing novo pelo formulário público, um pequeno serviço
--  (automacao/BriefingPdf, rodando em Docker no notebook do n8n) monta o PDF da
--  ficha do lead e o n8n o manda para o grupo do WhatsApp. Esse serviço precisa
--  LER, e só ler, estas coisas do escritório ESCRITORIO DE EXEMPLO:
--
--    * as respostas do briefing (briefing_resposta);
--    * a configuração do formulário e o piso de venda vigente (config) — é de
--      lá que saem as perguntas, as cores do briefing e a conta do valor
--      estimado;
--    * o catálogo de tipos de projeto (tipo_projeto) — o nome do tipo e o
--      preço por m².
--
--  Não grava, não apaga, e não enxerga nenhuma outra tabela nem outro
--  escritório. Como a `service_role` é proibida neste projeto (ver CLAUDE.md),
--  este é um usuário de banco comum, de leitura.
--
--  A SENHA NÃO ESTÁ NESTE ARQUIVO. O usuário nasce sem senha, sem conseguir
--  entrar. Depois de rodar este arquivo, rode UMA VEZ, no SQL Editor, com uma
--  senha longa que o senhor inventar (nunca colada em conversa nem em arquivo
--  do repositório):
--
--      alter role briefing_pdf with password 'ESCOLHA-UMA-SENHA-LONGA';
--
--  Por que o "grant execute" das duas funções, abaixo: as regras de acesso
--  das tabelas antigas (briefing_resposta, tipo_projeto, config) não dizem "to
--  authenticated", então valem para QUALQUER usuário do banco — e chamam
--  empresa_do_usuario(). Sem permissão de executá-la, o banco recusa a consulta
--  inteira ("permission denied for function"), mesmo com a regra própria deste
--  usuário liberando a linha. Dentro dessas funções (security definer) nada
--  vaza: para este usuário elas devolvem nulo, a regra antiga não libera
--  nada, e quem libera é só a regra deste arquivo.
--
--  Rode depois do 18_briefing_publicacao.sql. Pode rodar mais de uma vez.
-- ============================================================================

do $$
begin
    if not exists (select 1 from pg_roles where rolname = 'briefing_pdf') then
        create role briefing_pdf login;
    end if;
end $$;

grant usage on schema public to briefing_pdf;

grant execute on function empresa_do_usuario() to briefing_pdf;
grant execute on function usuario_e_admin() to briefing_pdf;

-- Respostas do briefing.
grant select on briefing_resposta to briefing_pdf;
drop policy if exists briefing_resposta_pdf_leitura on briefing_resposta;
create policy briefing_resposta_pdf_leitura on briefing_resposta
    for select
    to briefing_pdf
    using (empresa_id = '00000000-0000-0000-0000-000000000000'::uuid);

-- Configuração: só as duas chaves de que o PDF precisa.
grant select on config to briefing_pdf;
drop policy if exists config_pdf_leitura on config;
create policy config_pdf_leitura on config
    for select
    to briefing_pdf
    using (empresa_id = '00000000-0000-0000-0000-000000000000'::uuid
           and chave in ('precificacao.formulario', 'precificacao.piso_de_venda_vigente'));

-- Catálogo de tipos de projeto.
grant select on tipo_projeto to briefing_pdf;
drop policy if exists tipo_projeto_pdf_leitura on tipo_projeto;
create policy tipo_projeto_pdf_leitura on tipo_projeto
    for select
    to briefing_pdf
    using (empresa_id = '00000000-0000-0000-0000-000000000000'::uuid);
