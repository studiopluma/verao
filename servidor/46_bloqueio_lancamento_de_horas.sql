-- ============================================================================
--  Só administrador lança hora à mão e corrige horário (0.9.11)
--
--  Até aqui qualquer pessoa podia, pelo "+ lançamento" ou pelo "corrigir", criar
--  um intervalo de horas do tamanho que quisesse ou mexer no início e no fim do
--  que já tinha lançado. Passa a ser coisa de administrador. A tela já esconde o
--  botão, mas tela não é trava: um aplicativo antigo, ou qualquer cliente que
--  fale direto com o servidor, passaria por cima. Por isso a regra mora aqui.
--
--  O que uma pessoa que NÃO é administradora ainda pode, e continua podendo:
--    - começar e parar o cronômetro (é assim que as horas nascem);
--    - trocar a tarefa, a descrição e o local (presencial ou remoto) das horas;
--    - excluir hora (esta migração não mexe nisso).
--
--  O que passa a ser recusado para ela (com a mensagem em português):
--    - criar uma linha de hora já fechada (lançamento manual);
--    - começar um cronômetro com horário que não seja "agora" (aceita de 12 horas
--      atrás a 1 hora à frente: sobra para o relógio do computador estar um pouco
--      fora e para a fila de envio demorar um pouco a subir);
--    - criar hora em nome de outra pessoa, ou passar uma hora de uma pessoa a outra;
--    - mudar o início de uma hora;
--    - mudar o fim de uma hora já fechada, ou reabri-la;
--    - parar o cronômetro com um fim no futuro (acima de 1 hora à frente) ou antes
--      do início;
--    - mexer em `para_semana` depois de a hora fechada (é o que decide se o que
--      passou da jornada vira extra: ver 44_hora_para_semana.sql).
--
--  Administrador não é limitado. Escrita feita de dentro do banco (o SQL Editor
--  do Supabase, onde não há usuário logado: `auth.uid()` é nulo) também não —
--  é assim que se corrige hora à mão.
--
--  O aplicativo sobe cada linha com um "upsert" (INSERT ... ON CONFLICT), e o
--  gatilho BEFORE INSERT dispara mesmo quando a linha já existe. Por isso, na
--  inserção ele procura a linha pelo `id`: se achar, trata como alteração.
--
--  Se uma regra recusar uma linha, ela fica na fila de envio do computador
--  (a fila tenta de novo a cada volta) e não chega ao servidor. É o que acontece
--  com um aplicativo antigo cuja pessoa tente lançar hora à mão.
--
--  PARA DESLIGAR, se algo der errado:
--      drop trigger if exists registro_tempo_proteger on registro_tempo;
--
--  Rode ANTES de instalar a 0.9.11. Sem esta migração nada quebra: o aplicativo
--  novo esconde os botões, mas o servidor continua aceitando. Pode rodar mais de
--  uma vez.
-- ============================================================================

create or replace function registro_tempo_proteger()
returns trigger
language plpgsql
as $$
declare
    v_antigo  registro_tempo%rowtype;
    v_existe  boolean := false;
begin
    -- Administrador, ou escrita de dentro do banco (sem usuário logado): livre.
    if auth.uid() is null or usuario_e_admin() then
        return new;
    end if;

    if tg_op = 'UPDATE' then
        v_antigo := old;
        v_existe := true;
    else
        -- O upsert do aplicativo cai aqui mesmo para linha que já existe.
        select * into v_antigo from registro_tempo where id = new.id;
        v_existe := found;
    end if;

    -- ------------------------------------------------------------- linha nova
    if not v_existe then
        if new.usuario_id is distinct from auth.uid() then
            raise exception 'Só dá para registrar hora em seu próprio nome.'
                using errcode = '42501';
        end if;

        if new.fim is not null then
            raise exception 'Só administrador lança horas manualmente.'
                using errcode = '42501';
        end if;

        if new.inicio < now() - interval '12 hours' or new.inicio > now() + interval '1 hour' then
            raise exception 'O cronômetro só pode começar agora. Para corrigir um horário, fale com um administrador.'
                using errcode = '42501';
        end if;

        return new;
    end if;

    -- -------------------------------------------------------- linha existente
    if new.usuario_id is distinct from v_antigo.usuario_id then
        raise exception 'Não dá para passar uma hora de uma pessoa para outra.'
            using errcode = '42501';
    end if;

    if new.inicio is distinct from v_antigo.inicio then
        raise exception 'Só administrador corrige o horário de início.'
            using errcode = '42501';
    end if;

    if v_antigo.fim is not null then
        -- Já fechada: o fim e a escolha "hora da semana" não se mexem.
        if new.fim is distinct from v_antigo.fim then
            raise exception 'Só administrador corrige o horário de término.'
                using errcode = '42501';
        end if;

        if new.para_semana is distinct from v_antigo.para_semana then
            raise exception 'Depois de parada, a escolha entre hora da semana e hora extra não muda.'
                using errcode = '42501';
        end if;
    elsif new.fim is not null then
        -- O cronômetro está sendo parado.
        if new.fim < v_antigo.inicio or new.fim > now() + interval '1 hour' then
            raise exception 'Só administrador define o horário de término.'
                using errcode = '42501';
        end if;
    end if;

    return new;
end $$;

drop trigger if exists registro_tempo_proteger on registro_tempo;
create trigger registro_tempo_proteger before insert or update on registro_tempo
    for each row execute function registro_tempo_proteger();
