-- ============================================================================
--  Sugestões para o aplicativo, com voto (0.9.10)
--
--  Qualquer pessoa que usa o Verão escreve uma sugestão, e TODO MUNDO que usa o
--  Verão — de qualquer escritório — vê a lista e dá like ou deslike. É a única
--  lista do aplicativo que atravessa escritórios; todo o resto continua preso ao
--  escritório (ver 02_acesso.sql). Duas tabelas:
--
--  sugestao       o texto, quem escreveu (`autor_id`) e quando. Não guarda nome
--                 nenhum: a tela não mostra autoria, então não se coleta. O
--                 `autor_id` é só um número que nenhum outro escritório consegue
--                 ligar a uma pessoa (a tabela de perfis continua fechada); serve
--                 para a pessoa poder apagar a PRÓPRIA sugestão.
--  sugestao_voto  um voto por pessoa por sugestão (`valor` 1 = like, -1 =
--                 deslike, 0 = tirou o voto). Cada pessoa só grava, troca e tira o
--                 PRÓPRIO voto; isso é regra do banco, não da tela.
--
--  NADA É APAGADO DE VERDADE. Apagar uma sugestão marca `apagada`; tirar o voto
--  grava 0. Existe um motivo: o aviso de "esta linha foi removida" do
--  sincronismo (tabela `removido`) é por escritório. Uma linha apagada de fato
--  ficaria para sempre nos computadores dos outros escritórios, que nunca
--  seriam avisados. Marcar é um UPDATE comum, e todo mundo o recebe.
--
--  Quem apaga: só o autor. Administrador de um escritório não tem poder sobre
--  texto de gente de outro. Moderação (se um dia for preciso) é um UPDATE no SQL
--  Editor do Supabase pelo dono do produto.
--
--  ATENÇÃO, privacidade: o texto de uma sugestão é lido por todos os escritórios.
--  A tela avisa quem escreve para não colocar nome de cliente ou dado de projeto.
--
--  Idempotente e seguro sobre a versão anterior desta migração (que era por
--  escritório e guardava o nome do autor): recria as regras, tira o nome e troca
--  o apagar de verdade por `apagada`.
--
--  Também recria a função `tabelas_com_mudanca` com as duas tabelas novas.
--
--  Rode ANTES de instalar a 0.9.10 em qualquer máquina: o aplicativo novo passa
--  a pedir as duas tabelas, e sem esta migração o servidor recusa e o
--  sincronismo para. Versões antigas não sabem destas tabelas e continuam
--  funcionando. Pode rodar mais de uma vez.
-- ============================================================================

create table if not exists sugestao (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,
    autor_id    uuid references perfil(id) on delete set null,
    texto       text not null,
    apagada     boolean not null default false,
    criado_em   timestamptz not null default now(),
    constraint sugestao_texto_nao_vazio check (length(btrim(texto)) > 0)
);

alter table sugestao add column if not exists apagada boolean not null default false;
alter table sugestao drop column if exists autor_nome;

create index if not exists ix_sugestao_criada on sugestao (criado_em desc);

create table if not exists sugestao_voto (
    id           uuid primary key default gen_random_uuid(),
    empresa_id   uuid not null references empresa(id) on delete cascade,
    sugestao_id  uuid not null references sugestao(id) on delete cascade,
    usuario_id   uuid not null references perfil(id) on delete cascade,
    valor        integer not null,
    criado_em    timestamptz not null default now(),
    constraint sugestao_voto_unico unique (sugestao_id, usuario_id)
);

-- 0 é "tirei o meu voto": a linha fica, para a mudança chegar aos outros escritórios.
alter table sugestao_voto drop constraint if exists sugestao_voto_valor_check;
alter table sugestao_voto add constraint sugestao_voto_valor_check check (valor in (1, -1, 0));

create index if not exists ix_sugestao_voto_sugestao on sugestao_voto (sugestao_id);

-- ---------------------------------------------------------------------------
--  Regras de acesso
-- ---------------------------------------------------------------------------

alter table sugestao       enable row level security;
alter table sugestao_voto  enable row level security;

-- Ler: qualquer pessoa autenticada, de qualquer escritório. Esta é a exceção.
drop policy if exists sugestao_ler on sugestao;
create policy sugestao_ler on sugestao
    for select to authenticated
    using (true);

-- Escrever em nome de outra pessoa não dá: o autor é sempre quem está logado.
drop policy if exists sugestao_incluir on sugestao;
create policy sugestao_incluir on sugestao
    for insert to authenticated
    with check (empresa_id = empresa_do_usuario() and autor_id = auth.uid());

-- Só o autor altera (é assim que apaga: marca `apagada`).
drop policy if exists sugestao_alterar on sugestao;
create policy sugestao_alterar on sugestao
    for update to authenticated
    using (autor_id = auth.uid())
    with check (autor_id = auth.uid());

-- Apagar de verdade ninguém apaga pelo aplicativo.
drop policy if exists sugestao_apagar on sugestao;

drop policy if exists sugestao_voto_ler on sugestao_voto;
create policy sugestao_voto_ler on sugestao_voto
    for select to authenticated
    using (true);

-- Só o próprio voto: incluir e trocar (inclusive para 0).
drop policy if exists sugestao_voto_proprio on sugestao_voto;
create policy sugestao_voto_proprio on sugestao_voto
    for all to authenticated
    using (usuario_id = auth.uid())
    with check (empresa_id = empresa_do_usuario() and usuario_id = auth.uid());

