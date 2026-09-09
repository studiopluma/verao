using System.Globalization;
using Avalonia.Data.Converters;

namespace Verao.App.Conversores;

/// <summary>
/// Subtrai um valor fixo de uma medida. Serve para dizer "a altura visível
/// menos o cabeçalho", coisa que a linguagem de ligação do XAML não faz
/// sozinha.
/// </summary>
public sealed class Menos : IValueConverter
{
    public static readonly Menos Instancia = new();

    public object Convert(object? valor, Type destino, object? parametro, CultureInfo cultura)
    {
        if (valor is not double numero)
            return 0d;

        var desconto = parametro is string texto && double.TryParse(
            texto, NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? d : 0;

        var resultado = numero - desconto;
        return resultado < 0 ? 0d : resultado;
    }

    public object ConvertBack(object? valor, Type destino, object? parametro, CultureInfo cultura) =>
        throw new NotSupportedException();
}
