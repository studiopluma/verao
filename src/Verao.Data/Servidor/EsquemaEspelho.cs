using Microsoft.Data.Sqlite;

namespace Verao.Data.Servidor;

/// <summary>
/// Estrutura do banco local que espelha o servidor.
///
/// Duas diferenças em relação ao banco antigo, e as duas importam:
///
/// Os identificadores são texto, no mesmo formato do servidor, e são gerados
/// pelo aplicativo. Assim a mesma linha tem a mesma chave nos dois lados, e
/// enviar uma alteração é só repetir a linha lá — sem tabela de correspondência
/// entre número local e identificador remoto.
///
/// Cada tabela tem gatilhos que anotam toda inserção, alteração e remoção numa
/// fila de pendências. É isso que dispensa lembrar de avisar o servidor em cada
/// um dos métodos de gravação: esquecer deixa de ser possível.
/// </summary>
public static class EsquemaEspelho
{
    /// <summary>Tabelas que existem dos dois lados e são sincronizadas.</summary>
    public static readonly string[] Tabelas =
    [
        "membro", "contato", "projeto", "coluna", "tarefa",
        "checklist_item", "registro_tempo", "dia_sem_trabalho", "config",
        "modelo_grupo", "modelo", "modelo_tarefa", "modelo_item",
        "tipo_projeto", "tipo_projeto_fator_historico",
        "custo_fixo_item", "linha_produtividade", "pedagio_item", "precificacao_config",
        "chave_pix_membro", "pagamento_membro",
        "coluna_crm", "lead_crm",
        "briefing_resposta",
        "categoria_lancamento", "entradas_saidas",
        "documento_modelo", "documento_gerado",
        "sugestao", "sugestao_voto",
        "solicitacao_tempo",
        "reuniao", "acompanhamento_projeto",
        "mensagem", "leitura_conversa",
        "projeto_fase"
    ];

