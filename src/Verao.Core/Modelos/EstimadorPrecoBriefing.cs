using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Verao.Core.Modelos;

/// <summary>
/// Refaz, do lado do Verão, a mesma conta interna do Financeiro (ver
/// claude/verao-financeiro-precificacao-base.md e
/// <see cref="ResultadoCustoFixo"/>) para mostrar uma estimativa a partir de
/// um Briefing — o site hoje só recolhe as respostas, não calcula nada (ver
/// claude/verao-publicacao-briefing.md). A conta, para o tipo de projeto
/// escolhido:
///
/// <code>
/// Valor estimado = (Piso de Venda vigente + Área do projeto × PrecoPorM2 (do tipo))
///                   × Multiplicador da opção de "Tipo de obra" escolhida,
///                     se houver esse bloco — o multiplicador incide sobre o
///                     projeto inteiro, Piso incluso, não só sobre a parte da área.
/// </code>
///
/// <see cref="TipoProjeto.PrecoPorM2"/> já é, por si só, VHT × Markup ÷
/// Fator m²/hora do tipo — não é mais digitado à mão, é recalculado junto
/// com o Piso de Venda vigente sempre que um administrador aciona
/// "recalcular preços" na tela de Tipos de Projeto.
///
/// A área vem do bloco <see cref="TipoBloco.TamanhoDoProjeto"/>, e chega
/// sempre como um número de m² pronto, qualquer que seja a estratégia do
/// tipo (área direta, composição de ambientes ou slider) — é o próprio site
/// quem já soma a composição de ambientes antes de gravar a resposta.
///
/// Devolve <c>null</c> quando falta informação essencial (o formulário não
/// tem os blocos certos, o tipo escolhido não existe mais no catálogo, ou a
/// área não é um número válido) — mostrar "sem estimativa" é mais honesto
/// que inventar um valor.
/// </summary>
public static class EstimadorPrecoBriefing
{
    public static double? Estimar(
        FormularioPrecificacao formulario, IReadOnlyList<TipoProjeto> catalogo, string respostasJson,
        double pisoDeVenda)
    {
        if (LerObjeto(respostasJson) is not { } respostas)
            return null;

        var blocoTipo = formulario.Blocos.FirstOrDefault(b => b.Tipo == TipoBloco.SelecionarTipoDeProjeto);
        var blocoTamanho = formulario.Blocos.FirstOrDefault(b => b.Tipo == TipoBloco.TamanhoDoProjeto);
        if (blocoTipo is null || blocoTamanho is null)
            return null;

        if (Texto(respostas, blocoTipo.Id) is not { } tipoIdTexto || !Guid.TryParse(tipoIdTexto, out var tipoId))
            return null;

        var tipo = catalogo.FirstOrDefault(t => t.Id == tipoId);
        if (tipo is null)
            return null;

        if (!TentarLerNumero(Texto(respostas, blocoTamanho.Id), out var area) || area <= 0)
            return null;

        var preco = pisoDeVenda + area * tipo.PrecoPorM2;

        // Pode haver mais de um bloco de "Tipo de obra" em teoria (embora a
        // tela de edição só ofereça um), mas nem todo formulário tem um —
        // sem ele, o preço fica só no Piso de Venda + área × preço por m².
        foreach (var blocoObra in formulario.Blocos.Where(b => b.Tipo == TipoBloco.TipoDeObra))
        {
            if (Texto(respostas, blocoObra.Id) is not { } opcaoId)
                continue;

            var opcao = blocoObra.Opcoes.FirstOrDefault(o => o.Id == opcaoId);
            if (opcao is not null)
                preco *= opcao.Multiplicador;
        }

        return preco;
    }

    private static JsonObject? LerObjeto(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Lê uma propriedade como texto, tolerando ausência, nulo, ou
    /// um valor que não é string escalar (nunca lança).</summary>
    internal static string? Texto(JsonObject respostas, string chave) =>
        respostas.TryGetPropertyValue(chave, out var node) && node is JsonValue valor
        && valor.TryGetValue<string>(out var texto)
            ? texto
            : null;

    /// <summary>Lê uma propriedade como lista de textos — usada pelas
    /// respostas de múltipla escolha (com ou sem imagem). Ausente, nulo, ou
    /// um valor que não é lista vira lista vazia.</summary>
    internal static IReadOnlyList<string> Lista(JsonObject respostas, string chave)
    {
        if (!respostas.TryGetPropertyValue(chave, out var node) || node is not JsonArray array)
            return [];

        var lista = new List<string>();
        foreach (var item in array)
            if (item is JsonValue valor && valor.TryGetValue<string>(out var texto))
                lista.Add(texto);
        return lista;
    }

    /// <summary>Um arquivo recebido pela pergunta de upload — "Caminho" nulo
    /// quer dizer resposta gravada antes do upload de verdade existir
    /// (servidor/29_briefing_upload_arquivo.sql): só o nome ficou, o
    /// conteúdo nunca chegou a sair do navegador de quem enviou.</summary>
    internal readonly record struct ArquivoRecebido(string Nome, string? Caminho);

    /// <summary>Lê a resposta de uma pergunta "Upload de arquivo". Aceita os
    /// dois formatos que já existiram: lista de strings (nome só, formato
    /// antigo) e lista de objetos {Nome, Caminho} (formato atual) — sem
    /// isto, toda resposta gravada antes desta mudança pararia de aparecer.</summary>
    internal static IReadOnlyList<ArquivoRecebido> ListaArquivos(JsonObject respostas, string chave)
    {
        if (!respostas.TryGetPropertyValue(chave, out var node) || node is not JsonArray array)
            return [];

        var lista = new List<ArquivoRecebido>();
        foreach (var item in array)
        {
            switch (item)
            {
                case JsonValue valor when valor.TryGetValue<string>(out var nome):
                    lista.Add(new ArquivoRecebido(nome, null));
                    break;

                case JsonObject obj when Texto(obj, "Nome") is { } nomeObj:
                    lista.Add(new ArquivoRecebido(nomeObj, Texto(obj, "Caminho")));
                    break;
            }
        }
        return lista;
    }

    /// <summary>Aceita tanto vírgula quanto ponto como separador decimal —
    /// os campos numéricos do site são texto livre, e quem preenche pode
    /// digitar do jeito que o teclado do celular sugerir.</summary>
    private static bool TentarLerNumero(string? texto, out double valor)
    {
        valor = 0;
        if (string.IsNullOrWhiteSpace(texto))
            return false;

        return double.TryParse(texto.Trim().Replace(',', '.'),
            NumberStyles.Float, CultureInfo.InvariantCulture, out valor);
    }
}
