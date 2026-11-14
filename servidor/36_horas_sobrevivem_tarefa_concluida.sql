-- ============================================================================
--  As horas sobrevivem quando se apaga uma tarefa concluída (0.9.6)
--
--  Até aqui, apagar uma tarefa apagava junto TODAS as horas registradas nela,
--  de todas as pessoas (12_tempo.sql, "on delete cascade"). Quem limpava a
--  coluna "Concluído" para deixar o quadro leve destruía, sem ver, o registro
--  de trabalho da equipe — e as horas a receber de cada um dependem dele.
--
--  Regra nova: ao apagar uma tarefa CONCLUÍDA, as horas dela ficam, soltas
--  (sem tarefa). Elas continuam valendo para as horas a receber e aparecem na
--  tela de Tempo como "(tarefa removida)". Apagar uma tarefa que NÃO está
--  concluída continua apagando as horas dela, como antes: o app agora avisa
--  quantas são, antes de confirmar.
--
--  Como funciona: a hora passa a poder ficar sem tarefa (tarefa_id nulo), e um
--  gatilho que roda ANTES de a tarefa ser apagada solta as horas dela se ela
--  estiver concluída. Quando o "cascade" chega, não encontra mais nenhuma hora
--  ligada àquela tarefa — então não apaga nada. O mesmo vale quando a tarefa
--  some por outro caminho (apagar o projeto, tirar um template do projeto).
--
--  ORDEM DE INSTALAÇÃO — o contrário do habitual, e vale ler:
--  rode este arquivo DEPOIS de todos terem instalado a versão 0.9.6 (ou
--  superior). A versão anterior do aplicativo não sabe ler hora sem tarefa e
--  quebraria a tela de Tempo no primeiro registro solto. A 0.9.6 lê as duas
--  formas, e este arquivo, sozinho, não muda nada no que já existe.
--
--  Pode rodar mais de uma vez.
-- ============================================================================

alter table registro_tempo
    alter column tarefa_id drop not null;

create or replace function preservar_horas_da_tarefa_concluida()
returns trigger
language plpgsql
as $$
begin
    if old.concluida_em is not null then
        update registro_tempo
           set tarefa_id = null
         where tarefa_id = old.id;
    end if;

    return old;
end;
$$;

drop trigger if exists tarefa_preservar_horas on tarefa;
create trigger tarefa_preservar_horas
    before delete on tarefa
    for each row execute function preservar_horas_da_tarefa_concluida();
