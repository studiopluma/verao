-- =====================================================================================================================
--  59 — A conversa avisa por um canal PRÓPRIO de cada escritório (tempo real para quem está em vários)  — 17/11/2026
--
--  O PROBLEMA. O aviso em tempo real do aplicativo ("mexeram em tal tabela") é o do Realtime, que entrega a cada pessoa
--  só o que as regras de acesso (RLS) deixam ela ler. Essas regras decidem o escritório por `empresa_do_usuario()`, que
--  lê o cabeçalho `X-Empresa` do pedido. O Realtime NÃO tem cabeçalho, então para quem participa de DOIS ou mais
--  escritórios a função devolve nada e o servidor não entrega aviso nenhum: o chat só andava na volta de segurança do
--  aplicativo. Para um chat isso é falha, não limitação.
--
--  O CAMINHO. Um canal de transmissão (broadcast) privado por escritório, com o nome `empresa:<id>`. O servidor transmite
--  nele quando uma mensagem nasce ou muda (gatilho abaixo), e o Realtime só deixa OUVIR o canal quem PARTICIPA daquele
--  escritório (política em realtime.messages). O aplicativo entra no canal do escritório em que está trabalhando.
--  Nada depende de cabeçalho, e uma conta em dois escritórios ouve o do escritório ativo.
--
--  O QUE O AVISO CARREGA. Só o nome da tabela e a operação: é um toque no ombro, como o aviso de antes. Quem busca o dado
--  continua sendo o sincronismo do aplicativo, que passa pelas regras de acesso. Mesmo que um aviso chegasse a quem não
--  devia, o pior seria uma consulta à toa, nunca uma mensagem alheia na tela.
--
--  SEGURANÇA DO GATILHO. Ele NUNCA pode impedir uma mensagem de ser gravada: qualquer erro ao transmitir é engolido.
--  Para desligar: drop trigger if exists mensagem_avisar on mensagem;
-- =====================================================================================================================

create or replace function avisar_escritorio()
returns trigger
language plpgsql
security definer
set search_path = public, pg_temp
as $$
begin
    begin
        perform realtime.send(
            jsonb_build_object('tabela', tg_table_name, 'operacao', tg_op),
            'mudou',
            'empresa:' || coalesce(new.empresa_id, old.empresa_id)::text,
            true);
    exception when others then
        null;   -- transmitir é um luxo: gravar a mensagem não pode depender disso
    end;
    return null;
end;
$$;

revoke all on function avisar_escritorio() from public, anon, authenticated;

drop trigger if exists mensagem_avisar on mensagem;
create trigger mensagem_avisar
    after insert or update on mensagem
    for each row execute function avisar_escritorio();

-- Quem pode OUVIR o canal de um escritório: quem participa dele. O nome do canal é `empresa:<id do escritório>`.
drop policy if exists participante_ouve_canal_do_escritorio on realtime.messages;
create policy participante_ouve_canal_do_escritorio on realtime.messages
    for select to authenticated
    using (
        extension = 'broadcast'
        and exists (
            select 1 from public.participacao p
             where p.usuario_id = (select auth.uid())
               and 'empresa:' || p.empresa_id::text = (select realtime.topic())
        )
    );
