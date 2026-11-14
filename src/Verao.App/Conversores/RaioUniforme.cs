using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;

namespace Verao.App.Conversores;

/// <summary>
/// O raio dos cantos do tema é gravado como um número só (0 a 40) — o mesmo
/// valor nos quatro cantos. Este conversor é o que deixa a prévia do
/// Briefing usar esse número direto num CornerRadius, sem cada tela que
/// precisar disso ter que montar o struct na mão. Aceita um teto opcional
/// via ConverterParameter (ex.: "15") — pra campos grandes como a resposta
/// longa, onde um raio de 40 (o máximo do slider) já fica exagerado demais
/// pro tamanho da caixa.
/// </summary>
public sealed class RaioUniforme : IValueConverter
{
    public static readonly RaioUniforme Instancia = new();

    public object Convert(object? valor, Type destino, object? parametro, CultureInfo cultura)
    {
        double raio = valor switch
        {
            int i => i,
            double d => d,
            _ => 0
        };

        if (parametro is string texto && double.TryParse(texto, NumberStyles.Any, CultureInfo.InvariantCulture, out var teto))
            raio = Math.Min(raio, teto);

        return new CornerRadius(raio);
    }

    public object ConvertBack(object? valor, Type destino, object? parametro, CultureInfo cultura) =>
        throw new NotSupportedException();
}
