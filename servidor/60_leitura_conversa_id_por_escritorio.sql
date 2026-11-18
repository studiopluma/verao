-- =====================================================================================================================
--  60 — O marcador de leitura da conversa deixa de colidir entre escritórios da mesma conta  — 18/11/2026
--
--  O DEFEITO. O aplicativo dá ao marcador de leitura (`leitura_conversa`) um id FIXO por pessoa e conversa
--  (`Repositorio.IdDaLeitura`), para que dois computadores não criem dois marcadores. Só que a conversa geral se chama
--  "geral" em TODO escritório, então uma conta que participa de dois escritórios tem o MESMO id nos dois. Ao ler o chat do
--  segundo, o aplicativo grava `INSERT ... ON CONFLICT (id) DO UPDATE` com o escritório novo, o servidor acha o marcador do
--  OUTRO escritório, a política (que só deixa mexer no escritório ativo) recusa com 42501, o aplicativo desfaz a leitura, a
--  mensagem volta a parecer não lida, e tudo recomeça a cada volta: som e aviso sem parar, para sempre.
--
--  A CORREÇÃO. No servidor, para funcionar com TODAS as versões do aplicativo já instaladas (que mandam o id antigo):
--  quando chega um marcador cujo id já pertence a outro escritório, o servidor lhe dá um id PRÓPRIO, derivado do id e do
--  escritório (sempre o mesmo, então as repetições do aplicativo caem no mesmo marcador). O espelho do aplicativo troca o id
--  local pelo do servidor na volta seguinte. Nada do que já existe é alterado; a regra única (escritório, pessoa, conversa)
--  já existia e continua valendo.
--
--  A função é `security definer` porque precisa ENXERGAR o marcador do outro escritório, que a política esconde de quem
--  está gravando. Para desligar: drop trigger if exists leitura_conversa_id_por_escritorio on leitura_conversa;
-- =====================================================================================================================

create or replace function leitura_conversa_id_por_escritorio()
returns trigger
language plpgsql
security definer
set search_path = public, pg_temp
as $$
begin
    if exists (select 1 from leitura_conversa l where l.id = new.id and l.empresa_id <> new.empresa_id) then
        new.id := md5('leitura-por-escritorio:' || new.id::text || ':' || new.empresa_id::text)::uuid;
    end if;
    return new;
end;
$$;

revoke all on function leitura_conversa_id_por_escritorio() from public, anon, authenticated;

drop trigger if exists leitura_conversa_id_por_escritorio on leitura_conversa;
create trigger leitura_conversa_id_por_escritorio
    before insert on leitura_conversa
    for each row execute function leitura_conversa_id_por_escritorio();
