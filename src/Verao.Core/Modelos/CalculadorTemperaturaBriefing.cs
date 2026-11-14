using System.Text.Json;
using System.Text.Json.Nodes;

namespace Verao.Core.Modelos;

/// <summary>
/// A temperatura de um lead: a média das respostas dele nas perguntas
/// marcadas como geradoras de flag (<see cref="BlocoFormulario.GeraFlag"/>),
/// arredondada para o nível mais próximo — ver <see cref="TemperaturaLead"/>.
/// Espelha o mesmo jeito de ler o JSON de <see cref="FormatadorRespostaBriefing"/>,
/// porque é o mesmo dado (chave = id do bloco, valor = id da opção ou lista
/// de ids), só que aqui interessa a temperatura da opção, não o rótulo dela.
/// </summary>
public static class CalculadorTemperaturaBriefing
{
    public static NivelTemperatura? Calcular(FormularioPrecificacao formulario, string respostasJson)
    {
        JsonObject? respostas;
        try { respostas = JsonNode.Parse(respostasJson) as JsonObject; }
        catch (JsonException) { respostas = null; }

        if (respostas is null) return null;

        var valores = new List<int>();

        foreach (var bloco in formulario.Blocos)
        {
            if (!bloco.GeraFlag) continue;

            switch (bloco.Tipo)
            {
                case TipoBloco.CaixaSelecaoMultipla:
                case TipoBloco.CaixaSelecaoMultiplaComImagem:
                    foreach (var id in EstimadorPrecoBriefing.Lista(respostas, bloco.Id))
                        if (bloco.Opcoes.FirstOrDefault(o => o.Id == id)?.TemperaturaValor is { } valorMultiplo)
                            valores.Add(valorMultiplo);
                    break;

                default:
                    if (EstimadorPrecoBriefing.Texto(respostas, bloco.Id) is { } opcaoId
                        && bloco.Opcoes.FirstOrDefault(o => o.Id == opcaoId)?.TemperaturaValor is { } valor)
                        valores.Add(valor);
                    break;
            }
        }

        return TemperaturaLead.Calcular(valores);
    }
}
