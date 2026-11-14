using System.Text.Json;
using System.Text.Json.Nodes;

namespace Verao.Core.Modelos;

/// <summary>Um arquivo que a pessoa enviou por uma pergunta de upload, já
/// recebido no Storage — pronto para o Verão baixar e colocar na pasta do
/// projeto (ver servidor/29_briefing_upload_arquivo.sql).</summary>
public sealed record ArquivoRecebidoBriefing(string Nome, string Caminho, string SubpastaUpload);

/// <summary>Uma pergunta do Briefing e o texto legível da resposta dada por
/// um lead — usado pela tela de acompanhamento para mostrar o que a pessoa
/// preencheu sem expor o JSON bruto (chaves de bloco, ids de opção).
///
/// <see cref="Imagens"/> só vem preenchido para as perguntas "com imagem"
/// (<see cref="TipoBloco.MultiplaEscolhaComImagem"/> e
/// <see cref="TipoBloco.CaixaSelecaoMultiplaComImagem"/>): a mesma imagem
/// que o escritório escolheu para a opção, do jeito que o cliente final viu
/// no formulário público — não basta mostrar o rótulo da opção marcada.
///
/// <see cref="Arquivos"/> só vem preenchido para "Upload de arquivo", e só
/// com o que realmente chegou ao Storage — um arquivo gravado antes do
/// upload de verdade existir (só o nome, sem caminho) não entra aqui.</summary>
public sealed record ItemRespostaBriefing(
    string Rotulo, string Valor, IReadOnlyList<string> Imagens, IReadOnlyList<ArquivoRecebidoBriefing> Arquivos)
{
    public ItemRespostaBriefing(string rotulo, string valor) : this(rotulo, valor, [], []) { }

    public bool TemImagens => Imagens.Count > 0;
}

/// <summary>
/// Traduz o JSON bruto de uma <see cref="BriefingResposta"/> (chave = id do
/// bloco, valor = o que o site guardou) para algo que se lê na tela: o nome
/// do Tipo de Projeto em vez do seu id, o rótulo da opção em vez do id dela,
/// e assim por diante — espelhando exatamente o que cada
/// <c>desenharX(bloco)</c> do site público grava (ver
/// site-briefing/index.html).
/// </summary>
public static class FormatadorRespostaBriefing
{
    public static List<ItemRespostaBriefing> Formatar(
        FormularioPrecificacao formulario, IReadOnlyList<TipoProjeto> catalogo, string respostasJson)
    {
        var itens = new List<ItemRespostaBriefing>();

        JsonObject? respostas;
        try { respostas = JsonNode.Parse(respostasJson) as JsonObject; }
        catch (JsonException) { respostas = null; }

        if (respostas is null)
            return itens;

        foreach (var bloco in formulario.Blocos)
        {
            var rotulo = string.IsNullOrWhiteSpace(bloco.Rotulo) ? "(sem rótulo)" : bloco.Rotulo;
            var valor = FormatarValor(bloco, catalogo, respostas);
            if (valor is not null)
                itens.Add(new ItemRespostaBriefing(
                    rotulo, valor, ImagensDaResposta(bloco, respostas), ArquivosDaResposta(bloco, respostas)));
        }

        return itens;
    }

    private static IReadOnlyList<ArquivoRecebidoBriefing> ArquivosDaResposta(BlocoFormulario bloco, JsonObject respostas)
    {
        if (bloco.Tipo != TipoBloco.UploadDeArquivo)
            return [];

        var subpasta = string.IsNullOrWhiteSpace(bloco.SubpastaUpload) ? "Briefing" : bloco.SubpastaUpload;

        return EstimadorPrecoBriefing.ListaArquivos(respostas, bloco.Id)
            .Where(a => a.Caminho is not null)
            .Select(a => new ArquivoRecebidoBriefing(a.Nome, a.Caminho!, subpasta))
            .ToList();
    }

    private static IReadOnlyList<string> ImagensDaResposta(BlocoFormulario bloco, JsonObject respostas) =>
        bloco.Tipo switch
        {
            TipoBloco.MultiplaEscolhaComImagem =>
                EstimadorPrecoBriefing.Texto(respostas, bloco.Id) is { } opcaoId
                    && bloco.Opcoes.FirstOrDefault(o => o.Id == opcaoId) is { Imagem.Length: > 0 } opcao
                    ? [opcao.Imagem]
                    : [],

            TipoBloco.CaixaSelecaoMultiplaComImagem =>
                EstimadorPrecoBriefing.Lista(respostas, bloco.Id)
                    .Select(id => bloco.Opcoes.FirstOrDefault(o => o.Id == id)?.Imagem)
                    .Where(img => !string.IsNullOrEmpty(img))
                    .Select(img => img!)
                    .ToList(),

            _ => []
        };

    private static string? FormatarValor(
        BlocoFormulario bloco, IReadOnlyList<TipoProjeto> catalogo, JsonObject respostas)
    {
        switch (bloco.Tipo)
        {
            case TipoBloco.SelecionarTipoDeProjeto:
                if (EstimadorPrecoBriefing.Texto(respostas, bloco.Id) is not { } tipoIdTexto)
                    return null;
                if (Guid.TryParse(tipoIdTexto, out var tipoId))
                {
                    var tipo = catalogo.FirstOrDefault(t => t.Id == tipoId);
                    if (tipo is not null) return tipo.Nome;
                }
                return "(tipo removido do catálogo)";

            case TipoBloco.TipoDeObra:
            case TipoBloco.MultiplaEscolha:
            case TipoBloco.MultiplaEscolhaComImagem:
            case TipoBloco.ListaSuspensa:
                if (EstimadorPrecoBriefing.Texto(respostas, bloco.Id) is not { } opcaoId)
                    return null;
                return bloco.Opcoes.FirstOrDefault(o => o.Id == opcaoId)?.Rotulo ?? "(opção removida)";

            case TipoBloco.CaixaSelecaoMultipla:
            case TipoBloco.CaixaSelecaoMultiplaComImagem:
                var ids = EstimadorPrecoBriefing.Lista(respostas, bloco.Id);
                if (ids.Count == 0) return null;
                var rotulos = ids.Select(id => bloco.Opcoes.FirstOrDefault(o => o.Id == id)?.Rotulo ?? "(opção removida)");
                return string.Join(", ", rotulos);

            case TipoBloco.TamanhoDoProjeto:
                return EstimadorPrecoBriefing.Texto(respostas, bloco.Id) is { } area && area.Length > 0
                    ? $"{area} m²"
                    : null;

            case TipoBloco.UploadDeArquivo:
                var recebidos = EstimadorPrecoBriefing.ListaArquivos(respostas, bloco.Id);
                if (recebidos.Count == 0) return null;
                return string.Join(", ", recebidos.Select(a =>
                    a.Caminho is not null ? a.Nome : $"{a.Nome} (envio falhou — não chegou a receber)"));

            case TipoBloco.RespostaCurta:
            case TipoBloco.RespostaLonga:
            default:
                return EstimadorPrecoBriefing.Texto(respostas, bloco.Id) is { Length: > 0 } texto ? texto : null;
        }
    }
}
