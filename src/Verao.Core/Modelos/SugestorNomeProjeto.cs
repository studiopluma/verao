using System.Text.Json;
using System.Text.Json.Nodes;

namespace Verao.Core.Modelos;

/// <summary>
/// Sugere o nome e o tipo de projeto a partir de um lead do Briefing, para a
/// tela de Acompanhamento poder criar o projeto dele sem digitar tudo de
/// novo — o cliente e o tipo já foram respondidos lá.
///
/// O nome segue "Nome do cliente - Tipo de projeto - Tipo de obra", pulando
/// a parte que não deu para responder (formulário sem essas perguntas, ou
/// lead que não chegou a marcar).
/// </summary>
public static class SugestorNomeProjeto
{
    public static (string Nome, TipoProjeto? Tipo) Sugerir(
        string nomeCliente, FormularioPrecificacao formulario,
        IReadOnlyList<TipoProjeto> catalogo, string respostasJson)
    {
        JsonObject? respostas;
        try { respostas = JsonNode.Parse(respostasJson) as JsonObject; }
        catch (JsonException) { respostas = null; }

        var partes = new List<string> { nomeCliente };
        TipoProjeto? tipo = null;

        if (respostas is not null)
        {
            var blocoTipo = formulario.Blocos.FirstOrDefault(b => b.Tipo == TipoBloco.SelecionarTipoDeProjeto);
            if (blocoTipo is not null
                && EstimadorPrecoBriefing.Texto(respostas, blocoTipo.Id) is { } tipoIdTexto
                && Guid.TryParse(tipoIdTexto, out var tipoId))
            {
                tipo = catalogo.FirstOrDefault(t => t.Id == tipoId);
                if (tipo is not null) partes.Add(tipo.Nome);
            }

            var blocoObra = formulario.Blocos.FirstOrDefault(b => b.Tipo == TipoBloco.TipoDeObra);
            if (blocoObra is not null
                && EstimadorPrecoBriefing.Texto(respostas, blocoObra.Id) is { } obraId
                && blocoObra.Opcoes.FirstOrDefault(o => o.Id == obraId) is { } opcao)
            {
                partes.Add(opcao.Rotulo);
            }
        }

        return (string.Join(" - ", partes), tipo);
    }
}
