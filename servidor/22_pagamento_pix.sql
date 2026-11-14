-- ============================================================================
--  Tela de Salário: quanto cada pessoa tem a receber, QR code de PIX e
--  confirmação de pagamento.
--
--  Duas tabelas, de propósito, e não uma só. As duas guardam dado de uma
--  pessoa só, mas quem pode escrever em cada uma é diferente:
--
--  1. "chave_pix_membro" — a própria pessoa cadastra a própria chave PIX.
--     Dono e administrador podem ler e gravar a mesma linha.
--
--  2. "pagamento_membro" — só administrador grava "último pagamento
--     confirmado", e só através da função "marcar_pagamento_feito" abaixo.
--     A própria pessoa lê a própria linha (pra saber quando recebeu por
--     último), mas não escreve nela: se pudesse, bastaria uma requisição
--     direta pra zerar a própria contagem sem o PIX ter saído de verdade —
--     a mesma lição de 14_perfil_so_nome.sql, com dinheiro de verdade em
--     jogo desta vez.
--
--  Se as duas virassem uma tabela só, a política de UPDATE teria que
--  proteger coluna por coluna (grant update por coluna) — e o mecanismo de
--  sincronismo do aplicativo sempre reenvia a linha inteira ao gravar
--  qualquer campo dela (ver Espelho.SubirGravacaoAsync), então a coluna
--  protegida seria enviada de volta a cada troca de chave PIX e o servidor
--  recusaria a gravação inteira por falta de permissão nela. Separar em duas
--  tabelas evita esse conflito sem exigir nenhum caso especial no cliente.
-- ============================================================================

create table if not exists chave_pix_membro (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,
    membro_id   uuid not null references membro(id) on delete cascade,
    chave_pix   text not null default '',
    constraint chave_pix_membro_unico unique (membro_id)
);

create table if not exists pagamento_membro (
    id                    uuid primary key default gen_random_uuid(),
    empresa_id            uuid not null references empresa(id) on delete cascade,
    membro_id             uuid not null references membro(id) on delete cascade,
    ultimo_pagamento_em   timestamptz,
    constraint pagamento_membro_unico unique (membro_id)
);

alter table chave_pix_membro enable row level security;
alter table pagamento_membro enable row level security;

-- chave_pix_membro: administrador ou a própria pessoa, em qualquer operação.
drop policy if exists chave_pix_membro_acesso on chave_pix_membro;
create policy chave_pix_membro_acesso on chave_pix_membro
    for all using (
        empresa_id = empresa_do_usuario()
        and (
            usuario_e_admin()
            or membro_id in (select id from membro where usuario_id = auth.uid())
        )
    )
    with check (
        empresa_id = empresa_do_usuario()
        and (
            usuario_e_admin()
            or membro_id in (select id from membro where usuario_id = auth.uid())
        )
    );

-- pagamento_membro: leitura para administrador ou a própria pessoa;
-- gravação (insert/update/delete) só para administrador — e, na prática,
-- só pela função abaixo, nunca por PATCH direto do aplicativo.
drop policy if exists pagamento_membro_ler on pagamento_membro;
create policy pagamento_membro_ler on pagamento_membro
    for select using (
        empresa_id = empresa_do_usuario()
        and (
            usuario_e_admin()
            or membro_id in (select id from membro where usuario_id = auth.uid())
        )
    );

drop policy if exists pagamento_membro_gravar on pagamento_membro;
create policy pagamento_membro_gravar on pagamento_membro
    for all using (empresa_id = empresa_do_usuario() and usuario_e_admin())
    with check (empresa_id = empresa_do_usuario() and usuario_e_admin());

grant select, insert, update, delete on chave_pix_membro, pagamento_membro to authenticated;

-- ---------------------------------------------------------------------------
--  Confirmar pagamento: reinicia a contagem gravando "agora" como o último
--  pagamento. "security definer" para poder gravar mesmo com a política de
--  pagamento_membro_gravar checando de novo, por clareza e pelo mesmo motivo
--  de tornar_administrador — nenhuma ambiguidade sobre quem autorizou.
-- ---------------------------------------------------------------------------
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

    insert into pagamento_membro (empresa_id, membro_id, ultimo_pagamento_em)
    values (empresa_do_usuario(), p_membro_id, now())
    on conflict (membro_id) do update set ultimo_pagamento_em = excluded.ultimo_pagamento_em;
end $$;

revoke all on function marcar_pagamento_feito(uuid) from public;
grant execute on function marcar_pagamento_feito(uuid) to authenticated;

-- ---------------------------------------------------------------------------
--  Sincronismo — mesmo mecanismo genérico de sempre.
-- ---------------------------------------------------------------------------
do $$
declare
    t text;
begin
    foreach t in array array['chave_pix_membro', 'pagamento_membro']
    loop
        execute format(
            'alter table %I add column if not exists atualizado_em timestamptz
                 not null default now()', t);

        execute format(
            'create index if not exists ix_%s_atualizado on %I (empresa_id, atualizado_em)',
            t, t);

        execute format('drop trigger if exists %s_marcar on %I', t, t);
        execute format(
            'create trigger %s_marcar before insert or update on %I
                 for each row execute function marcar_atualizacao()', t, t);

        execute format('drop trigger if exists %s_removido on %I', t, t);
        execute format(
            'create trigger %s_removido after delete on %I
                 for each row execute function anotar_remocao()', t, t);

        if not exists (
            select 1 from pg_publication_tables
             where pubname = 'supabase_realtime'
               and schemaname = 'public'
               and tablename = t)
        then
            execute format('alter publication supabase_realtime add table %I', t);
        end if;
    end loop;
end $$;
