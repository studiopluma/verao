-- ============================================================================
--  Cor de cada pessoa e pagamento parcial de salário (0.9.8)
--
--  1. Cor do integrante. Cada pessoa da Equipe passa a ter uma cor (as mesmas
--     dez das categorias do Financeiro, mais a personalizada), usada no gráfico
--     comparativo do Tempo e no cartão da tarefa que alguém está contando.
--     Guarda-se o NÚMERO, e nunca o tom, pelo mesmo motivo de sempre: o tom
--     muda com a hora do dia (ver 41_cor_tarefa_projeto.sql e
--     Verao.Core/Modelos/CoresDoAplicativo.cs):
--         0                  ninguém escolheu — o aplicativo usa uma automática
--         1 a 10             a posição na lista de cores
--         16777216 ou mais   cor personalizada: 16777216 + o RGB de 24 bits
--     As pessoas que já existem recebem uma cor cada, em sequência pela data de
--     criação, para o gráfico já abrir com linhas diferentes umas das outras.
--
--  2. Pagamento parcial. Até hoje o salário era "tudo ou nada": o botão de
--     confirmar zerava a contagem. Agora o administrador pode pagar só uma
--     parte. Quanto já foi pago em partes fica em `parcial_pago`, e o valor a
--     receber passa a ser: o que as horas valem desde o último pagamento
--     COMPLETO, menos o que já foi pago em partes. O pagamento completo zera as
--     duas coisas (a data volta a ser "agora" e o parcial volta a zero).
--
--     Tudo passa pelas duas funções abaixo, e só por elas: a política de
--     `pagamento_membro` continua deixando o administrador escrever, mas o
--     aplicativo nunca faz PATCH direto — o mesmo acordo de
--     22_pagamento_pix.sql.
--
--  Rode ANTES de instalar a 0.9.8 em qualquer máquina: o aplicativo novo passa
--  a pedir `cor` (membro) e `parcial_pago` (pagamento_membro), e sem esta
--  migração o servidor recusa e o sincronismo dessas tabelas para. Versões
--  antigas continuam funcionando — só não enxergam o parcial, e o botão
--  "Pagamento feito" delas zera tudo como sempre. Pode rodar mais de uma vez.
-- ============================================================================

-- ---------------------------------------------------------------------------
--  1. Cor do integrante
-- ---------------------------------------------------------------------------
alter table membro add column if not exists cor integer not null default 0;

with ordem as (
    select id,
           ((row_number() over (partition by empresa_id order by criado_em, id) - 1) % 10 + 1) as nova
      from membro
     where cor = 0
)
update membro m set cor = o.nova from ordem o where m.id = o.id;

-- ---------------------------------------------------------------------------
--  2. Pagamento parcial
-- ---------------------------------------------------------------------------
alter table pagamento_membro add column if not exists parcial_pago numeric not null default 0;

-- O pagamento completo agora também zera o que foi pago em partes. A função já
-- existia (22_pagamento_pix.sql); ganha só essa linha e a conferência de que o
-- integrante é DESTE escritório — "security definer" ignora as regras de
-- acesso, então sem conferir seria possível mexer no de outro.
create or replace function marcar_pagamento_feito(p_membro_id uuid)
returns void
language plpgsql
security definer
set search_path = public
as $$
begin
    if not usuario_e_admin() then
        raise exception 'Apenas administradores podem confirmar pagamento.';
    end if;

    if not exists (select 1 from membro where id = p_membro_id and empresa_id = empresa_do_usuario()) then
        raise exception 'Integrante não encontrado neste escritório.';
    end if;

    insert into pagamento_membro (empresa_id, membro_id, ultimo_pagamento_em, parcial_pago)
    values (empresa_do_usuario(), p_membro_id, now(), 0)
    on conflict (membro_id) do update
        set ultimo_pagamento_em = excluded.ultimo_pagamento_em,
            parcial_pago        = 0;
end $$;

revoke all on function marcar_pagamento_feito(uuid) from public;
grant execute on function marcar_pagamento_feito(uuid) to authenticated;

-- Soma uma parte ao que já foi pago desde o último pagamento completo. Não
-- mexe na data: as horas continuam contando a partir dela, e o que muda é
-- quanto ainda falta.
create or replace function registrar_pagamento_parcial(p_membro_id uuid, p_valor numeric)
returns void
language plpgsql
security definer
set search_path = public
as $$
begin
    if not usuario_e_admin() then
        raise exception 'Apenas administradores podem registrar pagamento.';
    end if;

    if p_valor is null or p_valor <= 0 then
        raise exception 'O valor do pagamento parcial precisa ser maior que zero.';
    end if;

    if not exists (select 1 from membro where id = p_membro_id and empresa_id = empresa_do_usuario()) then
        raise exception 'Integrante não encontrado neste escritório.';
    end if;

    insert into pagamento_membro (empresa_id, membro_id, parcial_pago)
    values (empresa_do_usuario(), p_membro_id, round(p_valor, 2))
    on conflict (membro_id) do update
        set parcial_pago = pagamento_membro.parcial_pago + round(p_valor, 2);
end $$;

revoke all on function registrar_pagamento_parcial(uuid, numeric) from public;
grant execute on function registrar_pagamento_parcial(uuid, numeric) to authenticated;
