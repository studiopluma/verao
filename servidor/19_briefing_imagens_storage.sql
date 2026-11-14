-- Verão — Storage: bucket público para as imagens de opção do formulário
-- de Briefing (MultiplaEscolhaComImagem / CaixaSelecaoMultiplaComImagem).
--
-- Precisa ser público de LEITURA porque quem exibe essas imagens é o site
-- público (visitante anônimo, sem login) — o mesmo motivo pelo qual
-- PrecoPorM2 sai em texto claro em formulario_publico_por_dominio
-- (18_briefing_publicacao.sql). O que fica protegido é a ESCRITA: só quem
-- está autenticado e pertence ao escritório dono da pasta pode enviar,
-- trocar ou apagar ali — igual a qualquer outra tabela.
--
-- Limite de 5 MB por arquivo, e só tipos de imagem comuns — os dois
-- aplicados pelo próprio Storage (não só checados no aplicativo, que também
-- confere antes de tentar enviar, pra não fazer a pessoa esperar um envio
-- que ia ser recusado de qualquer forma).
--
-- Caminho de cada arquivo: "<empresa_id>/<opcao_id>.<extensão>" — o primeiro
-- pedaço é sempre o empresa_id, porque é nele que as políticas abaixo se
-- apoiam (storage.foldername(name) devolve os pedaços do caminho separados
-- por "/"). Rode depois do 18_briefing_publicacao.sql. Pode rodar mais de
-- uma vez.

insert into storage.buckets (id, name, public, file_size_limit, allowed_mime_types)
values (
    'briefing-imagens', 'briefing-imagens', true,
    5242880, -- 5 MB, em bytes
    array['image/jpeg', 'image/png', 'image/webp', 'image/gif']
)
on conflict (id) do update
   set public = excluded.public,
       file_size_limit = excluded.file_size_limit,
       allowed_mime_types = excluded.allowed_mime_types;

-- Leitura: qualquer um, inclusive "anon" — é isso que faz a imagem aparecer
-- no site público, sem login nenhum.
drop policy if exists briefing_imagens_ler on storage.objects;
create policy briefing_imagens_ler on storage.objects
    for select
    using (bucket_id = 'briefing-imagens');

-- Escrita: só autenticado, e só dentro da própria pasta.
drop policy if exists briefing_imagens_gravar on storage.objects;
create policy briefing_imagens_gravar on storage.objects
    for insert
    with check (
        bucket_id = 'briefing-imagens'
        and (storage.foldername(name))[1] = empresa_do_usuario()::text
    );

drop policy if exists briefing_imagens_atualizar on storage.objects;
create policy briefing_imagens_atualizar on storage.objects
    for update
    using (
        bucket_id = 'briefing-imagens'
        and (storage.foldername(name))[1] = empresa_do_usuario()::text
    );

drop policy if exists briefing_imagens_apagar on storage.objects;
create policy briefing_imagens_apagar on storage.objects
    for delete
    using (
        bucket_id = 'briefing-imagens'
        and (storage.foldername(name))[1] = empresa_do_usuario()::text
    );