grant select, insert, update on sugestao to authenticated;
grant select, insert, update on sugestao_voto to authenticated;
revoke delete on sugestao from authenticated;
revoke delete on sugestao_voto from authenticated;
revoke all on sugestao from anon;
revoke all on sugestao_voto from anon;

-- ---------------------------------------------------------------------------
--  Sincronismo — o mesmo mecanismo genérico de sempre, só que sem o aviso de
--  remoção (nada é removido: ver acima)
-- ---------------------------------------------------------------------------

alter table sugestao      add column if not exists atualizado_em timestamptz not null default now();
alter table sugestao_voto add column if not exists atualizado_em timestamptz not null default now();

drop index if exists ix_sugestao_atualizado;
drop index if exists ix_sugestao_voto_atualizado;
create index if not exists ix_sugestao_atualizada on sugestao (atualizado_em);
create index if not exists ix_sugestao_voto_atualizado_em on sugestao_voto (atualizado_em);

drop trigger if exists sugestao_marcar on sugestao;
create trigger sugestao_marcar before insert or update on sugestao
    for each row execute function marcar_atualizacao();

drop trigger if exists sugestao_voto_marcar on sugestao_voto;
create trigger sugestao_voto_marcar before insert or update on sugestao_voto
    for each row execute function marcar_atualizacao();

drop trigger if exists sugestao_removido on sugestao;
drop trigger if exists sugestao_voto_removido on sugestao_voto;

do $$
declare
    t text;
begin
    foreach t in array array['sugestao', 'sugestao_voto']
    loop
        if not exists (
            select 1 from pg_publication_tables
             where pubname = 'supabase_realtime' and schemaname = 'public' and tablename = t)
        then
            execute format('alter publication supabase_realtime add table %I', t);
        end if;
    end loop;
end $$;

-- ---------------------------------------------------------------------------
--  A pergunta única do sincronismo, agora com as duas tabelas
-- ---------------------------------------------------------------------------

create or replace function tabelas_com_mudanca(p_desde timestamptz)
returns table (tabela text, mudou boolean)
language sql
stable
as $$
    select 'coluna'::text, exists (select 1 from coluna where atualizado_em >= p_desde)
    union all select 'membro',                       exists (select 1 from membro where atualizado_em >= p_desde)
    union all select 'tipo_projeto',                 exists (select 1 from tipo_projeto where atualizado_em >= p_desde)
    union all select 'contato',                      exists (select 1 from contato where atualizado_em >= p_desde)
    union all select 'projeto',                      exists (select 1 from projeto where atualizado_em >= p_desde)
    union all select 'tarefa',                       exists (select 1 from tarefa where atualizado_em >= p_desde)
    union all select 'checklist_item',               exists (select 1 from checklist_item where atualizado_em >= p_desde)
    union all select 'registro_tempo',               exists (select 1 from registro_tempo where atualizado_em >= p_desde)
    union all select 'dia_sem_trabalho',             exists (select 1 from dia_sem_trabalho where atualizado_em >= p_desde)
    union all select 'config',                       exists (select 1 from config where atualizado_em >= p_desde)
    union all select 'modelo',                       exists (select 1 from modelo where atualizado_em >= p_desde)
    union all select 'modelo_tarefa',                exists (select 1 from modelo_tarefa where atualizado_em >= p_desde)
    union all select 'modelo_item',                  exists (select 1 from modelo_item where atualizado_em >= p_desde)
    union all select 'tipo_projeto_fator_historico', exists (select 1 from tipo_projeto_fator_historico where atualizado_em >= p_desde)
    union all select 'custo_fixo_item',              exists (select 1 from custo_fixo_item where atualizado_em >= p_desde)
    union all select 'linha_produtividade',          exists (select 1 from linha_produtividade where atualizado_em >= p_desde)
    union all select 'pedagio_item',                 exists (select 1 from pedagio_item where atualizado_em >= p_desde)
    union all select 'precificacao_config',          exists (select 1 from precificacao_config where atualizado_em >= p_desde)
    union all select 'chave_pix_membro',             exists (select 1 from chave_pix_membro where atualizado_em >= p_desde)
    union all select 'pagamento_membro',             exists (select 1 from pagamento_membro where atualizado_em >= p_desde)
    union all select 'briefing_resposta',            exists (select 1 from briefing_resposta where atualizado_em >= p_desde)
    union all select 'coluna_crm',                   exists (select 1 from coluna_crm where atualizado_em >= p_desde)
    union all select 'lead_crm',                     exists (select 1 from lead_crm where atualizado_em >= p_desde)
    union all select 'categoria_lancamento',         exists (select 1 from categoria_lancamento where atualizado_em >= p_desde)
    union all select 'entradas_saidas',              exists (select 1 from entradas_saidas where atualizado_em >= p_desde)
    union all select 'documento_modelo',             exists (select 1 from documento_modelo where atualizado_em >= p_desde)
    union all select 'documento_gerado',             exists (select 1 from documento_gerado where atualizado_em >= p_desde)
    union all select 'sugestao',                     exists (select 1 from sugestao where atualizado_em >= p_desde)
    union all select 'sugestao_voto',                exists (select 1 from sugestao_voto where atualizado_em >= p_desde)
    union all select 'removido',                     exists (select 1 from removido where em >= p_desde)
$$;

revoke all on function tabelas_com_mudanca(timestamptz) from public, anon;
grant execute on function tabelas_com_mudanca(timestamptz) to authenticated;
