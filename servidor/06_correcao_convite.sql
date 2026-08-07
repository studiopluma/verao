-- ============================================================================
--  Correção: geração do código de convite sem depender de extensão
--
--  O que aconteceu:
--
--  A versão anterior usava gen_random_bytes(), que vem da extensão pgcrypto.
--  No Supabase essa extensão fica num schema separado, e a função declara
--  "search_path = public" — fixar o caminho de busca é uma proteção contra
--  ataque de sequestro de schema, e não vou abrir mão dela. O resultado é que
--  o banco não encontrava a função e recusava criar convite.
--
--  A correção usa gen_random_uuid(), que faz parte do PostgreSQL desde a
--  versão 13 e não exige extensão nenhuma. Dois identificadores concatenados
--  dão 64 caracteres, com aleatoriedade de qualidade criptográfica — mesma
--  força de antes, sem a dependência.
-- ============================================================================

create or replace function criar_convite(p_email text)
returns text
language plpgsql
security definer
set search_path = public
as $$
declare
    v_codigo text;
begin
    if not usuario_e_admin() then
        raise exception 'Apenas administradores podem convidar.';
    end if;

    if coalesce(trim(p_email), '') = '' then
        raise exception 'Informe o e-mail de quem será convidado.';
    end if;

    -- 64 caracteres: não dá para adivinhar nem enumerar.
    v_codigo := replace(gen_random_uuid()::text, '-', '')
             || replace(gen_random_uuid()::text, '-', '');

    insert into convite (empresa_id, email, codigo, criado_por)
    values (empresa_do_usuario(), lower(trim(p_email)), v_codigo, auth.uid());

    return v_codigo;
end $$;

revoke all on function criar_convite(text) from public, anon;
grant execute on function criar_convite(text) to authenticated;
