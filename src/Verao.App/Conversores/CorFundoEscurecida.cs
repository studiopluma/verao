using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Verao.App.Conversores;

/// <summary>
/// Escurece levemente a cor de fundo do formulário público, pro fundo dos
/// campos de texto da prévia (resposta curta/longa, área do projeto,
/// quantidade de ambientes) se destacar da página sem precisar de uma cor
/// à parte — segue a cor de fundo escolhida no tema, não o tema do próprio
/// app (claro/escuro). Hex inválido vira transparente, como o CorHex.
/// </summary>
public sealed class CorFundoEscurecida : IValueConverter
{
    public static readonly CorFundoEscurecida Instancia = new();

    /// <summary>Quantos pontos percentuais escurecer — "poucos tons abaixo",
    /// não um contraste forte.</summary>
    private const double Fator = 0.08;

    public object Convert(object? valor, Type destino, object? parametro, CultureInfo cultura)
    {
        if (valor is not string texto || !Color.TryParse(texto, out var cor))
            return Brushes.Transparent;

        byte Escurecer(byte canal) => (byte)Math.Max(0, canal * (1 - Fator));

        return new SolidColorBrush(new Color(cor.A, Escurecer(cor.R), Escurecer(cor.G), Escurecer(cor.B)));
    }

    public object ConvertBack(object? valor, Type destino, object? parametro, CultureInfo cultura) =>
        throw new NotSupportedException();
}
