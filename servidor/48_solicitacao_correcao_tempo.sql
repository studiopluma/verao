-- ============================================================================
--  Solicitação de correção de horário (0.9.12)
--
--  Quem não é administrador não corrige dia, início e fim de uma hora (ver
--  46_bloqueio_lancamento_de_horas.sql). Em vez de só recusar, o aplicativo agora
--  deixa a pessoa PEDIR a correção: o novo horário que ela digitou vira uma
--  solicitação, e um administrador aprova ou recusa. A hora original continua
--  como estava até alguém aprovar.
--
--  solicitacao_tempo
--      registro_id         a hora que se quer corrigir
--      solicitante_id      quem pediu (sempre a conta que está logada)
--      inicio_anterior /
--      fim_anterior        o horário que a hora tinha NA HORA do pedido: a tela do
--                          administrador mostra "de ... para ..." sem depender de
--                          a hora ter mudado desde então
--      novo_inicio /
--      novo_fim            o que a pessoa pediu (novo_fim nulo: o cronômetro ainda
--                          corria, e só o início está sendo corrigido)
--      motivo              por quê (opcional)
--      situacao            pendente | aprovada | recusada
--      decidido_por /
--      decidido_em         quem decidiu e quando
--
--  Quem vê: o administrador vê as do escritório; quem não é administrador vê as
--  PRÓPRIAS (é assim que acompanha se foi aprovada). Quem pede: só em nome de si e
--  só para uma hora que é sua. Quem decide: só administrador. Quem não é
--  administrador pode mexer na própria solicitação SÓ enquanto ela está pendente
--  (o aplicativo sobe cada linha com INSERT ... ON CONFLICT, e se a primeira
--  tentativa chegou mas a resposta se perdeu, a segunda cai no "alterar" — sem
--  esta regra a fila de envio da pessoa ficaria presa).
--
--  Aprovar NÃO muda a hora por aqui: o aplicativo do administrador grava o novo
--  horário na hora (ele pode, ver 46) e marca a solicitação como aprovada. São
--  duas gravações; se só uma chegar, a solicitação fica pendente e o administrador
--  aprova de novo, sem estrago (aplicar o mesmo horário duas vezes dá no mesmo).
--
--  Nada é apagado pelo aplicativo: o histórico de quem pediu e quem decidiu fica.
--  Se a hora for excluída, as solicitações dela vão junto (on delete cascade).
--
--  Também recria `tabelas_com_mudanca` com a tabela nova.
--
--  Rode ANTES de instalar a 0.9.12: o aplicativo novo pede a tabela, e sem esta
--  migração o servidor recusa e o sincronismo para. Versões antigas não sabem
--  desta tabela e continuam funcionando. Pode rodar mais de uma vez.
-- ============================================================================

create table if not exists solicitacao_tempo (
    id               uuid primary key default gen_random_uuid(),
    empresa_id       uuid not null references empresa(id) on delete cascade,
    registro_id      uuid not null references registro_tempo(id) on delete cascade,
    solicitante_id   uuid references perfil(id) on delete set null,
    inicio_anterior  timestamptz not null,
    fim_anterior     timestamptz,
    novo_inicio      timestamptz not null,
    novo_fim         timestamptz,
    motivo           text not null default '',
    situacao         text not null default 'pendente',
    decidido_por     uuid references perfil(id) on delete set null,
    decidido_em      timestamptz,
    criado_em        timestamptz not null default now(),
    constraint solicitacao_tempo_situacao check (situacao in ('pendente', 'aprovada', 'recusada')),
    constraint solicitacao_tempo_intervalo check (novo_fim is null or novo_fim >= novo_inicio)
);

create index if not exists ix_solicitacao_tempo_empresa  on solicitacao_tempo (empresa_id, situacao);
create index if not exists ix_solicitacao_tempo_registro on solicitacao_tempo (registro_id);

-- ---------------------------------------------------------------------------
--  Regras de acesso
-- ---------------------------------------------------------------------------

alter table solicitacao_tempo enable row level security;

-- Ler: administrador, as do escritório; os demais, só as próprias.
drop policy if exists solicitacao_tempo_ler on solicitacao_tempo;
create policy solicitacao_tempo_ler on solicitacao_tempo
    for select to authenticated
    using (empresa_id = empresa_do_usuario()
           and (usuario_e_admin() or solicitante_id = auth.uid()));

-- Pedir: em nome de si, para uma hora SUA, já nascendo pendente.
drop policy if exists solicitacao_tempo_pedir on solicitacao_tempo;
create policy solicitacao_tempo_pedir on solicitacao_tempo
    for insert to authenticated
    with check (
        empresa_id = empresa_do_usuario()
        and solicitante_id = auth.uid()
        and situacao = 'pendente'
        and decidido_por is null
        and exists (select 1 from registro_tempo r
                     where r.id = registro_id and r.usuario_id = auth.uid()));

-- Quem pediu mexe no próprio pedido enquanto ele está pendente.
drop policy if exists solicitacao_tempo_ajustar on solicitacao_tempo;
create policy solicitacao_tempo_ajustar on solicitacao_tempo
    for update to authenticated
    using (empresa_id = empresa_do_usuario() and solicitante_id = auth.uid() and situacao = 'pendente')
    with check (empresa_id = empresa_do_usuario() and solicitante_id = auth.uid()
                and situacao = 'pendente' and decidido_por is null);

-- Decidir: só administrador, no próprio escritório.
drop policy if exists solicitacao_tempo_decidir on solicitacao_tempo;
create policy solicitacao_tempo_decidir on solicitacao_tempo
    for update to authenticated
    using (empresa_id = empresa_do_usuario() and usuario_e_admin())
    with check (empresa_id = empresa_do_usuario() and usuario_e_admin());

-- Apagar de verdade ninguém apaga pelo aplicativo.
drop policy if exists solicitacao_tempo_apagar on solicitacao_tempo;

grant select, insert, update on solicitacao_tempo to authenticated;
revoke delete on solicitacao_tempo from authenticated;
revoke all on solicitacao_tempo from anon;

-- ---------------------------------------------------------------------------
--  Sincronismo — o mesmo mecanismo genérico das outras tabelas
-- ---------------------------------------------------------------------------

alter table solicitacao_tempo add column if not exists atualizado_em timestamptz not null default now();

create index if not exists ix_solicitacao_tempo_atualizada on solicitacao_tempo (empresa_id, atualizado_em);

drop trigger if exists solicitacao_tempo_marcar on solicitacao_tempo;
create trigger solicitacao_tempo_marcar before insert or update on solicitacao_tempo
    for each row execute function marcar_atualizacao();

drop trigger if exists solicitacao_tempo_removido on solicitacao_tempo;
create trigger solicitacao_tempo_removido after delete on solicitacao_tempo
    for each row execute function anotar_remocao();

do $$
begin
    if not exists (
        select 1 from pg_publication_tables
         where pubname = 'supabase_realtime' and schemaname = 'public'
           and tablename = 'solicitacao_tempo')
    then
        alter publication supabase_realtime add table solicitacao_tempo;
    end if;
end $$;

-- ---------------------------------------------------------------------------
--  A pergunta única do sincronismo, agora com a tabela nova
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
    union all select 'solicitacao_tempo',            exists (select 1 from solicitacao_tempo where atualizado_em >= p_desde)
    union all select 'removido',                     exists (select 1 from removido where em >= p_desde)
$$;

revoke all on function tabelas_com_mudanca(timestamptz) from public, anon;
grant execute on function tabelas_com_mudanca(timestamptz) to authenticated;
