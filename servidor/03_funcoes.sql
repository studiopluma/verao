-- ============================================================================
--  GEA — cadastro de empresa e convites
--
--  Estas operações não podem passar pelas políticas normais: quem acabou de
--  criar a conta ainda não pertence a empresa nenhuma, então nenhuma política
--  o deixaria inserir nada. Elas rodam com privilégio e fazem a checagem na
--  mão, explicitamente.
-- ============================================================================

-- Cria a empresa e vincula quem chamou como administrador.
-- Recusa se a pessoa já pertence a alguma empresa.
create or replace function criar_empresa(
    p_nome text,
    p_nome_usuario text,
    p_cnpj text default '',
    p_moeda text default 'BRL'
)
returns uuid
language plpgsql
security definer
set search_path = public
as $$
declare
    v_empresa uuid;
begin
    if auth.uid() is null then
        raise exception 'É preciso estar autenticado.';
    end if;

    if exists (select 1 from perfil where id = auth.uid()) then
        raise exception 'Esta conta já pertence a um escritório.';
    end if;

    if coalesce(trim(p_nome), '') = '' then
        raise exception 'O nome do escritório é obrigatório.';
    end if;

    insert into empresa (nome, cnpj, moeda)
    values (trim(p_nome), coalesce(p_cnpj, ''), coalesce(nullif(p_moeda, ''), 'BRL'))
    returning id into v_empresa;

    insert into perfil (id, empresa_id, nome, email, admin)
    values (
        auth.uid(),
        v_empresa,
        coalesce(nullif(trim(p_nome_usuario), ''), 'Sem nome'),
        coalesce((select email from auth.users where id = auth.uid()), ''),
        true
    );

    -- O quadro nasce utilizável.
    insert into coluna (empresa_id, nome, ordem, conclui) values
        (v_empresa, 'A fazer', 0, false),
        (v_empresa, 'Em andamento', 1, false),
        (v_empresa, 'Concluído', 2, true);

    -- Quem cria o escritório também vira integrante da equipe.
    insert into membro (empresa_id, usuario_id, nome, iniciais, email)
    values (
        v_empresa,
        auth.uid(),
        coalesce(nullif(trim(p_nome_usuario), ''), 'Sem nome'),
        upper(left(coalesce(nullif(trim(p_nome_usuario), ''), 'SN'), 2)),
        coalesce((select email from auth.users where id = auth.uid()), '')
    );

    return v_empresa;
end $$;

-- ---------------------------------------------------------------------------
--  Aceitar convite.
--
--  O código é conferido junto com o e-mail de quem está aceitando: sem isso,
--  quem descobrisse um código entraria no escritório alheio. Também recusa
--  convite vencido ou já usado.
-- ---------------------------------------------------------------------------
create or replace function aceitar_convite(p_codigo text, p_nome_usuario text)
returns uuid
language plpgsql
security definer
set search_path = public
as $$
declare
    v_convite convite%rowtype;
    v_email   text;
begin
    if auth.uid() is null then
        raise exception 'É preciso estar autenticado.';
    end if;

    if exists (select 1 from perfil where id = auth.uid()) then
        raise exception 'Esta conta já pertence a um escritório.';
    end if;

    select email into v_email from auth.users where id = auth.uid();

    select * into v_convite
      from convite
     where codigo = trim(p_codigo)
     limit 1;

    if v_convite.id is null then
        raise exception 'Convite não encontrado.';
    end if;

    if v_convite.aceito_em is not null then
        raise exception 'Este convite já foi usado.';
    end if;

    if v_convite.expira_em < now() then
        raise exception 'Este convite venceu.';
    end if;

    if lower(v_convite.email) <> lower(coalesce(v_email, '')) then
        raise exception 'Este convite foi enviado para outro e-mail.';
    end if;

    insert into perfil (id, empresa_id, nome, email, admin)
    values (
        auth.uid(),
        v_convite.empresa_id,
        coalesce(nullif(trim(p_nome_usuario), ''), 'Sem nome'),
        coalesce(v_email, ''),
        false
    );

    insert into membro (empresa_id, usuario_id, nome, iniciais, email)
    values (
        v_convite.empresa_id,
        auth.uid(),
        coalesce(nullif(trim(p_nome_usuario), ''), 'Sem nome'),
        upper(left(coalesce(nullif(trim(p_nome_usuario), ''), 'SN'), 2)),
        coalesce(v_email, '')
    );

    update convite
       set aceito_em = now(), aceito_por = auth.uid()
     where id = v_convite.id;

    return v_convite.empresa_id;
end $$;

-- ---------------------------------------------------------------------------
--  Gera um convite com código aleatório. Só administrador.
-- ---------------------------------------------------------------------------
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

    -- 32 caracteres aleatórios: não dá para adivinhar nem enumerar.
    v_codigo := encode(gen_random_bytes(24), 'hex');

    insert into convite (empresa_id, email, codigo, criado_por)
    values (empresa_do_usuario(), lower(trim(p_email)), v_codigo, auth.uid());

    return v_codigo;
end $$;

-- Quem pode executar o quê
revoke all on function criar_empresa(text, text, text, text) from public;
revoke all on function aceitar_convite(text, text) from public;
revoke all on function criar_convite(text) from public;

grant execute on function criar_empresa(text, text, text, text) to authenticated;
grant execute on function aceitar_convite(text, text) to authenticated;
grant execute on function criar_convite(text) to authenticated;
