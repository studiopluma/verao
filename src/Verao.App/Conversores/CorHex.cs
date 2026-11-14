using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Verao.App.Conversores;

/// <summary>
/// Transforma o texto hexadecimal gravado no tema do formulário público
/// ("#B5533C") num pincel de verdade, para a prévia do Briefing pintar com a
/// cor que o escritório escolheu. Hex inválido (ainda sendo digitado, ou
/// corrompido) vira transparente em vez de derrubar a tela.
/// </summary>
public sealed class CorHex : IValueConverter
{
    public static readonly CorHex Instancia = new();

    public object Convert(object? valor, Type destino, object? parametro, CultureInfo cultura)
    {
        if (valor is string texto && Color.TryParse(texto, out var cor))
            return new SolidColorBrush(cor);

        return Brushes.Transparent;
    }

    public object ConvertBack(object? valor, Type destino, object? parametro, CultureInfo cultura) =>
        throw new NotSupportedException();
}
