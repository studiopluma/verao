-- ============================================================================
--  Publicação do Briefing — a tabela que recebe a resposta do cliente final,
--  e as duas funções que o site público (sem login, papel "anon") usa para
--  ler a configuração do escritório certo e gravar essa resposta.
--
--  Descrito em claude/verao-publicacao-briefing.md. Rode depois do
--  17_precificacao_publica.sql. Pode rodar mais de uma vez.
--
--  O ponto sensível inteiro deste arquivo é este: hoje "anon" não recebe
--  nada (ver o comentário em 02_acesso.sql) — e continua sendo assim. Em vez
--  de abrir uma política de linha para anon nas tabelas (que exigiria confiar
--  no que o cliente final manda), as duas únicas portas de entrada são
--  funções "security definer" bem estreitas: uma só lê o que a página
--  pública precisa pra se desenhar, a outra só grava a resposta — e as duas
--  refazem a checagem de "este formulário existe e está publicado?" por
--  conta própria, nunca confiando em um empresa_id vindo do navegador.
-- ============================================================================

-- ---------------------------------------------------------------------------
--  1. A tabela que guarda a resposta do cliente final.
-- ---------------------------------------------------------------------------

-- Nome "briefing_resposta", e não "lead": a Fase 2 (crm-comercial-funil.md)
-- ainda não existe, então não há por enquanto uma tabela "lead" pra
-- alimentar. Quando o módulo Comercial nascer, esta tabela vira a origem de
-- um lead na coluna "Briefing" do funil — não precisa (nem deve) virar a
-- tabela "lead" em si, que vai ter campos que uma resposta de formulário
-- sozinha não tem (etapa do funil, histórico de contato, e assim por diante).
create table if not exists briefing_resposta (
    id          uuid primary key default gen_random_uuid(),
    empresa_id  uuid not null references empresa(id) on delete cascade,

    nome        text not null default '',
    email       text not null default '',
    telefone    text not null default '',
    endereco    text not null default '',

    -- Chave = BlocoFormulario.Id, valor = a resposta daquele bloco (texto,
    -- número, lista de ids marcados, conforme o tipo). Jsonb e não uma
    -- coluna por pergunta porque o formulário é montado pelo escritório —
    -- não há como saber de antemão quais perguntas vão existir.
    respostas   jsonb not null default '{}'::jsonb,

    criado_em   timestamptz not null default now()
);

create index if not exists ix_briefing_resposta_empresa on briefing_resposta (empresa_id, criado_em desc);

-- ---------------------------------------------------------------------------
--  2. Regras de acesso da tabela — igual a qualquer outra: só o próprio
--     escritório vê as respostas que recebeu. "anon" não aparece aqui de
--     propósito; a gravação dele passa pela função da seção 4.
-- ---------------------------------------------------------------------------

alter table briefing_resposta enable row level security;

drop policy if exists briefing_resposta_da_empresa on briefing_resposta;
create policy briefing_resposta_da_empresa on briefing_resposta
    for all
    using (empresa_id = empresa_do_usuario())
    with check (empresa_id = empresa_do_usuario());

grant select, insert, update, delete on briefing_resposta to authenticated;

-- ---------------------------------------------------------------------------
--  3. Sincronismo — mesmo mecanismo genérico de sempre (ver 15 e
--     EsquemaEspelho.cs, que ainda precisa ganhar "briefing_resposta" no
--     array Tabelas para herdar isto no espelho local).
-- ---------------------------------------------------------------------------

alter table briefing_resposta add column if not exists atualizado_em timestamptz
    not null default now();

drop trigger if exists briefing_resposta_marcar on briefing_resposta;
create trigger briefing_resposta_marcar before insert or update on briefing_resposta
    for each row execute function marcar_atualizacao();

drop trigger if exists briefing_resposta_removido on briefing_resposta;
create trigger briefing_resposta_removido after delete on briefing_resposta
    for each row execute function anotar_remocao();

do $$
begin
    if not exists (
        select 1 from pg_publication_tables
         where pubname = 'supabase_realtime'
           and schemaname = 'public'
           and tablename = 'briefing_resposta')
    then
        alter publication supabase_realtime add table briefing_resposta;
    end if;
end $$;

-- ---------------------------------------------------------------------------
--  4. Leitura pública: "qual escritório é dono deste domínio, e o que
--     preciso pra desenhar a página?"
--
--  A configuração do formulário mora em "config" (chave
--  'precificacao.formulario', ver 17_precificacao_publica.sql) como texto —
--  não dá pra indexar por subdomínio direto, então esta função varre as
--  linhas com essa chave e compara em memória. Sem problema de escala aqui:
--  o número de escritórios publicados é pequeno, e é exatamente o tipo de
--  filosofia "pequena o bastante para não precisar de tabela própria" já
--  usada no resto do formulário público.
--
--  Retorna null (não erro) quando o domínio não bate com ninguém, ou bate
--  com um formulário que existe mas está com Publicado = false — a página
--  pública trata os dois casos do mesmo jeito ("formulário não encontrado").
--  Nunca devolve o empresa_id: a página pública não precisa saber esse id,
--  só o que está dentro do jsonb retornado.
-- ---------------------------------------------------------------------------

