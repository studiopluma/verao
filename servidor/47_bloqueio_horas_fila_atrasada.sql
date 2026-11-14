-- ============================================================================
--  Correção do 46: hora que nasce e fecha antes de subir ao servidor
--
--  O 46 recusava criar uma linha de hora já FECHADA (para barrar o lançamento
--  manual). Mas a fila de envio do aplicativo guarda UMA entrada por linha e
--  sobe o estado da linha no momento do envio. Quem inicia e para o cronômetro
--  antes de a fila rodar (computador sem internet, cronômetro curto, aplicativo
--  fechado logo em seguida) sobe a hora já fechada, numa inserção só. O 46
--  recusava essa hora legítima, e a recusa ainda travava a abertura do
--  aplicativo ("Não é seguro recarregar tudo do servidor...").
--
--  Agora uma linha nova e já fechada é aceita quando é plausível de ter vindo do
--  cronômetro: começou nos últimos 2 dias, termina depois de começar e não
--  termina no futuro (mais de 1 hora à frente). Lançar um intervalo antigo ou
--  futuro à mão continua recusado. Sobra, de propósito, um buraco pequeno: dá
--  para fabricar um intervalo dos últimos 2 dias falando direto com o servidor.
--  A tela do aplicativo não deixa; fechar isso por completo exigiria um
--  cronômetro que vivesse no servidor.
--
--  As demais regras do 46 ficam como estavam. Pode rodar mais de uma vez.
--  O aplicativo recusado tenta de novo sozinho a cada volta: depois de rodar
--  isto, quem estava travado só precisa abrir o aplicativo outra vez.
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

        if new.fim is null then
            -- Cronômetro começando: o início tem de ser "agora" (com folga).
            if new.inicio < now() - interval '12 hours' or new.inicio > now() + interval '1 hour' then
                raise exception 'O cronômetro só pode começar agora. Para corrigir um horário, fale com um administrador.'
                    using errcode = '42501';
            end if;
        else
            -- Cronômetro que começou e parou antes de a fila subir.
            if new.inicio < now() - interval '2 days'
               or new.fim < new.inicio
               or new.fim > now() + interval '1 hour' then
                raise exception 'Só administrador lança horas manualmente.'
                    using errcode = '42501';
            end if;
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
