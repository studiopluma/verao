-- ============================================================================
--  Horas trabalhadas
--
--  Um registro é um intervalo: começou às 9h10, terminou às 11h40, nesta
--  tarefa, por esta pessoa. A duração não é coluna nenhuma — é a diferença
--  entre as duas pontas, calculada na hora de mostrar. Guardá-la criaria duas
--  respostas para a mesma pergunta, e a errada seria a que ninguém atualizou.
--
--  "fim" nulo quer dizer cronômetro correndo. Ele continua nulo se o
--  aplicativo fechar ou a máquina desligar: fechar sozinho, com a hora do
--  fechamento, inventaria um número que ninguém conferiu.
--
--  Rode depois do 11_modelos.sql. Pode rodar mais de uma vez.
-- ============================================================================

create table if not exists registro_tempo (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,

    -- Apagar a tarefa apaga as horas dela: hora sem tarefa não é relatório de
    -- nada, e ficaria pendurada para sempre sem tela que a mostrasse.
    tarefa_id   uuid not null references tarefa(id) on delete cascade,

    -- Quem trabalhou é a conta de acesso, não o cadastro de equipe. Se a conta
    -- sair do escritório, o registro fica — o trabalho aconteceu.
    usuario_id  uuid references perfil(id) on delete set null,

    inicio      timestamptz not null,
    fim         timestamptz,
    descricao   text not null default '',
    criado_em   timestamptz not null default now(),

    -- O banco recusa o intervalo invertido. É a única regra que não dá para
    -- confiar só à tela: uma correção digitada errada viraria hora negativa
    -- no total do mês.
    constraint tempo_fim_depois_do_inicio check (fim is null or fim >= inicio)
);

create index if not exists ix_tempo_empresa on registro_tempo (empresa_id, inicio);
create index if not exists ix_tempo_tarefa  on registro_tempo (tarefa_id, inicio);
create index if not exists ix_tempo_usuario on registro_tempo (usuario_id, inicio);

-- Um cronômetro aberto por pessoa. Sem isto, dois aplicativos abertos na mesma
-- conta contariam a mesma hora duas vezes, e o relatório do mês diria o dobro.
create unique index if not exists ix_tempo_aberto
    on registro_tempo (usuario_id) where fim is null;

-- ---------------------------------------------------------------------------
--  Mesma regra de sempre: cada escritório vê o seu
-- ---------------------------------------------------------------------------

alter table registro_tempo enable row level security;

drop policy if exists registro_tempo_da_empresa on registro_tempo;
create policy registro_tempo_da_empresa on registro_tempo
    for all using (empresa_id = empresa_do_usuario())
    with check (empresa_id = empresa_do_usuario());

grant select, insert, update, delete on registro_tempo to authenticated;
revoke all on registro_tempo from anon;

-- ---------------------------------------------------------------------------
--  Entra no sincronismo como todas as outras
-- ---------------------------------------------------------------------------

alter table registro_tempo
    add column if not exists atualizado_em timestamptz not null default now();

create index if not exists ix_registro_tempo_atualizado
    on registro_tempo (empresa_id, atualizado_em);

drop trigger if exists registro_tempo_marcar on registro_tempo;
create trigger registro_tempo_marcar before insert or update on registro_tempo
    for each row execute function marcar_atualizacao();

drop trigger if exists registro_tempo_removido on registro_tempo;
create trigger registro_tempo_removido after delete on registro_tempo
    for each row execute function anotar_remocao();

do $$
begin
    if not exists (
        select 1 from pg_publication_tables
         where pubname = 'supabase_realtime'
           and schemaname = 'public'
           and tablename = 'registro_tempo')
    then
        alter publication supabase_realtime add table registro_tempo;
    end if;
end $$;
