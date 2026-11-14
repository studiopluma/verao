-- ============================================================================
--  Tornar alguém administrador, de dentro do aplicativo
--
--  Até aqui a única forma de promover alguém era rodar UPDATE direto no
--  Supabase: "perfil_alterar" (14_perfil_so_nome.sql) só deixa a coluna
--  "nome" ser gravada pelo cliente, e "admin" continua travada de propósito
--  — foi assim que se fechou a brecha de autopromoção.
--
--  Esta função é o único caminho autorizado para gravar perfil.admin vindo
--  do cliente, no mesmo molde de criar_convite: "security definer" para
--  poder escrever onde a política de UPDATE recusa, checagem de
--  usuario_e_admin() logo na entrada, e a alteração restrita à própria
--  empresa — administrador de um escritório não promove gente de outro.
-- ============================================================================

create or replace function tornar_administrador(p_perfil_id uuid)
returns void
language plpgsql
security definer
set search_path = public
as $$
begin
    if not usuario_e_admin() then
        raise exception 'Apenas administradores podem promover outros administradores.';
    end if;

    update perfil
       set admin = true
     where id = p_perfil_id
       and empresa_id = empresa_do_usuario();

    if not found then
        raise exception 'Pessoa não encontrada neste escritório.';
    end if;
end $$;

revoke all on function tornar_administrador(uuid) from public;
grant execute on function tornar_administrador(uuid) to authenticated;
