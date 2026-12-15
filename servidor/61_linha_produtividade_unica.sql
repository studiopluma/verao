-- ---------------------------------------------------------------------------
--  61. Uma linha de Custo Fixo por pessoa e por escritório
-- ---------------------------------------------------------------------------
--  Por quê: o aplicativo cria a linha de uma pessoa quando não encontra uma. Um
--  computador novo (ou um espelho recém-criado) que abre o Custo Fixo ANTES de
--  receber as linhas do servidor não encontra nenhuma e cria uma padrão, com
--  valores zerados, para cada pessoa. O servidor não tinha regra de "uma por
--  pessoa" e guardava as duas: a tela mostrava a equipe em dobro e o custo
--  mensal somava em dobro (aconteceu em 17/11/2026, quatro pessoas da MANU).
--
--  Com esta regra o servidor recusa a segunda (23505). O aplicativo trata
--  recusa de regra do banco (23xxx) como definitiva: desfaz a tentativa e
--  baixa a linha verdadeira. Não é preciso atualizar o aplicativo.
--
--  Linhas SEM pessoa (membro_id nulo, custo lançado à mão) continuam livres:
--  no Postgres, nulos não se comparam entre si numa regra de unicidade.
--
--  Antes de rodar: não pode haver duas linhas da mesma pessoa. A conferência
--  abaixo para a migração com um recado, em vez de falhar no meio.
-- ---------------------------------------------------------------------------

do $$
begin
    if exists (
        select 1 from linha_produtividade
        where membro_id is not null
        group by empresa_id, membro_id
        having count(*) > 1
    ) then
        raise exception 'Ha pessoa com mais de uma linha em linha_produtividade: apague a duplicada (a de valores zerados) antes de rodar o 61.';
    end if;

    if not exists (
        select 1 from pg_constraint where conname = 'linha_produtividade_membro_unica'
    ) then
        alter table linha_produtividade
            add constraint linha_produtividade_membro_unica unique (empresa_id, membro_id);
    end if;
end $$;
