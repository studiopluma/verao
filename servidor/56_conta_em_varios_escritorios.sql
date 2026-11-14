-- ============================================================================
--  56 — Uma conta (mesmo e-mail e senha) em mais de um escritório (1.0)
--
--  Pedido do dono, 14/11/2026: a mesma pessoa entra em vários escritórios, cada um
--  COMPLETAMENTE isolado do outro.
--
--  O desenho, e por que ele não reescreve as regras de acesso:
--
--   * `participacao (usuario, escritório, admin)`: a lista de escritórios de cada pessoa, com o
--     papel dela em CADA um (administradora num, comum noutro). É a fonte de verdade de "quem
--     participa de quê". O usuário só LÊ esta tabela; quem grava são as funções do servidor.
--
--   * `empresa_do_usuario()` continua devolvendo UM escritório, e é por isso que as dezenas de
--     políticas "empresa_id = empresa_do_usuario()" e a trava do SQL 54 seguem valendo sem mudar
--     uma vírgula. Quem muda é a resposta da função: o aplicativo manda o cabeçalho `X-Empresa`
--     em cada pedido, e a função confere que a pessoa PARTICIPA daquele escritório. Se não
--     participa, devolve nada (e nada é lido ou gravado). O cabeçalho é de cada janela: duas
--     janelas da mesma conta em escritórios diferentes não se atrapalham (estado global, no
--     banco, mandaria dado de um escritório para o espelho do outro).
--
--   * SEM cabeçalho: se a pessoa participa de EXATAMENTE um escritório, vale esse (é o que faz
--     o aplicativo antigo continuar funcionando). Com dois ou mais, devolve nada: NUNCA adivinha
--     o escritório, porque adivinhar errado mostraria dado de um escritório dentro do outro.
--
--   * `perfil` continua sendo a PESSOA (id da conta, nome). A coluna `empresa_id` dela vira o
--     "escritório de origem" e `perfil.admin` continua refletindo o papel NESSE escritório
--     (um gatilho mantém os dois em dia, inclusive quando o dono corrige à mão no SQL Editor).
--
--  O que NÃO se apaga: nenhuma linha de ninguém. A tabela nova é preenchida a partir de `perfil`;
--  nada é removido, e as colunas antigas ficam.
--
--  Decisões que não se enxergam no código:
--   * As funções criar_empresa e aceitar_convite deixam de recusar quem "já pertence a um
--     escritório"; passam a recusar só quem já participa DAQUELE escritório.
--   * `empresa_ler`/`perfil_ler`/`perfil_alterar` passam a enxergar TODOS os escritórios de que
--     a pessoa participa (precisa, para a tela "Qual escritório?" mostrar os nomes antes de
--     escolher). Continua sem enxergar nenhum de que NÃO participa.
--   * As regras de arquivos do Briefing (Storage) passam a conferir "participa do escritório
--     dono da pasta" em vez de "é o escritório ativo": o Storage não repassa cabeçalhos próprios
--     de forma confiável. Continua seguro: ninguém lê pasta de escritório de que não participa.
--   * O aviso em tempo real (Realtime) NÃO recebe o cabeçalho: quem participa de dois ou mais
--     escritórios fica sem o aviso imediato e vê as mudanças dos colegas na volta de segurança
--     (5 min). Quem tem um escritório só não perde nada.
--
--  Rodar ANTES do aplicativo novo. O aplicativo antigo continua funcionando (um escritório só).
--
--  Para desfazer (não apaga participações; só volta a regra de "um escritório"): ver o fim do arquivo.
--  Pode rodar mais de uma vez.
-- ============================================================================

-- ---------------------------------------------------------------------------
--  1. A tabela
-- ---------------------------------------------------------------------------
create table if not exists participacao (
    usuario_id uuid        not null references perfil(id)  on delete cascade,
    empresa_id uuid        not null references empresa(id) on delete cascade,
    admin      boolean     not null default false,
    criado_em  timestamptz not null default now(),
    primary key (usuario_id, empresa_id)
);