create or replace function formulario_publico_por_dominio(p_dominio text)
returns jsonb
language plpgsql
stable
security definer
set search_path = public
as $$
declare
    v_dominio   text := lower(trim(p_dominio));
    v_config    jsonb;
    v_empresa   uuid;
    v_tipos     jsonb;
begin
    select c.empresa_id, c.valor::jsonb
      into v_empresa, v_config
      from config c
     where c.chave = 'precificacao.formulario'
       and (c.valor::jsonb #>> '{Publicacao,Publicado}') = 'true'
       and (
              (
                  (c.valor::jsonb #>> '{Publicacao,Modo}') = 'PadraoEstudio'
              and lower(c.valor::jsonb #>> '{Publicacao,Subdominio}') || '.form.studiopluma.org' = v_dominio
              )
           or (
                  (c.valor::jsonb #>> '{Publicacao,Modo}') = 'DominioProprio'
              and lower(c.valor::jsonb #>> '{Publicacao,DominioProprio}') = v_dominio
              )
           )
     limit 1;

    if v_empresa is null then
        return null;
    end if;

    -- Só os campos que a página precisa pra calcular a estimativa — nunca
    -- fator_m2_hora nem fator_sugerido*, que são produtividade interna, não
    -- preço. preco_por_m2 é público de propósito: é o próprio formulário
    -- público que promete "receber uma estimativa de valor".
    select coalesce(jsonb_agg(jsonb_build_object(
               'Id', t.id,
               'Nome', t.nome,
               'EstrategiaPrecificacao', t.estrategia_precificacao,
               'PrecoPorM2', t.preco_por_m2,
               'AreaDireta', t.area_direta,
               'AreaSlider', t.area_slider,
               'MultiplasTipologias', t.multiplas_tipologias,
               'QuantidadeTipologias', t.quantidade_tipologias,
               'AmbientesJson', t.ambientes_json
           )), '[]'::jsonb)
      into v_tipos
      from tipo_projeto t
     where t.empresa_id = v_empresa
       and t.ativo;

    return jsonb_build_object('formulario', v_config, 'tiposDeProjeto', v_tipos);
end;
$$;

revoke all on function formulario_publico_por_dominio(text) from public;
grant execute on function formulario_publico_por_dominio(text) to anon;

-- ---------------------------------------------------------------------------
--  5. Gravação pública: a única forma de "anon" criar uma linha em
--     briefing_resposta. Refaz a mesma checagem de domínio/publicado da
--     função acima — nunca confia em empresa_id vindo do cliente, porque
--     não existe um "cliente" autenticado pra confiar.
-- ---------------------------------------------------------------------------

create or replace function enviar_resposta_briefing(
    p_dominio   text,
    p_nome      text,
    p_email     text,
    p_telefone  text,
    p_endereco  text,
    p_respostas jsonb
)
returns uuid
language plpgsql
security definer
set search_path = public
as $$
declare
    v_dominio  text := lower(trim(p_dominio));
    v_empresa  uuid;
    v_id       uuid;
begin
    select c.empresa_id
      into v_empresa
      from config c
     where c.chave = 'precificacao.formulario'
       and (c.valor::jsonb #>> '{Publicacao,Publicado}') = 'true'
       and (
              (
                  (c.valor::jsonb #>> '{Publicacao,Modo}') = 'PadraoEstudio'
              and lower(c.valor::jsonb #>> '{Publicacao,Subdominio}') || '.form.studiopluma.org' = v_dominio
              )
           or (
                  (c.valor::jsonb #>> '{Publicacao,Modo}') = 'DominioProprio'
              and lower(c.valor::jsonb #>> '{Publicacao,DominioProprio}') = v_dominio
              )
           )
     limit 1;

    if v_empresa is null then
        raise exception 'formulário não encontrado ou não publicado para este domínio';
    end if;

    insert into briefing_resposta (empresa_id, nome, email, telefone, endereco, respostas)
    values (v_empresa, coalesce(p_nome, ''), coalesce(p_email, ''), coalesce(p_telefone, ''),
            coalesce(p_endereco, ''), coalesce(p_respostas, '{}'::jsonb))
    returning id into v_id;

    return v_id;
end;
$$;

revoke all on function enviar_resposta_briefing(text, text, text, text, text, jsonb) from public;
grant execute on function enviar_resposta_briefing(text, text, text, text, text, jsonb) to anon;
