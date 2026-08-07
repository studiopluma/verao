-- ============================================================================
--  Correção: identificador próprio em dia_sem_trabalho e config
--
--  O que aconteceu:
--
--  Estas duas tabelas nasceram com chave composta — (empresa_id, data) e
--  (empresa_id, chave) — porque é assim que se pensa nelas: um dia por
--  escritório, uma configuração por escritório. Faz sentido no papel.
--
--  Só que o espelho local sincroniza toda tabela do mesmo jeito: cada linha
--  tem um identificador e é por ele que sobe, desce e é apagada. Sem coluna
--  "id" aqui, essas duas seriam as únicas exceções — e exceção em rotina de
--  sincronismo é onde bug se esconde.
--
--  A correção dá identificador próprio às duas e rebaixa a chave composta a
--  restrição de unicidade. A garantia continua a mesma (não dá para ter dois
--  registros do mesmo dia no mesmo escritório); o que muda é que agora existe
--  uma forma única de endereçar qualquer linha do banco.
--
--  Pode rodar mais de uma vez sem estragar nada.
-- ============================================================================

do $$
begin
    if not exists (select 1 from information_schema.columns
                    where table_schema = 'public'
                      and table_name = 'dia_sem_trabalho'
                      and column_name = 'id') then

        alter table dia_sem_trabalho drop constraint dia_sem_trabalho_pkey;
        alter table dia_sem_trabalho add column id uuid not null default gen_random_uuid();
        alter table dia_sem_trabalho add primary key (id);
        alter table dia_sem_trabalho add constraint dia_sem_trabalho_unico
              unique (empresa_id, data);
    end if;

    if not exists (select 1 from information_schema.columns
                    where table_schema = 'public'
                      and table_name = 'config'
                      and column_name = 'id') then

        alter table config drop constraint config_pkey;
        alter table config add column id uuid not null default gen_random_uuid();
        alter table config add primary key (id);
        alter table config add constraint config_unico unique (empresa_id, chave);
    end if;
end $$;
