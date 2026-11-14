-- ============================================================================
--  55 — Fixa o search_path de quatro funções antigas (1.0)
--
--  O relatório de segurança do Supabase (get_advisors) apontava `function_search_path_mutable` em:
--      marcar_atualizacao, preservar_horas_da_tarefa_concluida, tabelas_com_mudanca,
--      registro_tempo_proteger.
--  Sem search_path fixo, uma função resolve nomes de tabela pelo caminho de BUSCA de quem a chama; em
--  tese alguém com permissão de criar objetos poderia pôr uma tabela com o mesmo nome em outro esquema
--  e fazer a função usá-la. Aqui ninguém de fora cria objetos, então é endurecimento, não correção de
--  um estrago: o corpo das funções NÃO muda, só de onde elas procuram nomes.
--
--  Não reescreve os arquivos já aplicados (08/12/37/46...): é um ALTER FUNCTION por cima. Procura as
--  funções pelo NOME (todas as assinaturas), então não depende de lembrar os argumentos.
--
--  Para desfazer (por função):  alter function public.<nome>(<args>) reset search_path;
--  Pode rodar mais de uma vez.
-- ============================================================================

do $$
declare f record;
begin
    for f in
        select p.oid::regprocedure::text as assinatura
        from pg_proc p
        where p.pronamespace = 'public'::regnamespace
          and p.proname in ('marcar_atualizacao', 'preservar_horas_da_tarefa_concluida',
                            'tabelas_com_mudanca', 'registro_tempo_proteger')
    loop
        execute format('alter function %s set search_path = public, pg_temp', f.assinatura);
    end loop;
end;
$$;
