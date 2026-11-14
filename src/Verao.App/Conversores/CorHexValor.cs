using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Verao.App.Conversores;

/// <summary>
/// Vai e volta entre o hexadecimal gravado no tema do formulário público
/// ("#B5533C") e o Color que o ColorPicker de verdade da tela de Briefing
/// usa. Diferente do <see cref="CorHex"/> (que só pinta pincéis, numa via
/// só), este conversor também escreve de volta — é o que deixa escolher a
/// cor na roda de cores em vez de digitar o código.
/// </summary>
public sealed class CorHexValor : IValueConverter
{
    public static readonly CorHexValor Instancia = new();

    public object? Convert(object? valor, Type destino, object? parametro, CultureInfo cultura) =>
        valor is string texto && Color.TryParse(texto, out var cor) ? cor : Colors.Transparent;

    public object? ConvertBack(object? valor, Type destino, object? parametro, CultureInfo cultura) =>
        valor is Color cor ? $"#{cor.R:X2}{cor.G:X2}{cor.B:X2}" : null;
}
