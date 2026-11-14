namespace Verao.Core.Modelos;

/// <summary>
/// A escala de temperatura do Acompanhamento (CRM): cinco níveis fixos, de
/// "Muito Frio" a "Muito Quente". Não é configurável por escritório — ao
/// contrário de uma coluna do quadro, o significado de "quente" precisa ser
/// o mesmo em toda pergunta e em todo escritório para a média fazer sentido.
///
/// Cada resposta que o administrador marcar como geradora de flag
/// (<see cref="BlocoFormulario.GeraFlag"/>) tem uma opção
/// (<see cref="OpcaoBloco.TemperaturaValor"/>) ligada a um destes níveis.
/// Quando um lead responde, a temperatura dele é a média dos níveis de toda
/// resposta marcada como flag, arredondada para o nível mais próximo — três
/// perguntas respondidas Quente(4)/Morno(3)/Frio(2) dão média 3, que é Morno.
/// </summary>
public static class TemperaturaLead
{
    public static readonly NivelTemperatura[] Niveis =
    [
        new(1, "Muito Frio"),
        new(2, "Frio"),
        new(3, "Morno"),
        new(4, "Quente"),
        new(5, "Muito Quente")
    ];

    /// <summary>
    /// Nulo quando nenhuma das respostas do lead tocou uma pergunta
    /// geradora de flag — "sem temperatura ainda", não "frio".
    /// </summary>
    public static NivelTemperatura? Calcular(IEnumerable<int> valoresMarcados)
    {
        var lista = valoresMarcados.ToList();
        if (lista.Count == 0) return null;

        var media = lista.Average();
        var arredondado = Math.Clamp(
            (int)Math.Round(media, MidpointRounding.AwayFromZero), 1, 5);

        return Niveis.First(n => n.Valor == arredondado);
    }
}

public sealed record NivelTemperatura(int Valor, string Nome)
{
    /// <summary>Escolhem a classe XAML que pinta o nível (ver as classes
    /// "temp*" em Shell.axaml). "Morno", o meio da escala, fica sem uma: o
    /// chip/texto neutro de sempre já serve pra ele.</summary>
    public bool MuitoFria => Valor == 1;
    public bool Fria => Valor == 2;
    public bool Quente => Valor == 4;
    public bool MuitoQuente => Valor == 5;
}
