-- ============================================================================
--  Upload de arquivo de verdade no Briefing público
--
--  Até aqui, a pergunta "Upload de arquivo" só guardava o NOME do arquivo
--  que a pessoa escolhia — o conteúdo nunca saía do navegador dela (ver o
--  comentário em site-briefing/index.html, função desenharUpload, e em
--  FormatadorRespostaBriefing.cs). Este arquivo fecha essa lacuna: cria o
--  bucket que recebe o arquivo de verdade, e ensina o site público a
--  enviá-lo pra lá no mesmo instante em que a pessoa escolhe o arquivo.
--
--  Diferença para "briefing-imagens" (19_briefing_imagens_storage.sql):
--  aquele é público de LEITURA, porque o próprio site público precisa
--  mostrar a imagem pra qualquer visitante. Este aqui guarda documento do
--  cliente (planta, levantamento, contrato) — não tem por que ser lido por
--  ninguém além do escritório dono, então o bucket é privado; só quem
--  autenticar como o escritório certo consegue ler de volta.
--
--  O maior problema de deixar "anon" gravar em Storage é não ter como
--  confiar em quem ele diz que é. A saída aqui é a mesma de
--  enviar_resposta_briefing: o navegador nunca manda o empresa_id por
--  conta própria — ele veio de formulario_publico_por_dominio, que já
--  confirmou que aquele domínio tem um formulário publicado. A política de
--  gravação só confere que a primeira pasta do caminho é uma empresa que
--  existe de verdade; ela não impede alguém mandar lixo pra uma pasta de
--  empresa que não é a dele, mas isso já era verdade para as respostas do
--  formulário em si (enviar_resposta_briefing também é "anon" com dados
--  soltos) — não é um risco novo que este arquivo introduz.
--
--  Rode depois do 18_briefing_publicacao.sql. Pode rodar mais de uma vez.
-- ============================================================================

-- ---------------------------------------------------------------------------
--  1. formulario_publico_por_dominio passa a devolver também o empresa_id.
--
--  18_briefing_publicacao.sql dizia de propósito "nunca devolve o
--  empresa_id: a página pública não precisa saber esse id". Isso mudou: o
--  upload de arquivo agora precisa saber em qual pasta gravar, e essa pasta
--  é o empresa_id — sem ele, não haveria caminho nenhum pra montar. O id
--  não é segredo (é um uuid aleatório, e quem protege o acesso é RLS, não
--  a obscuridade do id) — só não tinha uso até agora.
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

    return jsonb_build_object('formulario', v_config, 'tiposDeProjeto', v_tipos, 'empresaId', v_empresa);
end;
$$;

-- ---------------------------------------------------------------------------
--  2. O bucket e a checagem de "essa pasta é de uma empresa que existe".
-- ---------------------------------------------------------------------------

insert into storage.buckets (id, name, public, file_size_limit, allowed_mime_types)
values (
    'briefing-arquivos', 'briefing-arquivos', false,
    20971520, -- 20 MB — documento de projeto costuma pesar mais que imagem de opção
    -- Sem lista fechada de tipo: um escritório de arquitetura recebe planta,
    -- levantamento topográfico, contrato — PDF, imagem, zip, e às vezes um
    -- CAD que o navegador nem sabe dizer o mimetype certo (chega como
    -- "application/octet-stream"). O tamanho máximo já é a barreira real.
    null
)
on conflict (id) do update
   set public = excluded.public,
       file_size_limit = excluded.file_size_limit,
       allowed_mime_types = excluded.allowed_mime_types;

-- "invalid_text_representation" pega o caso de alguém mandar uma pasta que
-- não é um uuid — sem isto, a política inteira falharia com um erro em vez
-- de simplesmente recusar a gravação.
create or replace function texto_e_empresa_valida(p_texto text)
returns boolean
language plpgsql
stable
security definer
set search_path = public
as $$
begin
    return exists (select 1 from empresa where id = p_texto::uuid);
exception when invalid_text_representation then
    return false;
end;
$$;

drop policy if exists briefing_arquivos_gravar on storage.objects;
create policy briefing_arquivos_gravar on storage.objects
    for insert
    with check (
        bucket_id = 'briefing-arquivos'
        and texto_e_empresa_valida((storage.foldername(name))[1])
    );

-- Leitura, atualização e remoção: só o próprio escritório, autenticado —
-- ao contrário de "briefing-imagens", ninguém de fora precisa ler isto.
drop policy if exists briefing_arquivos_ler on storage.objects;
create policy briefing_arquivos_ler on storage.objects
    for select
    using (
        bucket_id = 'briefing-arquivos'
        and (storage.foldername(name))[1] = empresa_do_usuario()::text
    );

drop policy if exists briefing_arquivos_apagar on storage.objects;
create policy briefing_arquivos_apagar on storage.objects
    for delete
    using (
        bucket_id = 'briefing-arquivos'
        and (storage.foldername(name))[1] = empresa_do_usuario()::text
    );

-- ---------------------------------------------------------------------------
--  3. Onde cada lead cria o projeto dele, para o Verão saber em qual pasta
--     do Drive colocar os arquivos que chegarem depois pelo Briefing.
-- ---------------------------------------------------------------------------

alter table lead_crm add column if not exists projeto_id uuid references projeto(id) on delete set null;
