-- ============================================================================
--  GEA — regras de acesso
--
--  Tudo abaixo existe para responder uma pergunta só: "esta linha é da minha
--  empresa?". Se estas políticas estiverem erradas ou desligadas, qualquer
--  pessoa com o executável lê os dados de todos os escritórios.
-- ============================================================================

-- A empresa do usuário logado.
--
-- É "security definer" de propósito: ela precisa ler a tabela perfil ignorando
-- as próprias políticas, senão a política de perfil chamaria a função, que
-- leria perfil, que chamaria a política — recursão infinita.
create or replace function empresa_do_usuario()
returns uuid
language sql
stable
security definer
set search_path = public
as $$
    select empresa_id from perfil where id = auth.uid()
$$;

create or replace function usuario_e_admin()
returns boolean
language sql
stable
security definer
set search_path = public
as $$
    select coalesce((select admin from perfil where id = auth.uid()), false)
$$;

-- ---------------------------------------------------------------------------
--  Liga a proteção em todas as tabelas. Sem isto, as políticas não valem nada.
-- ---------------------------------------------------------------------------
alter table empresa          enable row level security;
alter table perfil           enable row level security;
alter table convite          enable row level security;
alter table membro           enable row level security;
alter table contato          enable row level security;
alter table projeto          enable row level security;
alter table coluna           enable row level security;
alter table tarefa           enable row level security;
alter table checklist_item   enable row level security;
alter table dia_sem_trabalho enable row level security;
alter table config           enable row level security;

-- ---------------------------------------------------------------------------
--  Empresa: cada um vê a sua. Só administrador altera.
-- ---------------------------------------------------------------------------
drop policy if exists empresa_ler on empresa;
create policy empresa_ler on empresa
    for select using (id = empresa_do_usuario());

drop policy if exists empresa_alterar on empresa;
create policy empresa_alterar on empresa
    for update using (id = empresa_do_usuario() and usuario_e_admin())
    with check (id = empresa_do_usuario());

-- Criar empresa não passa por aqui: passa pela função criar_empresa().

-- ---------------------------------------------------------------------------
--  Perfil: enxerga os colegas da própria empresa; edita só o próprio nome.
-- ---------------------------------------------------------------------------
drop policy if exists perfil_ler on perfil;
create policy perfil_ler on perfil
    for select using (empresa_id = empresa_do_usuario());

drop policy if exists perfil_alterar on perfil;
create policy perfil_alterar on perfil
    for update using (id = auth.uid())
    with check (id = auth.uid() and empresa_id = empresa_do_usuario());

-- ---------------------------------------------------------------------------
--  Convite: só administrador cria e enxerga. Aceitar passa por função.
-- ---------------------------------------------------------------------------
drop policy if exists convite_ler on convite;
create policy convite_ler on convite
    for select using (empresa_id = empresa_do_usuario() and usuario_e_admin());

drop policy if exists convite_criar on convite;
create policy convite_criar on convite
    for insert with check (empresa_id = empresa_do_usuario() and usuario_e_admin());

drop policy if exists convite_apagar on convite;
create policy convite_apagar on convite
    for delete using (empresa_id = empresa_do_usuario() and usuario_e_admin());

-- ---------------------------------------------------------------------------
--  Dados do escritório: mesma regra para todos, escrita de uma vez.
-- ---------------------------------------------------------------------------
do $$
declare
    t text;
begin
    foreach t in array array[
        'membro', 'contato', 'projeto', 'coluna', 'tarefa',
        'checklist_item', 'dia_sem_trabalho', 'config'
    ]
    loop
        execute format('drop policy if exists %I_da_empresa on %I', t, t);

        -- "using" filtra o que se pode ler, alterar e apagar.
        -- "with check" impede gravar linha carimbada com outra empresa —
        -- sem ele, dá para inserir dado dentro da empresa alheia.
        execute format($p$
            create policy %I_da_empresa on %I
                for all
                using (empresa_id = empresa_do_usuario())
                with check (empresa_id = empresa_do_usuario())
        $p$, t, t);
    end loop;
end $$;

-- ---------------------------------------------------------------------------
--  Permissões de tabela.
--
--  Política de linha só entra em cena depois que o papel tem permissão na
--  tabela. Declarar isto explicitamente evita depender de configuração padrão.
--  O papel "anon" (visitante não autenticado) não recebe nada.
-- ---------------------------------------------------------------------------
grant usage on schema public to authenticated;

grant select, insert, update, delete on
    membro, contato, projeto, coluna, tarefa,
    checklist_item, dia_sem_trabalho, config
to authenticated;

grant select on empresa, perfil to authenticated;
grant update on empresa, perfil to authenticated;
grant select, insert, delete on convite to authenticated;
