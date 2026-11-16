using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Verao.Core.Modelos;

namespace Verao.Data.Servidor;

/// <summary>
/// Mantém o banco local igual ao do servidor.
///
/// O aplicativo lê sempre do local, que é instantâneo, e escreve sempre no
/// local. Os gatilhos anotam o que mudou numa fila, e esta classe leva a fila
/// para o servidor. Na entrada, faz o caminho inverso: apaga o local e baixa
/// tudo de novo.
///
/// O que isto NÃO é: sincronização offline. Sem internet o aplicativo não
/// entra, e alteração feita por um colega só aparece quando você atualiza.
/// </summary>
public sealed class Espelho(Banco banco, Sessao sessao)
{
    /// <summary>Como cada coluna deve ser convertida ao subir para o servidor.</summary>
    private enum Tipo { Texto, Numero, Booleano, Identificador, Decimal, Json }

    private sealed record Coluna(string Nome, Tipo Tipo);

    private static readonly Dictionary<string, Coluna[]> Mapa = new()
    {
        ["membro"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto), new("cargo", Tipo.Texto),
            new("iniciais", Tipo.Texto), new("email", Tipo.Texto), new("telefone", Tipo.Texto),
            new("documento", Tipo.Texto), new("cep", Tipo.Texto), new("logradouro", Tipo.Texto),
            new("numero", Tipo.Texto), new("complemento", Tipo.Texto), new("bairro", Tipo.Texto),
            new("cidade", Tipo.Texto), new("uf", Tipo.Texto), new("observacoes", Tipo.Texto),
            new("ativo", Tipo.Booleano), new("usuario_id", Tipo.Identificador),

            // A cor da pessoa (servidor/42_cor_membro_pagamento_parcial.sql).
            new("cor", Tipo.Numero),
            new("criado_em", Tipo.Texto), new("atualizado_em", Tipo.Texto)
        ],
        ["contato"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto), new("tipo", Tipo.Numero),
            new("papel", Tipo.Numero), new("documento", Tipo.Texto), new("email", Tipo.Texto),
            new("telefone", Tipo.Texto), new("cep", Tipo.Texto), new("logradouro", Tipo.Texto),
            new("numero", Tipo.Texto), new("complemento", Tipo.Texto), new("bairro", Tipo.Texto),
            new("cidade", Tipo.Texto), new("uf", Tipo.Texto), new("observacoes", Tipo.Texto),
            new("criado_em", Tipo.Texto), new("atualizado_em", Tipo.Texto)
        ],
        ["projeto"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto), new("codigo", Tipo.Texto),
            new("cliente", Tipo.Texto), new("contato_id", Tipo.Identificador),
            new("situacao", Tipo.Numero), new("inicio", Tipo.Texto), new("entrega", Tipo.Texto),
            new("tipo_projeto_id", Tipo.Identificador), new("area_construida", Tipo.Decimal),

            // Texto, não Identificador: o id de uma pasta do Google Drive é
            // uma string qualquer, sensível a maiúscula/minúscula — o
            // caminho de Identificador coloca tudo em maiúsculas (certo para
            // um Guid, errado aqui, e apagaria a pasta de vista sem erro).
            new("pasta_drive_id", Tipo.Texto),

            // A cor da etiqueta do projeto (servidor/41_cor_tarefa_projeto.sql).
            new("cor", Tipo.Numero),

            new("criado_em", Tipo.Texto), new("atualizado_em", Tipo.Texto)
        ],
        ["coluna"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto),
            new("ordem", Tipo.Numero), new("conclui", Tipo.Booleano),
            new("atualizado_em", Tipo.Texto)
        ],
        ["tarefa"] =
        [
            new("id", Tipo.Identificador), new("titulo", Tipo.Texto), new("descricao", Tipo.Texto),
            new("projeto_id", Tipo.Identificador), new("membro_id", Tipo.Identificador),
            new("coluna_id", Tipo.Identificador), new("prioridade", Tipo.Numero),
            new("etapa", Tipo.Texto),
            new("prazo", Tipo.Texto), new("inicio", Tipo.Texto), new("duracao_dias", Tipo.Numero),
            new("depende_de", Tipo.Identificador), new("folga_dias", Tipo.Numero),
            new("ordem", Tipo.Numero), new("concluida_em", Tipo.Texto),
            new("criada_em", Tipo.Texto), new("modelo_origem_id", Tipo.Identificador),

            // A cor da etiqueta da tarefa (servidor/41_cor_tarefa_projeto.sql).
            new("cor", Tipo.Numero),
            new("atualizado_em", Tipo.Texto)
        ],
        ["checklist_item"] =
        [
            new("id", Tipo.Identificador), new("tarefa_id", Tipo.Identificador),
            new("texto", Tipo.Texto), new("feito", Tipo.Booleano), new("ordem", Tipo.Numero),
            new("atualizado_em", Tipo.Texto)
        ],
        ["registro_tempo"] =
        [
            new("id", Tipo.Identificador), new("tarefa_id", Tipo.Identificador),
            new("usuario_id", Tipo.Identificador),
            new("inicio", Tipo.Texto), new("fim", Tipo.Texto),
            new("descricao", Tipo.Texto), new("criado_em", Tipo.Texto),
            new("presencial", Tipo.Booleano),
            new("para_semana", Tipo.Booleano),
            new("atualizado_em", Tipo.Texto)
        ],
        ["dia_sem_trabalho"] =
        [
            new("id", Tipo.Identificador), new("data", Tipo.Texto), new("motivo", Tipo.Texto),
            new("atualizado_em", Tipo.Texto)
        ],
        ["config"] =
        [
            new("id", Tipo.Identificador), new("chave", Tipo.Texto), new("valor", Tipo.Texto),
            new("atualizado_em", Tipo.Texto)
        ],
        ["modelo"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto),
            new("descricao", Tipo.Texto), new("criado_em", Tipo.Texto),
            new("grupo_id", Tipo.Identificador),
            new("atualizado_em", Tipo.Texto)
        ],

        // Fases: grupos de templates, e as fases que cada projeto contratou
        // (servidor/53_fases_grupos_de_templates.sql).
        ["modelo_grupo"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto), new("ordem", Tipo.Numero),
            new("atualizado_em", Tipo.Texto)
        ],
        ["projeto_fase"] =
        [
            new("id", Tipo.Identificador), new("projeto_id", Tipo.Identificador),
            new("grupo_id", Tipo.Identificador), new("atualizado_em", Tipo.Texto)
        ],
        ["modelo_tarefa"] =
        [
            new("id", Tipo.Identificador), new("modelo_id", Tipo.Identificador),
            new("etapa", Tipo.Texto), new("titulo", Tipo.Texto),
            new("descricao", Tipo.Texto), new("prioridade", Tipo.Numero),
            new("duracao_dias", Tipo.Numero), new("folga_dias", Tipo.Numero),
            new("depende_de", Tipo.Identificador), new("ordem", Tipo.Numero),
            new("atualizado_em", Tipo.Texto)
        ],
        ["modelo_item"] =
        [
            new("id", Tipo.Identificador), new("modelo_tarefa_id", Tipo.Identificador),
            new("texto", Tipo.Texto), new("ordem", Tipo.Numero),
            new("atualizado_em", Tipo.Texto)
        ],

        // Financeiro: catálogo de tipos de projeto e a base de cálculo da
        // precificação (ver claude/verao-financeiro-precificacao-base.md).
        ["tipo_projeto"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto),
            new("fator_m2_hora", Tipo.Decimal), new("fator_sugerido", Tipo.Decimal),
            new("fator_sugerido_amostra", Tipo.Numero), new("fator_sugerido_calculado_em", Tipo.Texto),
            new("ativo", Tipo.Booleano), new("criado_em", Tipo.Texto),
            new("estrategia_precificacao", Tipo.Texto), new("preco_por_m2", Tipo.Decimal),
            new("area_direta", Tipo.Decimal), new("area_slider", Tipo.Decimal),
            new("multiplas_tipologias", Tipo.Booleano), new("quantidade_tipologias", Tipo.Numero),
            new("ambientes_json", Tipo.Texto), new("atualizado_em", Tipo.Texto)
        ],
        ["tipo_projeto_fator_historico"] =
        [
            new("id", Tipo.Identificador), new("tipo_projeto_id", Tipo.Identificador),
            new("fator_anterior", Tipo.Decimal), new("fator_novo", Tipo.Decimal),
            new("aplicado_em", Tipo.Texto), new("atualizado_em", Tipo.Texto)
        ],
        ["custo_fixo_item"] =
        [
            new("id", Tipo.Identificador), new("descricao", Tipo.Texto),
            new("valor_mensal", Tipo.Decimal), new("ordem", Tipo.Numero),
            new("atualizado_em", Tipo.Texto)
        ],
        ["linha_produtividade"] =
        [
            new("id", Tipo.Identificador), new("membro_id", Tipo.Identificador),
            new("nome", Tipo.Texto), new("jornada_horas_dia", Tipo.Decimal),
            new("dias_semana", Tipo.Numero), new("produtividade_pct", Tipo.Decimal),
            new("ordem", Tipo.Numero), new("remuneracao_por_hora", Tipo.Booleano),
            new("valor_remuneracao", Tipo.Decimal),
            new("valor_hora_remoto", Tipo.Decimal), new("valor_hora_presencial", Tipo.Decimal),
            new("multiplicador_hora_extra", Tipo.Decimal),
            new("atualizado_em", Tipo.Texto)
        ],
        ["pedagio_item"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto),
            new("horas", Tipo.Decimal), new("ordem", Tipo.Numero),
            new("atualizado_em", Tipo.Texto)
        ],
        ["precificacao_config"] =
        [
            new("id", Tipo.Identificador), new("markup", Tipo.Decimal),
            new("atualizado_em", Tipo.Texto)
        ],
        ["chave_pix_membro"] =
        [
            new("id", Tipo.Identificador), new("membro_id", Tipo.Identificador),
            new("chave_pix", Tipo.Texto), new("tipo_chave", Tipo.Texto),
            new("atualizado_em", Tipo.Texto)
        ],

        // Só desce: quem grava "ultimo_pagamento_em" é a função
        // "marcar_pagamento_feito" no servidor, nunca este aplicativo direto
        // — ver servidor/22_pagamento_pix.sql. Fica na lista mesmo assim
        // porque o download genérico precisa saber que a tabela existe.
        ["pagamento_membro"] =
        [
            new("id", Tipo.Identificador), new("membro_id", Tipo.Identificador),
            new("ultimo_pagamento_em", Tipo.Texto),

            // Quanto já foi pago em partes desde o último pagamento completo
            // (servidor/42_cor_membro_pagamento_parcial.sql).
            new("parcial_pago", Tipo.Decimal),
            new("atualizado_em", Tipo.Texto)
        ],

        // Acompanhamento (CRM) — servidor/25_acompanhamento_crm.sql.
        ["coluna_crm"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto), new("ordem", Tipo.Numero),
            new("atualizado_em", Tipo.Texto)
        ],
        ["lead_crm"] =
        [
            new("id", Tipo.Identificador), new("briefing_resposta_id", Tipo.Identificador),
            new("coluna_id", Tipo.Identificador), new("ordem", Tipo.Numero),
            new("temperatura_manual", Tipo.Numero), new("projeto_id", Tipo.Identificador),
            new("pasta_local", Tipo.Texto),
            new("atualizado_em", Tipo.Texto)
        ],

        // Leads do formulário público (servidor/18_briefing_publicacao.sql).
        // Só desce: quem grava é a função "enviar_resposta_briefing", chamada
        // pelo visitante anônimo no site público, nunca este aplicativo.
        // "respostas" é jsonb lá — desce como objeto, não como texto pronto —
        // por isso é Tipo.Json, e não Tipo.Texto como "ambientes_json" (esse
        // já é text dos dois lados).
        ["briefing_resposta"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto), new("email", Tipo.Texto),
            new("telefone", Tipo.Texto), new("endereco", Tipo.Texto),
            new("respostas", Tipo.Json), new("criado_em", Tipo.Texto),
            new("atualizado_em", Tipo.Texto)
        ],

        // Entradas/Saídas: fluxo de caixa do escritório. Sobe o que é
        // digitado à mão na tela (origem "manual") e desce também o que o
        // robô de WhatsApp grava direto no servidor (origem "whatsapp") —
        // essa segunda parte nunca é criada por este aplicativo, só lida.
        ["entradas_saidas"] =
        [
            new("id", Tipo.Identificador), new("tipo", Tipo.Texto), new("valor", Tipo.Decimal),
            new("descricao", Tipo.Texto), new("nome_contraparte", Tipo.Texto),
            new("banco_origem", Tipo.Texto), new("data_transacao", Tipo.Texto),
            new("origem", Tipo.Texto), new("texto_ocr", Tipo.Texto),
            new("criado_em", Tipo.Texto), new("categoria_id", Tipo.Identificador),
            new("previsto", Tipo.Booleano),
            new("atualizado_em", Tipo.Texto)
        ],

        // Documentos (servidor/43_documentos.sql): os modelos .docx do escritório
        // (o arquivo viaja em base64, como texto) e o que já foi gerado.
        ["documento_modelo"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto), new("categoria", Tipo.Texto),
            new("descricao", Tipo.Texto), new("nome_arquivo", Tipo.Texto),
            new("conteudo_base64", Tipo.Texto), new("criado_em", Tipo.Texto),
            new("atualizado_em", Tipo.Texto)
        ],
        ["documento_gerado"] =
        [
            new("id", Tipo.Identificador), new("modelo_id", Tipo.Identificador),
            new("modelo_nome", Tipo.Texto), new("projeto_id", Tipo.Identificador),
            new("contato_id", Tipo.Identificador), new("nome_arquivo", Tipo.Texto),
            new("gerado_por", Tipo.Identificador), new("gerado_em", Tipo.Texto),
            new("atualizado_em", Tipo.Texto)
        ],

        // Sugestões para o aplicativo e os votos delas (servidor/45_sugestoes.sql).
        // São lidas por TODOS os escritórios, e nada é apagado de verdade: apagar
        // marca `apagada` e tirar o voto grava 0 (o aviso de remoção do sincronismo é
        // por escritório, e uma linha removida ficaria para sempre nos outros).
        ["sugestao"] =
        [
            new("id", Tipo.Identificador), new("autor_id", Tipo.Identificador),
            new("texto", Tipo.Texto), new("apagada", Tipo.Booleano), new("criado_em", Tipo.Texto),
            new("atualizado_em", Tipo.Texto)
        ],
        ["sugestao_voto"] =
        [
            new("id", Tipo.Identificador), new("sugestao_id", Tipo.Identificador),
            new("usuario_id", Tipo.Identificador), new("valor", Tipo.Numero),
            new("criado_em", Tipo.Texto), new("atualizado_em", Tipo.Texto)
        ],

        // Pedidos de correção de horário de quem não é administrador, e a decisão
        // do administrador (servidor/48_solicitacao_correcao_tempo.sql).
        ["solicitacao_tempo"] =
        [
            new("id", Tipo.Identificador), new("registro_id", Tipo.Identificador),
            new("solicitante_id", Tipo.Identificador),
            new("inicio_anterior", Tipo.Texto), new("fim_anterior", Tipo.Texto),
            new("novo_inicio", Tipo.Texto), new("novo_fim", Tipo.Texto),
            new("motivo", Tipo.Texto), new("situacao", Tipo.Texto),
            new("decidido_por", Tipo.Identificador), new("decidido_em", Tipo.Texto),
            new("criado_em", Tipo.Texto), new("atualizado_em", Tipo.Texto)
        ],

        // Acompanhamento por projeto (servidor/52_acompanhamento_projeto.sql). A linha de
        // "acompanhamento_projeto" tem como id o próprio id do projeto.
        ["reuniao"] =
        [
            new("id", Tipo.Identificador), new("projeto_id", Tipo.Identificador),
            new("tipo", Tipo.Texto), new("realizada_em", Tipo.Texto), new("resumo", Tipo.Texto),
            new("criado_por", Tipo.Identificador),
            new("criado_em", Tipo.Texto), new("atualizado_em", Tipo.Texto)
        ],
        ["acompanhamento_projeto"] =
        [
            new("id", Tipo.Identificador),
            new("propostas_enviadas", Tipo.Numero), new("propostas_contratadas", Tipo.Numero),
            new("atualizado_em", Tipo.Texto)
        ],

        // Conversas (servidor/58_conversas.sql): chat geral, comentários de projeto e de tarefa; e até onde
        // CADA pessoa leu cada conversa (o marcador de leitura é só dela).
        ["mensagem"] =
        [
            new("id", Tipo.Identificador), new("escopo", Tipo.Texto),
            new("projeto_id", Tipo.Identificador), new("tarefa_id", Tipo.Identificador),
            new("autor_id", Tipo.Identificador), new("texto", Tipo.Texto), new("mencoes", Tipo.Texto),
            new("apagada", Tipo.Booleano), new("criada_em", Tipo.Texto), new("editada_em", Tipo.Texto),
            new("atualizado_em", Tipo.Texto)
        ],
        ["leitura_conversa"] =
        [
            new("id", Tipo.Identificador), new("usuario_id", Tipo.Identificador),
            new("conversa", Tipo.Texto), new("lida_ate", Tipo.Texto), new("atualizado_em", Tipo.Texto)
        ],

        // Categorias dos lançamentos: o gráfico de pizza da tela separa as
        // saídas por elas.
        ["categoria_lancamento"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto), new("cor", Tipo.Numero),
            new("criado_em", Tipo.Texto), new("atualizado_em", Tipo.Texto)
        ]
    };

    /// <summary>
    /// Ordem de gravação no servidor. Tarefa depende de projeto e coluna;
    /// item de checklist depende de tarefa. Subir fora de ordem quebra as
    /// chaves estrangeiras.
    /// </summary>
    private static readonly string[] Ordem =
    [
        // Tipo de Projeto antes de projeto: projeto.tipo_projeto_id aponta
        // para lá.
        "coluna", "membro", "tipo_projeto", "contato", "projeto", "tarefa", "checklist_item",

        // Registro de tempo aponta para tarefa, então vem depois dela.
        "registro_tempo",

        "dia_sem_trabalho", "config",

        // Modelo antes das tarefas dele, que vêm antes dos itens: a mesma
        // regra de dependência que vale para projeto e tarefa.
        // A fase (grupo) antes do modelo que aponta para ela.
        "modelo_grupo", "modelo", "modelo_tarefa", "modelo_item",

        // Financeiro: histórico depende de tipo_projeto (já veio antes);
        // os quatro passos da calculadora e o lead do formulário público não
        // dependem de nada nesta lista.
        "tipo_projeto_fator_historico", "custo_fixo_item", "linha_produtividade",
        "pedagio_item", "precificacao_config",

        // Apontam para membro, então vêm depois dele na lista acima.
        "chave_pix_membro", "pagamento_membro",

        "briefing_resposta",

        // Acompanhamento (CRM): coluna_crm não depende de nada; lead_crm
        // aponta para ela e para briefing_resposta, que já vieram antes.
        "coluna_crm", "lead_crm",

        // A categoria antes do lançamento que aponta para ela: subir fora de
        // ordem quebra a chave estrangeira.
        "categoria_lancamento", "entradas_saidas",

        // O modelo antes do que foi gerado a partir dele (e depois de projeto e
        // contato, a que o documento gerado também aponta).
        "documento_modelo", "documento_gerado",

        // A sugestão antes dos votos, que apontam para ela.
        "sugestao", "sugestao_voto",

        // O pedido depois da hora que ele quer corrigir (e do perfil de quem pediu).
        "solicitacao_tempo",

        // Reuniões e propostas depois do projeto a que pertencem.
        "reuniao", "acompanhamento_projeto",

        // As conversas depois do projeto e da tarefa a que podem estar presas.
        "mensagem", "leitura_conversa",

        // A fase contratada depois do projeto e da fase.
        "projeto_fase"
    ];

    /// <summary>
    /// Confere, na primeira vez que esta classe é tocada — ou seja, na
    /// abertura do aplicativo — que <see cref="Mapa"/>, <see cref="Ordem"/> e
    /// <see cref="EsquemaEspelho.Tabelas"/> falam da mesma lista de tabelas.
    ///
    /// Existe por causa de um jeito específico de perder dado: uma tabela
    /// nasce em <c>EsquemaEspelho.cs</c> (schema local, fila de pendências) e
    /// alguém esquece de repeti-la aqui. O gatilho local segue anotando
    /// "isto precisa subir" numa fila que ninguém nunca esvazia — sem erro
    /// nenhum, porque o item simplesmente nunca é tentado. Foi exatamente
    /// isso que aconteceu com o Financeiro inteiro (tipo_projeto e as tabelas
    /// da calculadora): meses sem sincronizar, descoberto só quando um site
    /// público tentou ler um dado que nunca tinha saído da máquina de quem
    /// cadastrou. Esta conferência transforma o mesmo erro, da próxima vez
    /// que acontecer, num aplicativo que recusa abrir — não num dado que
    /// some em silêncio.
    /// </summary>
    static Espelho()
    {
        var doMapa = Mapa.Keys.ToHashSet();
        var doOrdem = Ordem.ToHashSet();
        var doEspelho = EsquemaEspelho.Tabelas.ToHashSet();

        if (doOrdem.Count != Ordem.Length)
            throw new InvalidOperationException(
                "Espelho.Ordem tem alguma tabela repetida.");

        if (!doMapa.SetEquals(doOrdem))
            throw new InvalidOperationException(
                "Espelho: Mapa e Ordem precisam ter exatamente as mesmas tabelas. "
                + $"Só em Mapa: [{string.Join(", ", doMapa.Except(doOrdem))}]. "
                + $"Só em Ordem: [{string.Join(", ", doOrdem.Except(doMapa))}].");

        if (!doMapa.SetEquals(doEspelho))
            throw new InvalidOperationException(
                "Espelho: a lista de tabelas sincronizadas aqui (Mapa/Ordem) "
                + "não bate com EsquemaEspelho.Tabelas (o schema do espelho local). "
                + $"Só no espelho local: [{string.Join(", ", doEspelho.Except(doMapa))}]. "
                + $"Só aqui: [{string.Join(", ", doMapa.Except(doEspelho))}]. "
                + "Uma tabela nova precisa entrar nos três lugares — schema local, "
                + "Mapa e Ordem — ou fica presa na fila de pendências para sempre, "
                + "sem aviso nenhum.");
    }

    /// <summary>
    /// O que o servidor recusou na última tentativa. A tela precisa disto:
    /// alteração que não sobe e não avisa é alteração perdida em silêncio.
    /// </summary>
    public IReadOnlyList<string> Falhas => _falhas;
    private readonly List<string> _falhas = [];

    /// <summary>
    /// Uma alteração que o servidor recusou DE VEZ (sem permissão, regra do
    /// banco violada) e que foi desfeita aqui: a linha voltou ao que o servidor
    /// tem. Existe para a tela dizer à pessoa, na hora, que aquilo não foi salvo
    /// — sem isto o app desfaria o que ela fez sem explicar.
    /// </summary>
    public sealed record Recusa(string Tabela, string Operacao, string Motivo);

    /// <summary>Disparado, a cada recusa definitiva, depois de ela ser desfeita.</summary>
    public event Action<Recusa>? Recusou;

    /// <summary>As recusas definitivas da última tentativa de envio.</summary>
    public IReadOnlyList<Recusa> Recusadas => _recusadas;
    private readonly List<Recusa> _recusadas = [];

    // ------------------------------------------------------ sobras de antes

    /// <summary>
    /// O que já estava na fila quando o aplicativo abriu. Fica retido, sem
    /// subir, até a pessoa decidir: uma alteração feita há dias, numa máquina
    /// que ficou sem internet, subiria por cima do que os colegas fizeram desde
    /// então, e quem perde é quem trabalhou depois. A decisão é dela, não nossa.
    /// </summary>
    private HashSet<(string Tabela, string LinhaId, string Operacao)>? _sobras;

    private bool Retida(ItemFila i) =>
        _sobras is not null && _sobras.Contains((i.Tabela, i.LinhaId, i.Operacao));

    /// <summary>Quantas alterações de antes esperam a decisão da pessoa.</summary>
    public int SobrasParaDecidir => _sobras?.Count ?? 0;

    /// <summary>
    /// Retém o que está na fila agora. Chamada uma vez, na abertura, ANTES de
    /// qualquer envio. O que a pessoa fizer depois disso sobe normalmente.
    /// </summary>
    public int SegurarSobras()
    {
        var itens = LerFila().Select(i => (i.Tabela, i.LinhaId, i.Operacao)).ToHashSet();
        _sobras = itens.Count == 0 ? null : itens;
        return itens.Count;
    }

    /// <summary>"Enviar": as alterações de antes passam a subir como qualquer outra.</summary>
    public void LiberarSobras() => _sobras = null;

    /// <summary>
    /// "Descartar": cada linha volta ao que o servidor tem e sai da fila. Linha
    /// que o servidor não conhece (foi criada só aqui) deixa de existir aqui.
    /// </summary>
    public async Task DescartarSobrasAsync(CancellationToken ct = default)
    {
        foreach (var item in LerFila().Where(Retida).ToList())
        {
            await ReverterAsync(item.Tabela, item.LinhaId, ct);
            TirarDaFila(item);
        }
        _sobras = null;
    }

    /// <summary>Já existe um marco de leitura: este espelho não é novo.</summary>
    public bool TemMarco => LerMarco() is not null;

    public int Pendentes()
    {
        // Retido não conta: o vigia pediria uma subida a cada instante por algo
        // que, de propósito, não sobe.
        if (_sobras is { Count: > 0 })
            return LerFila().Count(i => !Retida(i));

        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "select count(*) from pendente;";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    // ------------------------------------------------------------- descida

    /// <summary>
    /// Apaga o local e traz tudo do servidor. É a primeira carga do escritório,
    /// e o socorro quando a máquina ficou tempo demais sem abrir.
    /// Pendências ainda não enviadas sobem antes, para não serem perdidas.
    /// </summary>
    public async Task BaixarTudoAsync(CancellationToken ct = default)
    {
        // Apagar o local com sobras esperando decisão apagaria o que a pessoa
        // ainda nem escolheu enviar ou descartar. Quem chama decide antes.
        if (SobrasParaDecidir > 0)
            throw new InvalidOperationException(
                "Há alterações de antes à espera de uma decisão (enviar ou descartar); "
                + "recarregar tudo agora as apagaria.");

        if (Pendentes() > 0)
            await EnviarPendentesAsync(ct);

        // Isto é o que falhou em silêncio da primeira vez: apagar o espelho
        // local e recarregar do servidor só é seguro quando o servidor já
        // tem tudo que a máquina tinha. Se alguma gravação ainda está presa
        // na fila depois de tentar mandar — servidor recusou, política de
        // acesso bloqueou, coluna não bate — o servidor NÃO tem essa
        // alteração. Apagar aqui mesmo assim seria apagar o único lugar onde
        // ela ainda existe. Melhor parar e avisar do que "recarregar tudo"
        // por cima de um dado que nunca chegou lá.
        if (Pendentes() > 0)
            throw new InvalidOperationException(
                "Não é seguro recarregar tudo do servidor agora: há "
                + $"{Pendentes()} alteração(ões) local(is) que não conseguiram "
                + "subir, então o servidor ainda não tem esse dado. Recarregar "
                + "apagaria a única cópia que resta. Motivo(s) da recusa: "
                + (_falhas.Count > 0 ? string.Join("; ", _falhas) : "sem detalhe registrado.")
                + " Resolva o motivo (permissão, conexão, dado inválido) e tente de novo.");

        // O relógio é lido antes da consulta, não depois: assim o intervalo se
        // sobrepõe em vez de deixar buraco. Baixar duas vezes a mesma linha não
        // custa nada; deixar uma para trás custa o dado.
        var inicio = sessao.HoraDoServidor;

        var baixado = new Dictionary<string, JsonArray>();

        foreach (var tabela in Ordem)
        {
            // Conversa é o dado que mais cresce: só os últimos 90 dias descem. O resto fica no servidor e vem sob
            // demanda (BaixarMensagensAntigasAsync). O marcador de leitura (leitura_conversa) é pequeno e desce inteiro.
            var caminho = tabela == "mensagem"
                ? $"/{tabela}?select=*&criada_em=gte.{Momento(CorteDasMensagens())}"
                : $"/{tabela}?select=*";
            var linhas = await sessao.ObterAsync<JsonArray>(caminho, ct);
            baixado[tabela] = linhas ?? [];
        }

        // Seguro de vida barato antes da parte destrutiva: uma cópia crua do
        // arquivo, do lado dele mesmo. Isto não substitui a conferência
        // acima — é para qualquer outro motivo de perda que ainda não
        // imaginamos. Falhar aqui não pode impedir a sincronização normal.
        try
        {
            var backup = $"{banco.Caminho}.antes-de-baixar-tudo-{DateTime.Now:yyyyMMdd-HHmmss}.bak";
            if (File.Exists(banco.Caminho))
                File.Copy(banco.Caminho, backup, overwrite: false);
        }
        catch { /* melhor seguir a sincronizar do que travar por causa do backup */ }

        lock (_gravacaoLocal)
        {
            using var con = banco.Abrir();
            EsquemaEspelho.Baixando(con, true);

            try
            {
                using var tx = con.BeginTransaction();

                foreach (var tabela in Ordem.Reverse())
                    Executar(con, tx, $"delete from {tabela};");

                foreach (var tabela in Ordem)
                    foreach (var linha in baixado[tabela].OfType<JsonObject>())
                        Inserir(con, tx, tabela, linha);

                Executar(con, tx, "delete from pendente;");
                GravarMarco(con, tx, inicio ?? sessao.HoraDoServidor);
                tx.Commit();
            }
            finally
            {
                EsquemaEspelho.Baixando(con, false);
            }
        }

        // Acabou de baixar só a janela: não há o que podar nesta execução.
        _podouMensagens = true;
    }

    // ------------------------------------------------- a janela das mensagens (90 dias)

    /// <summary>
    /// Quanto tempo de conversa cada computador guarda. Todo computador tem uma cópia local de tudo, e mensagem é o dado
    /// que mais cresce; o que é mais velho fica só no servidor e vem quando a pessoa pede ("Ver mensagens mais antigas").
    /// </summary>
    public static readonly TimeSpan JanelaDasMensagens = TimeSpan.FromDays(90);

    /// <summary>O relógio que conta a janela. Só as provas o trocam.</summary>
    public Func<DateTimeOffset> Relogio { get; set; } = () => DateTimeOffset.UtcNow;

    /// <summary>
    /// Grava no banco local com os gatilhos desligados (<see cref="EsquemaEspelho.Baixando"/>). O sinalizador é UM só
    /// no banco: dois blocos que o ligam ao mesmo tempo deixariam o primeiro a terminar desligar o segundo no meio, e o
    /// que ele gravasse entraria na fila de envio como se fosse alteração da pessoa. Esta trava os põe em fila.
    /// </summary>
    private readonly object _gravacaoLocal = new();

    private bool _podouMensagens;

    private DateTimeOffset CorteDasMensagens() => Relogio() - JanelaDasMensagens;

    /// <summary>
    /// Tira daqui as mensagens de antes da janela (o que a pessoa foi buscar sob demanda numa execução anterior, ou o
    /// que já tinha antes desta regra existir). Nunca tira o que ainda está na fila de envio. A conta é por DIA, com um
    /// dia de folga: o mesmo instante aparece escrito com o fuso daqui ou em UTC, e errar por algumas horas para mais
    /// aqui não custa nada, enquanto apagar uma mensagem a menos seria só deixá-la para a próxima.
    /// </summary>
    private void PodarMensagens(SqliteConnection con, SqliteTransaction tx, HashSet<(string, string)> naFila)
    {
        var dia = CorteDasMensagens().UtcDateTime.AddDays(-1).ToString("yyyy-MM-dd");

        var velhas = new List<string>();
        using (var cmd = con.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "select id from mensagem where substr(criada_em, 1, 10) < $d;";
            cmd.Parameters.AddWithValue("$d", dia);
            using var r = cmd.ExecuteReader();
            while (r.Read()) velhas.Add(r.GetString(0));
        }

        foreach (var id in velhas)
            if (!naFila.Contains(("mensagem", id.ToUpperInvariant())))
                Apagar(con, tx, "mensagem", id);
    }

    /// <summary>
    /// Busca no servidor mensagens de UMA conversa mais velhas que <paramref name="antesDe"/> e as põe aqui. Devolve
    /// quantas o servidor mandou: menos que <paramref name="quantidade"/> quer dizer que o histórico acabou. Elas ficam
    /// até a próxima abertura do aplicativo, quando a poda as tira de novo.
    /// </summary>
    public async Task<int> BaixarMensagensAntigasAsync(Conversa conversa, DateTimeOffset antesDe, int quantidade = 150,
                                                       CancellationToken ct = default)
    {
        var filtro = conversa.Escopo switch
        {
            EscopoDaConversa.Projeto when conversa.AlvoId is { } p => $"&escopo=eq.projeto&projeto_id=eq.{p:D}",
            EscopoDaConversa.Tarefa when conversa.AlvoId is { } t => $"&escopo=eq.tarefa&tarefa_id=eq.{t:D}",
            EscopoDaConversa.Geral => "&escopo=eq.geral",
            _ => null,
        };
        if (filtro is null) return 0;

        // Microssegundos, não milissegundos: o servidor guarda a hora com seis casas, e cortar para três deixaria
        // escapar a mensagem que caísse entre a mais antiga daqui e o milissegundo arredondado dela.
        var limite = Uri.EscapeDataString(antesDe.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'"));
        var linhas = await sessao.ObterAsync<JsonArray>(
            $"/mensagem?select=*{filtro}&criada_em=lt.{limite}&order=criada_em.desc&limit={quantidade}", ct) ?? [];

        lock (_gravacaoLocal)
        {
            using var con = banco.Abrir();
            var naFila = IdsPendentes(con);

            EsquemaEspelho.Baixando(con, true);
            try
            {
                using var tx = con.BeginTransaction();
                foreach (var linha in linhas.OfType<JsonObject>())
                {
                    var id = linha["id"]?.GetValue<string>()?.ToUpperInvariant();
                    if (id is null || naFila.Contains(("mensagem", id))) continue;
                    Inserir(con, tx, "mensagem", linha);
                }
                tx.Commit();
            }
            finally
            {
                EsquemaEspelho.Baixando(con, false);
            }
        }

        return linhas.Count;
    }

    /// <summary>O que aconteceu num ciclo de sincronismo.</summary>
    public readonly record struct Resultado(int Enviados, int Baixados, int Removidos, int Desfeitos = 0)
    {
        /// <summary>
        /// Se nada veio de fora e nada foi desfeito aqui, a tela não precisa ser refeita.
        /// Desfazer uma recusa muda o banco local, e a tela ainda mostra a alteração.
        /// </summary>
        public bool MudouAlgo => Baixados > 0 || Removidos > 0 || Desfeitos > 0;
    }

    /// <summary>
    /// Traz só o que mudou desde a última vez, e aplica o que foi apagado por
    /// outra pessoa. É este o caminho que roda enquanto o aplicativo está
    /// aberto — baixar tudo de minuto em minuto seria desperdício, e apagar o
    /// local antes de baixar destruiria o que ainda não subiu.
    ///
    /// Sem marco guardado, cai na carga completa: é a primeira vez.
    /// </summary>
    public async Task<Resultado> AtualizarAsync(CancellationToken ct = default)
    {
        // Sobe primeiro. O que esta máquina fez tem de chegar ao servidor
        // antes de perguntar o que mudou, senão a resposta viria sem isso.
        var enviados = await EnviarPendentesAsync(ct);

        if (LerMarco() is not { } marco)
        {
            await BaixarTudoAsync(ct);
            return new Resultado(enviados, -1, 0);
        }

        // A hora do servidor é lida ANTES de perguntar o que mudou: uma
        // alteração que caia entre a pergunta e a leitura fica com hora
        // posterior a este marco, e a próxima volta a pega.
        var inicio = sessao.HoraDoServidor;
        var desde = Momento(marco);

        var plano = await PlanejarBuscaAsync(marco, ct);

        var baixado = new Dictionary<string, JsonArray>();
        foreach (var tabela in Ordem)
        {
            if (!plano.Tabelas.Contains(tabela))
            {
                baixado[tabela] = [];
                continue;
            }

            var linhas = await sessao.ObterAsync<JsonArray>(
                $"/{tabela}?select=*&atualizado_em=gte.{desde}", ct);
            baixado[tabela] = linhas ?? [];
        }

        var apagadas = plano.Removidos
            ? await sessao.ObterAsync<JsonArray>(
                $"/removido?select=tabela,linha_id&em=gte.{desde}", ct) ?? []
            : [];

        // Só conta como passada completa depois de ter dado certo: se a
        // leitura acima falhou, o seguro continua vencido na próxima volta.
        if (plano.Completa) _ultimaPassadaCompleta = Environment.TickCount64;

        // Baixar (acima) pode demorar; a gravação local, não. Só ela fica sob a trava (e sem await dentro).
        lock (_gravacaoLocal)
        {
            using var con = banco.Abrir();

            // O que ainda não subiu é intocável. Se a gravação desta máquina falhou
            // e ficou na fila, deixar o servidor sobrescrever apagaria o trabalho
            // de quem está na frente da tela.
            var naFila = IdsPendentes(con);

            EsquemaEspelho.Baixando(con, true);
            var baixados = 0;
            var removidos = 0;

            try
            {
                using var tx = con.BeginTransaction();

                foreach (var tabela in Ordem)
                    foreach (var linha in baixado[tabela].OfType<JsonObject>())
                    {
                        var id = linha["id"]?.GetValue<string>()?.ToUpperInvariant();
                        if (id is null || naFila.Contains((tabela, id)))
                            continue;

                        // A leitura pede um instante a mais do que precisaria, de
                        // propósito, para não deixar buraco entre dois ciclos. O
                        // preço é a linha da borda voltar sempre. Comparar a marca
                        // de tempo separa o que de fato mudou do que só reapareceu
                        // — senão a tela se refaria a cada minuto, sem motivo.
                        var mudou = MarcaLocal(con, tx, tabela, id)
                                 != linha["atualizado_em"]?.GetValue<string>();

                        Inserir(con, tx, tabela, linha);
                        if (mudou) baixados++;
                    }

                // Remoções na ordem inversa: o item de checklist sai antes da
                // tarefa, senão a chave estrangeira do banco local recusa.
                foreach (var tabela in Ordem.Reverse())
                    foreach (var item in apagadas.OfType<JsonObject>())
                    {
                        if (item["tabela"]?.GetValue<string>() != tabela) continue;

                        var id = item["linha_id"]?.GetValue<string>()?.ToUpperInvariant();
                        if (id is null || naFila.Contains((tabela, id))) continue;

                        removidos += Apagar(con, tx, tabela, id);
                    }

                // Uma vez por execução, depois de tudo: tira o que ficou velho demais (não conta como "mudou algo").
                if (!_podouMensagens)
                    PodarMensagens(con, tx, naFila);

                GravarMarco(con, tx, inicio ?? sessao.HoraDoServidor);
                tx.Commit();
                _podouMensagens = true;
            }
            finally
            {
                EsquemaEspelho.Baixando(con, false);
            }

            return new Resultado(enviados, baixados, removidos, _recusadas.Count);
        }
    }

    // ----------------------------------------------- uma pergunta, não vinte e seis

    /// <summary>
    /// Quando foi a última passada completa por todas as tabelas (marcador de
    /// relógio do sistema, imune a mudança de hora). Nunca feita nesta
    /// execução: a primeira volta é sempre completa.
    /// </summary>
    private long _ultimaPassadaCompleta = long.MinValue;

    /// <summary>Até quando não adianta perguntar (houve falha há pouco).</summary>
    private long _semPerguntaAte;

    private bool PassadaCompletaVencida() =>
        _ultimaPassadaCompleta == long.MinValue
        || Environment.TickCount64 - _ultimaPassadaCompleta
           >= (long)PlanoDeBusca.PassadaCompletaACada.TotalMilliseconds;

    /// <summary>
    /// Pergunta ao servidor quais tabelas mudaram desde o marco e decide o que
    /// buscar. Qualquer falha na pergunta (função ainda não instalada no
    /// servidor, erro de rede, resposta fora do formato) cai no jeito antigo:
    /// buscar tudo. Perguntar é só uma economia, e economia nunca pode custar
    /// uma alteração perdida.
    /// </summary>
    private async Task<PlanoDeBusca> PlanejarBuscaAsync(DateTimeOffset marco, CancellationToken ct)
    {
        var completa = PassadaCompletaVencida();

        // Passada completa de qualquer jeito: nem vale gastar a pergunta.
        if (completa)
            return PlanoDeBusca.Decidir(Ordem, null, passadaCompleta: true);

        // Depois de uma falha, descansa a pergunta por um tempo. Sem isso, um
        // servidor que ainda não tem a função (404) receberia, a cada volta,
        // um pedido que sabidamente falha — somado aos 26 do jeito antigo.
        if (Environment.TickCount64 < _semPerguntaAte)
            return PlanoDeBusca.Decidir(Ordem, null, passadaCompleta: false);

        Dictionary<string, bool>? resposta = null;
        try
        {
            var linhas = await sessao.RpcAsync<JsonArray>(
                "tabelas_com_mudanca",
                new { p_desde = marco.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'") },
                ct);

            resposta = [];
            foreach (var l in linhas.OfType<JsonObject>())
            {
                if (l["tabela"]?.GetValue<string>() is { } nome && l["mudou"] is { } m)
                    resposta[nome] = m.GetValue<bool>();
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("Espelho", ex_);
            // Função ausente (404), erro do servidor ou formato inesperado:
            // resposta fica nula e o plano vira "buscar tudo".
            resposta = null;
            _semPerguntaAte = Environment.TickCount64 + (long)TimeSpan.FromMinutes(10).TotalMilliseconds;
        }

        return PlanoDeBusca.Decidir(Ordem, resposta, passadaCompleta: false);
    }

    // ------------------------------------------------------- marco de leitura

    /// <summary>Formato que o PostgREST entende num filtro de data.</summary>
    private static string Momento(DateTimeOffset quando) =>
        Uri.EscapeDataString(quando.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'"));

    private DateTimeOffset? LerMarco()
    {
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "select valor from marca where chave = 'lido_ate';";

        return cmd.ExecuteScalar() is string texto
            && DateTimeOffset.TryParse(texto, null,
                   System.Globalization.DateTimeStyles.RoundtripKind, out var quando)
            ? quando
            : null;
    }

    private static void GravarMarco(SqliteConnection con, SqliteTransaction tx,
                                    DateTimeOffset? quando)
    {
        // Sem hora do servidor não se grava marco nenhum: um marco errado faz
        // a próxima leitura pular alterações, e isso não dá erro — só falta.
        if (quando is not { } q) return;

        using var cmd = con.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            insert into marca (chave, valor) values ('lido_ate', $v)
            on conflict(chave) do update set valor = excluded.valor;
            """;
        cmd.Parameters.AddWithValue("$v", q.UtcDateTime.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// A marca de tempo que esta linha já tem aqui, ou nulo se ela nem existe.
    /// O servidor devolve com fuso ("+00:00"); comparar como texto exige que os
    /// dois lados falem o mesmo formato, e é ele quem manda nos dois.
    /// </summary>
    private static string? MarcaLocal(SqliteConnection con, SqliteTransaction tx,
                                      string tabela, string id)
    {
        using var cmd = con.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"select atualizado_em from {tabela} where id = $i;";
        cmd.Parameters.AddWithValue("$i", id);

        return cmd.ExecuteScalar() as string is { Length: > 0 } m ? m : null;
    }

    private static HashSet<(string, string)> IdsPendentes(SqliteConnection con)
    {
        using var cmd = con.CreateCommand();
        cmd.CommandText = "select tabela, linha_id from pendente;";

        var conjunto = new HashSet<(string, string)>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            conjunto.Add((r.GetString(0), r.GetString(1).ToUpperInvariant()));
        return conjunto;
    }

    private static int Apagar(SqliteConnection con, SqliteTransaction tx,
                              string tabela, string id)
    {
        using var cmd = con.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"delete from {tabela} where id = $i;";
        cmd.Parameters.AddWithValue("$i", id);
        return cmd.ExecuteNonQuery();
    }

    private static void Executar(SqliteConnection con, SqliteTransaction tx, string sql)
    {
        using var cmd = con.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static void Inserir(SqliteConnection con, SqliteTransaction tx,
                                string tabela, JsonObject linha)
    {
        var colunas = Mapa[tabela];
        var nomes = string.Join(", ", colunas.Select(c => c.Nome));
        var marcas = string.Join(", ", colunas.Select(c => "$" + c.Nome));

        using var cmd = con.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"insert or replace into {tabela} ({nomes}) values ({marcas});";

        foreach (var c in colunas)
        {
            var valor = linha[c.Nome];
            object? convertido = valor is null || valor.GetValueKind() == JsonValueKind.Null
                ? null
                : c.Tipo switch
                {
                    Tipo.Booleano => valor.GetValue<bool>() ? 1 : 0,
                    Tipo.Numero => valor.GetValue<int>(),
                    Tipo.Decimal => valor.GetValue<double>(),

                    // O servidor devolve identificador em minúsculas; o driver
                    // do banco local grava Guid em maiúsculas. Sem igualar aqui,
                    // toda linha baixada fica invisível para qualquer busca por
                    // identificador — some sem erro nenhum.
                    Tipo.Identificador => valor.GetValue<string>().ToUpperInvariant(),

                    // jsonb do servidor desce como objeto/array, não como
                    // texto pronto — precisa virar string para caber na
                    // coluna text do espelho local.
                    Tipo.Json => valor.ToJsonString(),

                    _ => valor.GetValue<string>()
                };

            cmd.Parameters.AddWithValue("$" + c.Nome, convertido ?? DBNull.Value);
        }

        cmd.ExecuteNonQuery();
    }

    // -------------------------------------------------------------- subida

    /// <summary>
    /// Leva a fila para o servidor. Devolve quantas alterações subiram.
    ///
    /// Cada item sai da fila só depois de aceito. O que falhar fica lá e vai
    /// junto na próxima tentativa — nada some em silêncio.
    /// </summary>
    public async Task<int> EnviarPendentesAsync(CancellationToken ct = default)
    {
        if (sessao.EmpresaId is not { } empresa)
            return 0;

        _falhas.Clear();
        _recusadas.Clear();

        // O que veio de antes e espera decisão não sobe daqui.
        var fila = LerFila().Where(i => !Retida(i)).ToList();
        if (fila.Count == 0)
            return 0;

        var enviados = 0;

        // Gravações na ordem das dependências; remoções na ordem inversa,
        // para não apagar um projeto antes das tarefas dele.
        foreach (var tabela in Ordem)
            foreach (var item in fila.Where(i => i.Tabela == tabela && i.Operacao == "gravar"))
                if (await SubirGravacaoAsync(tabela, item.LinhaId, empresa, ct))
                    { TirarDaFila(item); enviados++; }

        foreach (var tabela in Ordem.Reverse())
            foreach (var item in fila.Where(i => i.Tabela == tabela && i.Operacao == "apagar"))
                if (await SubirRemocaoAsync(tabela, item.LinhaId, ct))
                    { TirarDaFila(item); enviados++; }

        return enviados;
    }

    private sealed record ItemFila(string Tabela, string LinhaId, string Operacao);

    private List<ItemFila> LerFila()
    {
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "select tabela, linha_id, operacao from pendente order by marcado_em;";

        var lista = new List<ItemFila>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(new ItemFila(r.GetString(0), r.GetString(1), r.GetString(2)));
        return lista;
    }

    private void TirarDaFila(ItemFila item)
    {
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "delete from pendente where tabela = $t and linha_id = $i;";
        cmd.Parameters.AddWithValue("$t", item.Tabela);
        cmd.Parameters.AddWithValue("$i", item.LinhaId);
        cmd.ExecuteNonQuery();
    }

    private async Task<bool> SubirGravacaoAsync(string tabela, string id, Guid empresa,
                                                CancellationToken ct)
    {
        var linha = LerLinha(tabela, id);

        // Some do local antes de subir: a remoção cuida disso, não a gravação.
        if (linha is null)
            return true;

        // Item de checklist cuja tarefa já não existe aqui é resto de tarefa
        // apagada (o apagar local não leva os itens junto): o servidor recusa
        // por chave estrangeira, o item nunca sai da fila e a abertura do app
        // trava com "Não é seguro recarregar tudo". Sai da fila; a linha fica.
        if (tabela == "checklist_item" && linha["tarefa_id"]?.GetValue<string>() is { } tarefaDoItem
            && !ExisteLocal("tarefa", tarefaDoItem))
            return true;

        linha["empresa_id"] = empresa.ToString();

        // Quem escreve a marca de tempo é o servidor, pelo relógio dele. Mandar
        // a nossa seria mandar palpite — e numa linha recém-criada aqui ela nem
        // existe ainda, o que o servidor recusa.
        linha.Remove("atualizado_em");

        try
        {
            await sessao.EnviarAsync<JsonArray>(
                HttpMethod.Post, $"/{tabela}?on_conflict=id", linha, ct,
                mesclarExistente: true);
            return true;
        }
        catch (ErroServidor e) when (e.SemConexao)
        {
            throw;   // sem internet, não adianta insistir nos próximos
        }
        catch (ErroServidor e) when (e.Definitiva)
        {
            // O servidor disse "não" e vai dizer "não" de novo. Deixar na fila
            // trava a abertura do app para sempre; o certo é desfazer aqui e avisar.
            return await DesfazerRecusaAsync(tabela, id, "gravar", e, ct);
        }
        catch (ErroServidor e)
        {
            _falhas.Add($"{tabela}: {e.Message}");
            return false;   // fica na fila para a próxima tentativa
        }
    }

    /// <summary>
    /// Devolve a linha ao que o servidor tem e registra a recusa. Devolve verdadeiro
    /// se o item pode sair da fila; falso se não deu para desfazer agora (então ele
    /// fica, e a próxima volta tenta de novo).
    /// </summary>
    private async Task<bool> DesfazerRecusaAsync(string tabela, string id, string operacao,
                                                 ErroServidor motivo, CancellationToken ct)
    {
        // O que a pessoa tinha, antes de a tela voltar ao que o servidor tem. Lido ANTES de
        // reverter; guardado só depois de reverter, para não ficar cópia de um desfazer que
        // não aconteceu (a volta seguinte tenta de novo e guardaria outra).
        JsonObject? antes = null;
        try { antes = ExisteLocal(tabela, id) ? LerLinha(tabela, id) : null; }
        catch (Exception ex_) { global::Verao.Data.Registro.Erro("espelho", ex_); }

        try
        {
            await ReverterAsync(tabela, id, ct);
        }
        catch (ErroServidor e) when (e.SemConexao)
        {
            throw;
        }
        catch (ErroServidor e)
        {
            _falhas.Add($"{tabela}: {motivo.Message} (e não consegui desfazer: {e.Message})");
            return false;
        }

        GuardarCopiaDaRecusa(tabela, id, operacao, motivo.Message, antes);

        var recusa = new Recusa(tabela, operacao, motivo.Message);
        _recusadas.Add(recusa);
        global::Verao.Data.Registro.Aviso("espelho",
            $"servidor recusou e a alteração foi desfeita: {tabela} ({operacao}): {motivo.Message}");
        Recusou?.Invoke(recusa);
        return true;
    }

    /// <summary>Quantas cópias de recusa o banco guarda (as mais antigas saem).</summary>
    private const int CopiasDeRecusaGuardadas = 200;

    /// <summary>
    /// Guarda, no banco cifrado, a linha como a pessoa a deixou antes do desfazer. Falha aqui
    /// nunca pode impedir o desfazer: a cópia é rede de segurança, não parte do caminho.
    /// </summary>
    private void GuardarCopiaDaRecusa(string tabela, string id, string operacao, string motivo, JsonObject? antes)
    {
        try
        {
            using var con = banco.Abrir();
            using (var cmd = con.CreateCommand())
            {
                cmd.CommandText = "insert into recusa_copia (tabela, linha_id, operacao, motivo, linha_json) " +
                                  "values ($t, $i, $o, $m, $j);";
                cmd.Parameters.AddWithValue("$t", tabela);
                cmd.Parameters.AddWithValue("$i", id);
                cmd.Parameters.AddWithValue("$o", operacao);
                cmd.Parameters.AddWithValue("$m", motivo);
                cmd.Parameters.AddWithValue("$j", (object?)antes?.ToJsonString() ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }

            using var poda = con.CreateCommand();
            poda.CommandText = "delete from recusa_copia where n <= (select max(n) from recusa_copia) - $max;";
            poda.Parameters.AddWithValue("$max", CopiasDeRecusaGuardadas);
            poda.ExecuteNonQuery();
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("espelho", ex_);
        }
    }

    /// <summary>
    /// Faz a linha local igual à do servidor: se ela existe lá, copia; se não existe
    /// (foi criada só aqui e o servidor recusou), apaga daqui. Os gatilhos ficam
    /// desligados durante a escrita, senão o próprio desfazer entraria na fila.
    /// </summary>
    private async Task ReverterAsync(string tabela, string id, CancellationToken ct)
    {
        var achadas = await sessao.ObterAsync<JsonArray>($"/{tabela}?id=eq.{id}&select=*", ct);
        var doServidor = achadas?.OfType<JsonObject>().FirstOrDefault();

        using var con = banco.Abrir();
        EsquemaEspelho.Baixando(con, true);
        try
        {
            using var tx = con.BeginTransaction();
            if (doServidor is not null)
                Inserir(con, tx, tabela, doServidor);
            else
                Apagar(con, tx, tabela, id.ToUpperInvariant());
            tx.Commit();
        }
        finally
        {
            EsquemaEspelho.Baixando(con, false);
        }
    }

    private async Task<bool> SubirRemocaoAsync(string tabela, string id, CancellationToken ct)
    {
        try
        {
            await sessao.EnviarAsync<JsonArray>(
                HttpMethod.Delete, $"/{tabela}?id=eq.{id}", null, ct);
            return true;
        }
        catch (ErroServidor e) when (e.SemConexao)
        {
            throw;
        }
        catch (ErroServidor e) when (e.Definitiva)
        {
            // Apagar foi recusado: a linha volta a existir aqui, como no servidor.
            return await DesfazerRecusaAsync(tabela, id, "apagar", e, ct);
        }
        catch (ErroServidor e)
        {
            _falhas.Add($"{tabela}: {e.Message}");
            return false;
        }
    }

    private bool ExisteLocal(string tabela, string id)
    {
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = $"select 1 from {tabela} where id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteScalar() is not null;
    }

    private JsonObject? LerLinha(string tabela, string id)
    {
        var colunas = Mapa[tabela];

        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = $"select {string.Join(", ", colunas.Select(c => c.Nome))} " +
                          $"from {tabela} where id = $id;";
        cmd.Parameters.AddWithValue("$id", id);

        using var r = cmd.ExecuteReader();
        if (!r.Read())
            return null;

        var obj = new JsonObject();

        for (var i = 0; i < colunas.Length; i++)
        {
            var c = colunas[i];

            if (r.IsDBNull(i))
            {
                obj[c.Nome] = null;
                continue;
            }

            obj[c.Nome] = c.Tipo switch
            {
                Tipo.Booleano => JsonValue.Create(r.GetInt32(i) == 1),
                Tipo.Numero => JsonValue.Create(r.GetInt32(i)),
                Tipo.Decimal => JsonValue.Create(r.GetDouble(i)),

                // Vazio numa coluna de identificador é ausência de vínculo, e
                // vira nulo. Vazio numa coluna de texto é texto vazio mesmo —
                // mandar nulo faria o servidor recusar, porque lá esses campos
                // são obrigatórios com valor padrão.
                Tipo.Identificador => string.IsNullOrEmpty(r.GetString(i))
                    ? null
                    : JsonValue.Create(r.GetString(i)),

                // Vai como objeto/array de verdade, não como texto — a coluna
                // lá é jsonb, e texto encaixado dobraria a codificação.
                Tipo.Json => JsonNode.Parse(r.GetString(i)),

                _ => JsonValue.Create(r.GetString(i))
            };
        }

        return obj;
    }
}
