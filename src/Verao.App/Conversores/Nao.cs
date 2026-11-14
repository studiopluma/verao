using System.Globalization;
using Avalonia.Data.Converters;

namespace Verao.App.Conversores;

/// <summary>
/// Nega um booleano. Existe porque o "!" da linguagem de ligação do XAML só
/// tem precedente neste código sobre uma propriedade direta — aqui a
/// prévia do Briefing precisa negar uma propriedade alcançada por um
/// caminho (<c>Formulario.FonteSerifada</c>), e este conversor evita
/// apostar numa sintaxe sem uso anterior no projeto.
/// </summary>
public sealed class Nao : IValueConverter
{
    public static readonly Nao Instancia = new();

    public object Convert(object? valor, Type destino, object? parametro, CultureInfo cultura) =>
        valor is bool b ? !b : valor is null;

    public object ConvertBack(object? valor, Type destino, object? parametro, CultureInfo cultura) =>
        Convert(valor, destino, parametro, cultura);
}