create index if not exists ix_participacao_empresa on participacao (empresa_id);

-- Quem existe hoje participa do escritório que o perfil já diz. Nada é apagado.
insert into participacao (usuario_id, empresa_id, admin)
select id, empresa_id, admin from perfil
on conflict (usuario_id, empresa_id) do nothing;

alter table participacao enable row level security;

revoke all on participacao from anon, authenticated;
grant select on participacao to authenticated;

-- Lê as próprias participações e as dos colegas do escritório ativo (para a tela de Equipe).
drop policy if exists participacao_ler on participacao;
create policy participacao_ler on participacao
    for select using (usuario_id = auth.uid() or empresa_id = empresa_do_usuario());

-- ---------------------------------------------------------------------------
--  2. O escritório ativo e o papel nele
-- ---------------------------------------------------------------------------
create or replace function empresa_do_usuario()
returns uuid
language plpgsql
stable
security definer
set search_path = public, pg_temp
as $$
declare
    v_usuario   uuid := auth.uid();
    v_cabecalho text;
    v_empresa   uuid;
    v_quantos   integer;
begin
    if v_usuario is null then
        return null;
    end if;

    -- O aplicativo diz, em cada pedido, em qual escritório aquela janela está.
    begin
        v_cabecalho := nullif(current_setting('request.headers', true), '')::json ->> 'x-empresa';
    exception when others then
        v_cabecalho := null;
    end;

    if v_cabecalho is not null and v_cabecalho <> '' then
        begin
            v_empresa := v_cabecalho::uuid;
        exception when others then
            return null;   -- cabeçalho que não é um identificador: nada de adivinhar
        end;

        -- Só vale se a pessoa PARTICIPA dele. Escritório alheio devolve nada.
        return (select empresa_id from participacao
                 where usuario_id = v_usuario and empresa_id = v_empresa);
    end if;

    -- Sem cabeçalho: só quem tem um escritório único (o aplicativo antigo, ou o SQL Editor).
    select count(*), (array_agg(empresa_id))[1] into v_quantos, v_empresa
      from participacao where usuario_id = v_usuario;

    if v_quantos = 1 then
        return v_empresa;
    end if;
    return null;
end;
$$;

create or replace function usuario_e_admin()
returns boolean
language sql
stable
security definer
set search_path = public, pg_temp
as $$
    select coalesce(
        (select p.admin from participacao p
          where p.usuario_id = auth.uid() and p.empresa_id = empresa_do_usuario()),
        false)
$$;

-- ---------------------------------------------------------------------------
--  3. perfil e participacao andam juntos (inclusive para correção à mão no SQL Editor)
-- ---------------------------------------------------------------------------
create or replace function perfil_para_participacao()
returns trigger
language plpgsql
security definer
set search_path = public, pg_temp
as $$
begin
    if tg_op = 'INSERT' then
        insert into participacao (usuario_id, empresa_id, admin)
        values (new.id, new.empresa_id, new.admin)
        on conflict (usuario_id, empresa_id) do nothing;
    else
        -- admin mudou no perfil: reflete no escritório de origem
        update participacao set admin = new.admin
         where usuario_id = new.id and empresa_id = new.empresa_id and admin is distinct from new.admin;
    end if;
    return null;
end;
$$;

revoke all on function perfil_para_participacao() from public, anon, authenticated;

drop trigger if exists perfil_para_participacao on perfil;
create trigger perfil_para_participacao
    after insert or update of admin on perfil
    for each row execute function perfil_para_participacao();

