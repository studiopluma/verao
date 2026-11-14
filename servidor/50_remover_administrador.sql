-- ============================================================================
--  50 — Remover administrador, de dentro do aplicativo (1.0)
--
--  Até aqui só dava para PROMOVER pelo aplicativo (20_tornar_administrador.sql);
--  tirar o acesso de alguém exigia rodar UPDATE direto no Supabase. Esta função
--  fecha o par, no mesmo molde: "security definer" porque "perfil.admin" continua
--  travada para o cliente (14_perfil_so_nome.sql), checagem de administrador na
--  entrada e alteração restrita ao próprio escritório.
--
--  Duas regras a mais, porque aqui o erro custa caro:
--    * NINGUÉM remove a si mesmo. Assim o escritório nunca fica sem administrador
--      (quem está removendo continua sendo um), e ninguém se tranca para fora por
--      um clique errado. Para sair do cargo, peça a outro administrador.
--    * Remover quem já não é administrador não dá erro (o aplicativo pode repetir
--      o pedido sem estrago), mas só vale para gente deste escritório.
--
--  Pode rodar mais de uma vez. Rodar ANTES de instalar a 1.0: o botão novo chama
--  esta função, e sem ela o servidor responde "função não existe".
--
--  Para desfazer:
--      drop function if exists remover_administrador(uuid);
-- ============================================================================

create or replace function remover_administrador(p_perfil_id uuid)
returns void
language plpgsql
security definer
set search_path = public
as $$
begin
    if not usuario_e_admin() then
        raise exception 'Apenas administradores podem remover outros administradores.'
            using errcode = '42501';
    end if;

    if p_perfil_id = auth.uid() then
        raise exception 'Você não pode remover a si mesmo. Peça a outro administrador.'
            using errcode = '42501';
    end if;

    update perfil
       set admin = false
     where id = p_perfil_id
       and empresa_id = empresa_do_usuario();

    if not found then
        raise exception 'Pessoa não encontrada neste escritório.';
    end if;
end $$;

revoke all on function remover_administrador(uuid) from public, anon;
grant execute on function remover_administrador(uuid) to authenticated;
