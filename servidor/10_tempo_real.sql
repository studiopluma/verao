-- ============================================================================
--  Tempo real e bloqueio de edição
--
--  Duas coisas diferentes que dependem do mesmo canal:
--
--    1. Avisar as outras máquinas assim que algo muda, em vez de esperar o
--       próximo ciclo. O aviso é só um toque no ombro: quem busca o dado
--       continua sendo a sincronização incremental, que passa pelas regras de
--       acesso. Se um aviso vazasse de outro escritório, o pior que aconteceria
--       seria uma consulta à toa — nunca um dado alheio na tela.
--
--    2. Impedir que duas pessoas editem a mesma ficha ao mesmo tempo. Sem isso,
--       quem salvar por último apaga o trabalho do outro sem ninguém perceber.
--
--  Pode rodar mais de uma vez sem estragar nada.
-- ============================================================================

-- ---------------------------------------------------------------------------
--  1. Quais tabelas anunciam suas mudanças
-- ---------------------------------------------------------------------------
--
--  "removido" entra na lista de propósito: exclusão não avisa direito por si
--  só — a linha some e não sobra o que anunciar. Como toda exclusão já grava
--  ali, escutar as inserções dessa tabela é o jeito confiável de saber que
--  alguém apagou alguma coisa.

do $$
declare
    t text;
begin
    foreach t in array array[
        'membro', 'contato', 'projeto', 'coluna', 'tarefa',
        'checklist_item', 'dia_sem_trabalho', 'config',
        'removido', 'bloqueio'
    ]
    loop
        -- bloqueio ainda não existe na primeira execução; ela entra depois.
        if to_regclass('public.' || t) is null then
            continue;
        end if;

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

-- ---------------------------------------------------------------------------
--  2. Quem está editando o quê
-- ---------------------------------------------------------------------------
--
--  Todo bloqueio vence. O aplicativo pode fechar sozinho, a máquina pode
--  hibernar, a pessoa pode sair para o almoço com a ficha aberta. Bloqueio que
--  não vence deixa uma tarefa travada para sempre e ninguém sabe por quê.
--
--  Quem está com a ficha aberta renova a cada 30 segundos; o prazo é de 90.
--  Some quem sumiu, em um minuto e meio, sem ninguém precisar fazer nada.

create table if not exists bloqueio (
    empresa_id  uuid not null,
    tabela      text not null,
    linha_id    uuid not null,
    usuario_id  uuid not null,
    nome        text not null default '',
    expira_em   timestamptz not null,
    primary key (empresa_id, tabela, linha_id)
);

create index if not exists ix_bloqueio_expira on bloqueio (expira_em);

alter table bloqueio enable row level security;

drop policy if exists bloqueio_da_empresa on bloqueio;
create policy bloqueio_da_empresa on bloqueio
    for select using (empresa_id = empresa_do_usuario());

-- Ninguém escreve aqui pela API. Travar e soltar passam pelas funções abaixo,
-- que rodam com privilégio e conferem quem está pedindo — senão daria para
-- soltar o bloqueio alheio, ou travar a ficha de outro escritório.
revoke all on bloqueio from anon, authenticated;
grant select on bloqueio to authenticated;

-- ---------------------------------------------------------------------------
--  Pedir a edição de uma ficha
-- ---------------------------------------------------------------------------
--
--  Devolve o nome de quem está com ela, ou vazio quando o pedido foi aceito.
--  Serve tanto para pedir quanto para renovar: chamar de novo com a ficha já
--  sua apenas empurra o prazo para frente.

create or replace function travar(p_tabela text, p_linha uuid)
returns text
language plpgsql
security definer
set search_path = public
as $$
declare
    v_empresa uuid := empresa_do_usuario();
    v_dono    uuid;
    v_nome    text;
begin
    if v_empresa is null then
        raise exception 'Você não pertence a nenhum escritório.';
    end if;

    -- Limpeza oportunista: sai mais barato do que uma rotina agendada, e
    -- acontece exatamente quando importa.
    delete from bloqueio where expira_em < now();

    insert into bloqueio (empresa_id, tabela, linha_id, usuario_id, nome, expira_em)
    select v_empresa, p_tabela, p_linha, auth.uid(),
           coalesce((select nome from perfil where id = auth.uid()), ''),
           now() + interval '90 seconds'
        on conflict (empresa_id, tabela, linha_id) do update
           set expira_em = now() + interval '90 seconds',
               usuario_id = auth.uid(),
               nome = excluded.nome
         where bloqueio.usuario_id = auth.uid();

    select usuario_id, nome into v_dono, v_nome
      from bloqueio
     where empresa_id = v_empresa and tabela = p_tabela and linha_id = p_linha;

    -- Sem dono é o caso de a inserção ter sido barrada pelo "where" acima e a
    -- linha ter vencido no meio do caminho. Tratar como ocupado é o lado
    -- seguro: na próxima tentativa, um segundo depois, ela estará livre.
    if v_dono is null then
        return 'outra pessoa';
    end if;

    return case when v_dono = auth.uid() then '' else v_nome end;
end $$;

-- ---------------------------------------------------------------------------
--  Devolver a ficha
-- ---------------------------------------------------------------------------

create or replace function soltar(p_tabela text, p_linha uuid)
returns void
language plpgsql
security definer
set search_path = public
as $$
begin
    -- Só o próprio dono solta. Sem esta condição, qualquer um derrubaria o
    -- bloqueio de qualquer outro, e o bloqueio deixaria de significar algo.
    delete from bloqueio
     where empresa_id = empresa_do_usuario()
       and tabela = p_tabela
       and linha_id = p_linha
       and usuario_id = auth.uid();
end $$;

revoke all on function travar(text, uuid) from public, anon;
revoke all on function soltar(text, uuid) from public, anon;
grant execute on function travar(text, uuid) to authenticated;
grant execute on function soltar(text, uuid) to authenticated;

-- ---------------------------------------------------------------------------
--  3. A publicação de novo, agora que "bloqueio" existe
-- ---------------------------------------------------------------------------

do $$
begin
    if not exists (
        select 1 from pg_publication_tables
         where pubname = 'supabase_realtime'
           and schemaname = 'public'
           and tablename = 'bloqueio')
    then
        alter publication supabase_realtime add table bloqueio;
    end if;
end $$;