-- ---------------------------------------------------------------------------
--  4. Políticas que falavam "o meu único escritório"
-- ---------------------------------------------------------------------------
-- Os escritórios de que a pessoa participa (todos, não só o ativo): a tela "Qual escritório?"
-- precisa dos nomes ANTES de ela escolher. Escritório de que não participa continua invisível.
drop policy if exists empresa_ler on empresa;
create policy empresa_ler on empresa
    for select using (
        id = empresa_do_usuario()
        or id in (select empresa_id from participacao where usuario_id = auth.uid())
    );

drop policy if exists perfil_ler on perfil;
create policy perfil_ler on perfil
    for select using (
        id = auth.uid()
        or id in (select usuario_id from participacao where empresa_id = empresa_do_usuario())
    );

-- Só o próprio nome (a coluna "admin" não tem UPDATE para ninguém, ver 14). O escritório de
-- origem tem de ser um de que a pessoa participa.
drop policy if exists perfil_alterar on perfil;
create policy perfil_alterar on perfil
    for update using (id = auth.uid())
    with check (
        id = auth.uid()
        and empresa_id in (select empresa_id from participacao where usuario_id = auth.uid())
    );

-- ---------------------------------------------------------------------------
--  5. Funções que criam escritório, aceitam convite e mexem em administrador
-- ---------------------------------------------------------------------------
create or replace function criar_empresa(p_nome text, p_nome_usuario text, p_cnpj text default '', p_moeda text default 'BRL')
returns uuid
language plpgsql
security definer
set search_path = public
as $$
declare
    v_empresa uuid;
    v_nome    text := coalesce(nullif(trim(p_nome_usuario), ''), 'Sem nome');
    v_email   text;
begin
    if auth.uid() is null then
        raise exception 'É preciso estar autenticado.';
    end if;

    if coalesce(trim(p_nome), '') = '' then
        raise exception 'O nome do escritório é obrigatório.';
    end if;

    select email into v_email from auth.users where id = auth.uid();

    insert into empresa (nome, cnpj, moeda)
    values (trim(p_nome), coalesce(p_cnpj, ''), coalesce(nullif(p_moeda, ''), 'BRL'))
    returning id into v_empresa;

    -- A pessoa existe uma vez só (perfil); o escritório novo é uma participação a mais.
    insert into perfil (id, empresa_id, nome, email, admin)
    values (auth.uid(), v_empresa, v_nome, coalesce(v_email, ''), true)
    on conflict (id) do nothing;

    insert into participacao (usuario_id, empresa_id, admin)
    values (auth.uid(), v_empresa, true)
    on conflict (usuario_id, empresa_id) do update set admin = true;

    -- O quadro nasce utilizável.
    insert into coluna (empresa_id, nome, ordem, conclui) values
        (v_empresa, 'A fazer', 0, false),
        (v_empresa, 'Em andamento', 1, false),
        (v_empresa, 'Concluído', 2, true);

    -- Quem cria o escritório também vira integrante da equipe DELE (o nome pode ser outro em cada um).
    insert into membro (empresa_id, usuario_id, nome, iniciais, email)
    values (v_empresa, auth.uid(), v_nome, upper(left(v_nome, 2)), coalesce(v_email, ''));

    return v_empresa;
end;
$$;

create or replace function aceitar_convite(p_codigo text, p_nome_usuario text)
returns uuid
language plpgsql
security definer
set search_path = public
as $$
declare
    v_convite convite%rowtype;
    v_email   text;
    v_nome    text := coalesce(nullif(trim(p_nome_usuario), ''), 'Sem nome');
