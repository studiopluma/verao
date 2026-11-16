-- ============================================================================
--  57 — `participacao` ganha chave própria (corrige o 56)  — 16/11/2026
--
--  O DEFEITO que o 56 causou em produção: o aplicativo instalado pede
--      /perfil?select=empresa_id,admin,nome,empresa(nome)
--  e o servidor passou a responder "Could not embed because more than one relationship was found
--  for 'perfil' and 'empresa'". Ninguém conseguia entrar (a Duda foi a primeira a avisar).
--
--  A CAUSA: `participacao` tinha chave primária (usuario_id, empresa_id) e chaves estrangeiras
--  para `perfil` e para `empresa`. O PostgREST lê isso como uma TABELA-PONTE (muitos-para-muitos),
--  e passou a existir um segundo caminho de `perfil` para `empresa` (por dentro da ponte), além da
--  chave direta `perfil.empresa_id`. Com dois caminhos ele se recusa a escolher.
--
--  A CORREÇÃO: a tabela ganha uma chave primária PRÓPRIA (`id`); a combinação (usuario, escritório)
--  continua única, mas como restrição à parte. O PostgREST só trata como ponte a tabela cujas chaves
--  estrangeiras fazem parte da chave primária, então o segundo caminho some e o pedido antigo volta
--  a funcionar sem nenhuma mudança no aplicativo. Nenhuma linha é alterada além de ganhar o `id`.
--
--  A LIÇÃO (está no CLAUDE.md): tabela nova com chave estrangeira para duas tabelas que JÁ se
--  relacionam diretamente não pode ter chave primária composta por essas duas colunas.
--
--  Aplicado no servidor real em 16/11/2026. Pode rodar mais de uma vez.
-- ============================================================================

do $$
begin
    if exists (select 1 from information_schema.columns
                where table_name = 'participacao' and column_name = 'id') then
        return;   -- já aplicado
    end if;

    alter table participacao drop constraint participacao_pkey;
    alter table participacao add column id uuid not null default gen_random_uuid();
    alter table participacao add constraint participacao_pkey primary key (id);
    alter table participacao add constraint participacao_usuario_empresa_unico unique (usuario_id, empresa_id);
end;
$$;

-- O PostgREST relê o esquema na hora (sem isto ele só percebe a mudança no próximo recarregamento).
notify pgrst, 'reload schema';