    public static void Criar(SqliteConnection con)
    {
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            create table if not exists membro (
                id text collate nocase primary key, nome text not null default '', cargo text not null default '',
                iniciais text not null default '', email text not null default '',
                telefone text not null default '', documento text not null default '',
                cep text not null default '', logradouro text not null default '',
                numero text not null default '', complemento text not null default '',
                bairro text not null default '', cidade text not null default '',
                uf text not null default '', observacoes text not null default '',
                ativo integer not null default 1, criado_em text not null default '',
                usuario_id text collate nocase, cor integer not null default 0
            );

            create table if not exists contato (
                id text collate nocase primary key, nome text not null default '', tipo integer not null default 0,
                papel integer not null default 0, documento text not null default '',
                email text not null default '', telefone text not null default '',
                cep text not null default '', logradouro text not null default '',
                numero text not null default '', complemento text not null default '',
                bairro text not null default '', cidade text not null default '',
                uf text not null default '', observacoes text not null default '',
                criado_em text not null default ''
            );

            create table if not exists projeto (
                id text collate nocase primary key, nome text not null default '', codigo text not null default '',
                cliente text not null default '', contato_id text collate nocase,
                situacao integer not null default 0, inicio text, entrega text,
                criado_em text not null default '',
                tipo_projeto_id text collate nocase, area_construida real,
                pasta_drive_id text, cor integer not null default 0
            );

            create table if not exists coluna (
                id text collate nocase primary key, nome text not null default '',
                ordem integer not null default 0, conclui integer not null default 0
            );

            create table if not exists tarefa (
                id text collate nocase primary key, titulo text not null default '',
                descricao text not null default '', projeto_id text collate nocase, membro_id text collate nocase,
                coluna_id text collate nocase not null default '', prioridade integer not null default 1,
                etapa text not null default '',
                prazo text, inicio text, duracao_dias integer not null default 1,
                depende_de text, folga_dias integer not null default 0,
                ordem integer not null default 0, criada_em text not null default '',
                concluida_em text, modelo_origem_id text collate nocase,
                cor integer not null default 0
            );

            create table if not exists checklist_item (
                id text collate nocase primary key, tarefa_id text collate nocase not null default '',
                texto text not null default '', feito integer not null default 0,
                ordem integer not null default 0
            );

            -- Horas trabalhadas. "fim" nulo é o cronômetro ainda correndo, e
            -- sobrevive ao fechamento do aplicativo de propósito.
            create table if not exists registro_tempo (
                id text collate nocase primary key,
                tarefa_id text collate nocase not null default '',
                usuario_id text collate nocase not null default '',
                inicio text not null default '', fim text,
                descricao text not null default '', criado_em text not null default '',
                presencial integer not null default 1,
                para_semana integer not null default 0
            );

            create table if not exists dia_sem_trabalho (
                id text collate nocase primary key, data text not null unique,
                motivo text not null default ''
            );

            create table if not exists config (
                id text collate nocase primary key, chave text not null unique, valor text not null default ''
            );

            create table if not exists modelo_grupo (
                id text collate nocase primary key, nome text not null default '',
                ordem integer not null default 0
            );

            create table if not exists modelo (
                id text collate nocase primary key, nome text not null default '',
                descricao text not null default '', criado_em text not null default '',
                grupo_id text collate nocase
            );

            create table if not exists projeto_fase (
                id text collate nocase primary key,
                projeto_id text collate nocase not null default '',
                grupo_id text collate nocase not null default ''
            );

            create unique index if not exists ix_projeto_fase_unica on projeto_fase(projeto_id, grupo_id);

            create table if not exists modelo_tarefa (
                id text collate nocase primary key,
                modelo_id text collate nocase not null default '',
                etapa text not null default '', titulo text not null default '',
                descricao text not null default '', prioridade integer not null default 1,
                duracao_dias integer not null default 1, folga_dias integer not null default 0,
                depende_de text collate nocase, ordem integer not null default 0
            );

            create table if not exists modelo_item (
                id text collate nocase primary key,
                modelo_tarefa_id text collate nocase not null default '',
                texto text not null default '', ordem integer not null default 0
            );

            -- Financeiro: catálogo de tipos de projeto e o fator m²/hora que
            -- converte o Valor da Hora Técnica em valor por metro quadrado.
            -- As colunas de estratégia/preço/ambientes servem o formulário
            -- público de precificação — mesmo catálogo, ver TipoProjeto.cs.
            create table if not exists tipo_projeto (
                id text collate nocase primary key, nome text not null default '',
                fator_m2_hora real not null default 0,
                fator_sugerido real, fator_sugerido_amostra integer not null default 0,
                fator_sugerido_calculado_em text,
                ativo integer not null default 1, criado_em text not null default '',
                estrategia_precificacao text not null default 'area',
                preco_por_m2 real not null default 0,
                area_direta real not null default 0,
                area_slider real not null default 0,
                multiplas_tipologias integer not null default 0,
                quantidade_tipologias integer not null default 1,
                ambientes_json text not null default '[]'
            );

            create table if not exists tipo_projeto_fator_historico (
                id text collate nocase primary key,
                tipo_projeto_id text collate nocase not null default '',
                fator_anterior real, fator_novo real not null default 0,
                aplicado_em text not null default ''
            );

            -- Financeiro: Custo Fixo Inicial. Só chega ao espelho de quem
            -- administra — as políticas do servidor filtram o resto antes de
            -- a linha sair de lá, então aqui não é preciso repetir a regra.
            create table if not exists custo_fixo_item (
                id text collate nocase primary key, descricao text not null default '',
                valor_mensal real not null default 0, ordem integer not null default 0
            );

            create table if not exists linha_produtividade (
                id text collate nocase primary key, membro_id text collate nocase,
                nome text not null default '', jornada_horas_dia real not null default 8,
                dias_semana integer not null default 5, produtividade_pct real not null default 100,
                ordem integer not null default 0,
                remuneracao_por_hora integer not null default 0,
                valor_remuneracao real not null default 0,
                valor_hora_remoto real not null default 0,
                valor_hora_presencial real not null default 0,
                multiplicador_hora_extra real not null default 1
            );

            create table if not exists pedagio_item (
                id text collate nocase primary key, nome text not null default '',
                horas real not null default 0, ordem integer not null default 0
            );

            create table if not exists precificacao_config (
                id text collate nocase primary key, markup real not null default 2.0
            );

            -- Tela de Salário: chave PIX (dono ou administrador grava) e o
            -- último pagamento confirmado (só administrador grava, e só pela
            -- função marcar_pagamento_feito no servidor) — ver
            -- servidor/22_pagamento_pix.sql.
            create table if not exists chave_pix_membro (
                id text collate nocase primary key, membro_id text collate nocase not null,
                chave_pix text not null default '', tipo_chave text not null default 'CPF/CNPJ'
            );

            create table if not exists pagamento_membro (
                id text collate nocase primary key, membro_id text collate nocase not null,
                ultimo_pagamento_em text, parcial_pago real not null default 0
            );

            -- Acompanhamento (CRM): etapas do funil e o lead de cada resposta
            -- do Briefing numa delas — ver servidor/25_acompanhamento_crm.sql.
            create table if not exists coluna_crm (
                id text collate nocase primary key, nome text not null default '',
                ordem integer not null default 0
            );

            create table if not exists lead_crm (
                id text collate nocase primary key,
                briefing_resposta_id text collate nocase not null,
                coluna_id text collate nocase,
                ordem integer not null default 0,
                temperatura_manual integer,
                projeto_id text collate nocase,
                pasta_local text
            );

            -- Leads do formulário público de briefing (site-briefing/). Quem
            -- grava a linha é a função "enviar_resposta_briefing" no
            -- servidor, direto pelo visitante anônimo — este espelho só
            -- baixa, nunca sobe uma linha nova daqui.
            create table if not exists briefing_resposta (
                id text collate nocase primary key,
                nome text not null default '', email text not null default '',
                telefone text not null default '', endereco text not null default '',
                respostas text not null default '{}',
                criado_em text not null default ''
            );

            -- Entradas/Saídas: fluxo de caixa do escritório. A maior parte
            -- chega pelo robô de WhatsApp (origem = 'whatsapp'), já
            -- confirmada pela pessoa antes de gravar; o resto é digitado à
            -- mão na própria tela (origem = 'manual').
            -- Categorias de Entradas/Saídas (servidor/34_categorias_lancamento.sql).
            -- "cor" é a posição na paleta do aplicativo, de 1 a 8.
            create table if not exists categoria_lancamento (
                id text collate nocase primary key,
                nome text not null default '',
                cor integer not null default 1,
                criado_em text not null default ''
            );

            create table if not exists entradas_saidas (
                id text collate nocase primary key,
                tipo text not null default 'entrada',
                valor real not null default 0,
                descricao text not null default '',
                nome_contraparte text not null default '',
                banco_origem text not null default '',
                data_transacao text,
                origem text not null default 'manual',
                texto_ocr text not null default '',
                criado_em text not null default '',
                categoria_id text collate nocase,
                previsto integer not null default 0
            );

            -- Documentos (servidor/43_documentos.sql).
            create table if not exists documento_modelo (
                id text collate nocase primary key,
                nome text not null default '',
                categoria text not null default 'Outro',
                descricao text not null default '',
                nome_arquivo text not null default 'modelo.docx',
                conteudo_base64 text not null default '',
                criado_em text not null default ''
            );

            create table if not exists documento_gerado (
                id text collate nocase primary key,
                modelo_id text collate nocase,
                modelo_nome text not null default '',
                projeto_id text collate nocase,
                contato_id text collate nocase,
                nome_arquivo text not null default '',
                gerado_por text collate nocase,
                gerado_em text not null default ''
            );

            -- Sugestões e votos (servidor/45_sugestoes.sql).
            create table if not exists sugestao (
                id text collate nocase primary key,
                autor_id text collate nocase,
                texto text not null default '',
                apagada integer not null default 0,
                criado_em text not null default ''
            );

            create table if not exists sugestao_voto (
                id text collate nocase primary key,
                sugestao_id text collate nocase not null default '',
                usuario_id text collate nocase not null default '',
                valor integer not null default 1,
                criado_em text not null default ''
            );

            -- Pedidos de correção de horário (servidor/48_solicitacao_correcao_tempo.sql).
            create table if not exists solicitacao_tempo (
                id text collate nocase primary key,
                registro_id text collate nocase not null default '',
                solicitante_id text collate nocase,
                inicio_anterior text not null default '', fim_anterior text,
                novo_inicio text not null default '', novo_fim text,
                motivo text not null default '',
                situacao text not null default 'pendente',
                decidido_por text collate nocase, decidido_em text,
                criado_em text not null default ''
            );

            create index if not exists ix_solicitacao_tempo_registro on solicitacao_tempo(registro_id);

            -- Acompanhamento por projeto (servidor/52_acompanhamento_projeto.sql).
            create table if not exists reuniao (
                id text collate nocase primary key,
                projeto_id text collate nocase not null default '',
                tipo text not null default 'video',
                realizada_em text not null default '',
                resumo text not null default '',
                criado_por text collate nocase,
                criado_em text not null default ''
            );

            create index if not exists ix_reuniao_projeto on reuniao(projeto_id, tipo, realizada_em);

            create table if not exists acompanhamento_projeto (
                id text collate nocase primary key,
                propostas_enviadas integer not null default 0,
                propostas_contratadas integer not null default 0
            );

            -- Conversas (servidor/58_conversas.sql). NUNCA se apaga linha daqui: apagar marca "apagada".
            create table if not exists mensagem (
                id text collate nocase primary key,
                escopo text not null default 'geral',
                projeto_id text collate nocase, tarefa_id text collate nocase,
                autor_id text collate nocase,
                texto text not null default '', mencoes text not null default '',
                apagada integer not null default 0,
                criada_em text not null default '', editada_em text
            );

            create index if not exists ix_mensagem_conversa on mensagem(escopo, projeto_id, tarefa_id);

            create table if not exists leitura_conversa (
                id text collate nocase primary key,
                usuario_id text collate nocase not null default '',
                conversa text not null default '',
                lida_ate text not null default ''
            );

            create unique index if not exists ix_leitura_conversa_unica on leitura_conversa(usuario_id, conversa);

            create unique index if not exists ix_sugestao_voto_unico on sugestao_voto(sugestao_id, usuario_id);
            create index if not exists ix_sugestao_voto_sugestao on sugestao_voto(sugestao_id);

            create index if not exists ix_modelo_tarefa on modelo_tarefa(modelo_id, ordem);
            create index if not exists ix_modelo_item on modelo_item(modelo_tarefa_id, ordem);
            create index if not exists ix_fator_historico_tipo on tipo_projeto_fator_historico(tipo_projeto_id, aplicado_em);
            create index if not exists ix_tarefa_coluna on tarefa(coluna_id, ordem);
            create index if not exists ix_checklist_tarefa on checklist_item(tarefa_id, ordem);
            create index if not exists ix_dia_data on dia_sem_trabalho(data);
            create index if not exists ix_tempo_tarefa on registro_tempo(tarefa_id, inicio);
            create index if not exists ix_tempo_usuario on registro_tempo(usuario_id, inicio);
            create unique index if not exists ix_chave_pix_membro_unico on chave_pix_membro(membro_id);
            create unique index if not exists ix_pagamento_membro_unico on pagamento_membro(membro_id);
            create unique index if not exists ix_lead_crm_unico on lead_crm(briefing_resposta_id);
            create index if not exists ix_lead_crm_coluna on lead_crm(coluna_id, ordem);
            create index if not exists ix_entradas_saidas_data on entradas_saidas(data_transacao);

            -- O servidor tem um índice único de "um cronômetro aberto por
            -- pessoa" e aqui, de propósito, não existe o equivalente. Três
            -- razões, para ninguém acrescentá-lo achando que corrige algo:
            --
            -- Ele não pegaria o caso que preocupa — duas máquinas na mesma
            -- conta —, porque a segunda só erra enquanto ainda não recebeu a
            -- linha da primeira, e o que não chegou não colide com nada.
            --
            -- Ele seria mais rígido que o servidor. Lá, quem perde a conta
            -- fica com "usuario_id" nulo, e nulos não se comparam entre si:
            -- vários abertos convivem. Aqui a coluna é texto e o nulo vira
            -- vazio, que é igual a vazio — linhas legítimas seriam recusadas
            -- na descida e o sincronismo pararia.
            --
            -- E ele roda na abertura, sem proteção: um espelho que já tivesse
            -- duas linhas abertas impediria o aplicativo de abrir.

            -- Fila do que ainda não subiu. "operacao" é 'gravar' ou 'apagar'.
            -- Cópia do que o servidor recusou e o aplicativo desfez (1.0). Fica AQUI, dentro do banco
            -- cifrado, e não num arquivo ao lado, porque guarda linhas inteiras (valores, textos).
            -- Serve para a pessoa não perder o que digitou: o desfazer devolve a tela ao que o
            -- servidor tem, e esta tabela guarda o que estava antes. Só as últimas 200 ficam.
            create table if not exists recusa_copia (
                n          integer primary key autoincrement,
                em         text not null default (datetime('now')),
                tabela     text not null,
                linha_id   text not null,
                operacao   text not null,
                motivo     text not null default '',
                linha_json text
            );

            create table if not exists pendente (
                tabela    text not null,
                linha_id  text not null,
                operacao  text not null,
                marcado_em text not null default (datetime('now')),
                primary key (tabela, linha_id)
            );

            -- Quando o próprio download está escrevendo, os gatilhos ficam
            -- calados: o que veio do servidor não precisa voltar para ele.
            create table if not exists sinalizador (
                chave text primary key,
                valor integer not null
            );

            insert or ignore into sinalizador (chave, valor) values ('baixando', 0);

            -- Até onde este espelho já leu o servidor. Fica fora de "config"
            -- de propósito: config sobe para o servidor, e este marco é de
            -- cada máquina.
            create table if not exists marca (
                chave text primary key,
                valor text not null
            );
            """;
        cmd.ExecuteNonQuery();

        // Quando cada linha mudou, segundo o relógio do servidor. Guardar isto
        // do lado de cá permite saber se a linha que desceu é de fato diferente
        // da que já estava aqui — sem isso, a sobreposição de segurança entre
        // duas leituras faria a tela se refazer a cada ciclo, à toa.
        foreach (var t in Tabelas)
        {
            using var alterar = con.CreateCommand();
            alterar.CommandText =
                $"alter table {t} add column atualizado_em text not null default '';";
            try { alterar.ExecuteNonQuery(); }
            catch (SqliteException) { /* já existe: é o caso comum */ }
        }

        // Espelho criado antes de a etapa existir.
        using (var etapa = con.CreateCommand())
        {
            etapa.CommandText = "alter table tarefa add column etapa text not null default '';";
            try { etapa.ExecuteNonQuery(); }
            catch (SqliteException) { /* já existe */ }
        }

        var colunaNova = false;

        // Espelho criado antes do financeiro existir.
        foreach (var alteracao in new[]
        {
            "alter table projeto add column tipo_projeto_id text collate nocase;",
            "alter table projeto add column area_construida real;",
            "alter table linha_produtividade add column remuneracao_por_hora integer not null default 0;",
            "alter table linha_produtividade add column valor_remuneracao real not null default 0;",
            "alter table tipo_projeto add column estrategia_precificacao text not null default 'area';",
            "alter table tipo_projeto add column preco_por_m2 real not null default 0;",
            "alter table tipo_projeto add column area_direta real not null default 0;",
            "alter table tipo_projeto add column area_slider real not null default 0;",
            "alter table tipo_projeto add column multiplas_tipologias integer not null default 0;",
            "alter table tipo_projeto add column quantidade_tipologias integer not null default 1;",
            "alter table tipo_projeto add column ambientes_json text not null default '[]';",

            // Espelho criado antes de a chave PIX ter tipo (servidor/23_tipo_chave_pix.sql)
            "alter table chave_pix_membro add column tipo_chave text not null default 'CPF/CNPJ';",

            // Espelho criado antes de presencial/remoto e hora extra existirem
            // (servidor/24_hora_extra_local_trabalho.sql).
            "alter table registro_tempo add column presencial integer not null default 1;",
            "alter table linha_produtividade add column valor_hora_remoto real not null default 0;",
            "alter table linha_produtividade add column valor_hora_presencial real not null default 0;",
            "alter table linha_produtividade add column multiplicador_hora_extra real not null default 1;",

            // Espelho criado antes da temperatura manual do lead existir
            // (servidor/26_temperatura_manual_lead.sql).
            "alter table lead_crm add column temperatura_manual integer;",

            // Espelho criado antes de mais de um template poder ser aplicado
            // ao mesmo projeto (servidor/27_modelo_origem_tarefa.sql).
            "alter table tarefa add column modelo_origem_id text collate nocase;",

            // Espelho criado antes das fases (grupos de templates)
            // (servidor/53_fases_grupos_de_templates.sql).
            "alter table modelo add column grupo_id text collate nocase;",

            // Espelho criado antes da pasta do projeto no Drive existir
            // (servidor/28_pasta_drive_projeto.sql).
            "alter table projeto add column pasta_drive_id text;",

            // Espelho criado antes do lead saber a qual projeto ele deu
            // origem (servidor/29_briefing_upload_arquivo.sql).
            "alter table lead_crm add column projeto_id text collate nocase;",

            // Espelho criado antes da pasta automática do lead
            // (servidor/31_lead_pasta_local.sql).
            "alter table lead_crm add column pasta_local text;",

            // Espelho criado antes de os lançamentos terem categoria
            // (servidor/34_categorias_lancamento.sql).
            "alter table entradas_saidas add column categoria_id text collate nocase;",

            // Espelho criado antes de os lançamentos poderem ser previstos
            // (servidor/35_lancamento_previsto.sql).
            "alter table entradas_saidas add column previsto integer not null default 0;",

            // Espelho criado antes de tarefa e projeto terem cor
            // (servidor/41_cor_tarefa_projeto.sql).
            "alter table tarefa add column cor integer not null default 0;",
            "alter table projeto add column cor integer not null default 0;",

            // Espelho criado antes da cor do integrante e do pagamento parcial
            // (servidor/42_cor_membro_pagamento_parcial.sql).
            // Espelho criado antes de a hora poder valer "da semana"
            // (servidor/44_hora_para_semana.sql). Nenhuma linha antiga tem valor
            // diferente de zero, então o marco de leitura não precisa recuar.
            "alter table registro_tempo add column para_semana integer not null default 0;",

            // Espelho que já abriu uma versão de teste da tela de Sugestões, quando a
            // tabela ainda não tinha `apagada` (servidor/45_sugestoes.sql). Sem isto o
            // aplicativo nem abre: "table sugestao has no column named apagada". O
            // `autor_nome` que a versão de teste criou fica sem uso, e tem valor padrão.
            "alter table sugestao add column apagada integer not null default 0;",

            "alter table membro add column cor integer not null default 0;",
            "alter table pagamento_membro add column parcial_pago real not null default 0;"
        })
        {
            using var financeiro = con.CreateCommand();
            financeiro.CommandText = alteracao;
            try
            {
                financeiro.ExecuteNonQuery();
                if (alteracao.Contains("add column cor ") || alteracao.Contains("add column parcial_pago "))
                    colunaNova = true;
            }
            catch (SqliteException) { /* já existe */ }
        }

        // Uma coluna com valor próprio (a cor de tarefa, projeto e integrante;
        // o parcial já pago do salário) acabou de nascer neste espelho. As
        // linhas que já estão aqui ficaram com zero, e o servidor (depois do 41
        // e do 42) tem o valor de verdade delas — mas a sincronização só traz o que mudou DEPOIS
        // do marco, e essas linhas não mudaram. Sem este recuo, a cor ficaria
        // em zero aqui até a tarefa ser editada por alguém; pior, a primeira
        // edição local subiria o zero por cima da cor do servidor. Recuar o
        // marco faz a próxima volta reler tudo, sem apagar nada (o que ainda
        // não subiu continua intocável). Só recua se já existe marco: sem ele,
        // o espelho é novo e vai baixar tudo de qualquer jeito.
        if (colunaNova)
        {
            using var recuar = con.CreateCommand();
            recuar.CommandText =
                "update marca set valor = '2000-01-01T00:00:00.0000000Z' where chave = 'lido_ate';";
            recuar.ExecuteNonQuery();
        }

        CriarGatilhos(con);
    }

    private static void CriarGatilhos(SqliteConnection con)
    {
        foreach (var t in Tabelas)
        {
            using var cmd = con.CreateCommand();
            cmd.CommandText = $"""
                drop trigger if exists {t}_inserido;
                drop trigger if exists {t}_alterado;
                drop trigger if exists {t}_removido;

                create trigger {t}_inserido after insert on {t}
                when (select valor from sinalizador where chave = 'baixando') = 0
                begin
                    insert into pendente (tabela, linha_id, operacao)
                    values ('{t}', new.id, 'gravar')
                    on conflict(tabela, linha_id) do update set operacao = 'gravar';
                end;

                create trigger {t}_alterado after update on {t}
                when (select valor from sinalizador where chave = 'baixando') = 0
                begin
                    insert into pendente (tabela, linha_id, operacao)
                    values ('{t}', new.id, 'gravar')
                    on conflict(tabela, linha_id) do update set operacao = 'gravar';
                end;

                create trigger {t}_removido after delete on {t}
                when (select valor from sinalizador where chave = 'baixando') = 0
                begin
                    insert into pendente (tabela, linha_id, operacao)
                    values ('{t}', old.id, 'apagar')
                    on conflict(tabela, linha_id) do update set operacao = 'apagar';
                end;
                """;
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>Silencia os gatilhos enquanto o download escreve.</summary>
    public static void Baixando(SqliteConnection con, bool ligado)
    {
        using var cmd = con.CreateCommand();
        cmd.CommandText = "update sinalizador set valor = $v where chave = 'baixando';";
        cmd.Parameters.AddWithValue("$v", ligado ? 1 : 0);
        cmd.ExecuteNonQuery();
    }
}