begin
    if auth.uid() is null then
        raise exception 'É preciso estar autenticado.';
    end if;

    select email into v_email from auth.users where id = auth.uid();

    select * into v_convite from convite where codigo = trim(p_codigo) limit 1;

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

    if exists (select 1 from participacao where usuario_id = auth.uid() and empresa_id = v_convite.empresa_id) then
        raise exception 'Você já participa deste escritório.';
    end if;

    insert into perfil (id, empresa_id, nome, email, admin)
    values (auth.uid(), v_convite.empresa_id, v_nome, coalesce(v_email, ''), false)
    on conflict (id) do nothing;

    insert into participacao (usuario_id, empresa_id, admin)
    values (auth.uid(), v_convite.empresa_id, false)
    on conflict (usuario_id, empresa_id) do nothing;

    insert into membro (empresa_id, usuario_id, nome, iniciais, email)
    select v_convite.empresa_id, auth.uid(), v_nome, upper(left(v_nome, 2)), coalesce(v_email, '')
     where not exists (select 1 from membro where empresa_id = v_convite.empresa_id and usuario_id = auth.uid());

    update convite set aceito_em = now(), aceito_por = auth.uid() where id = v_convite.id;

    return v_convite.empresa_id;
end;
$$;

-- O papel é por escritório: mexe na participação do escritório ATIVO, e o perfil acompanha
-- só se este for o escritório de origem dele.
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

    update participacao set admin = true
     where usuario_id = p_perfil_id and empresa_id = empresa_do_usuario();

    if not found then
        raise exception 'Pessoa não encontrada neste escritório.';
    end if;

    update perfil set admin = true where id = p_perfil_id and empresa_id = empresa_do_usuario();
end;
$$;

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

    update participacao set admin = false
     where usuario_id = p_perfil_id and empresa_id = empresa_do_usuario();

    if not found then
        raise exception 'Pessoa não encontrada neste escritório.';
    end if;

    update perfil set admin = false where id = p_perfil_id and empresa_id = empresa_do_usuario();
end;
$$;

-- ---------------------------------------------------------------------------
--  6. Arquivos do Briefing (Storage): participa do escritório dono da pasta
-- ---------------------------------------------------------------------------
do $$
declare
    pasta text := '(storage.foldername(name))[1] in (select empresa_id::text from public.participacao where usuario_id = auth.uid())';
begin
    drop policy if exists briefing_arquivos_apagar   on storage.objects;
    drop policy if exists briefing_arquivos_ler      on storage.objects;
    drop policy if exists briefing_imagens_apagar    on storage.objects;
    drop policy if exists briefing_imagens_atualizar on storage.objects;
    drop policy if exists briefing_imagens_gravar    on storage.objects;

    execute format($p$create policy briefing_arquivos_apagar on storage.objects
        for delete using (bucket_id = 'briefing-arquivos' and %s)$p$, pasta);
    execute format($p$create policy briefing_arquivos_ler on storage.objects
        for select using (bucket_id = 'briefing-arquivos' and %s)$p$, pasta);
    execute format($p$create policy briefing_imagens_apagar on storage.objects
        for delete using (bucket_id = 'briefing-imagens' and %s)$p$, pasta);
    execute format($p$create policy briefing_imagens_atualizar on storage.objects
        for update using (bucket_id = 'briefing-imagens' and %s)$p$, pasta);
    execute format($p$create policy briefing_imagens_gravar on storage.objects
        for insert with check (bucket_id = 'briefing-imagens' and %s)$p$, pasta);
end;
$$;

-- ============================================================================
--  Para desfazer (volta à regra "um escritório por conta"; NÃO apaga participações):
--
--    create or replace function empresa_do_usuario() returns uuid language sql stable security definer
--        set search_path = public as $f$ select empresa_id from perfil where id = auth.uid() $f$;
--    create or replace function usuario_e_admin() returns boolean language sql stable security definer
--        set search_path = public as $f$ select coalesce((select admin from perfil where id = auth.uid()), false) $f$;
--    drop trigger if exists perfil_para_participacao on perfil;
--    -- e restaurar as políticas empresa_ler / perfil_ler / perfil_alterar e as funções criar_empresa,
--    -- aceitar_convite, tornar_administrador, remover_administrador e as do Storage dos arquivos
--    -- 02_acesso.sql, 03_funcoes.sql, 06_correcao_convite.sql, 19_*.sql, 29_*.sql e 50_remover_administrador.sql.
-- ============================================================================
