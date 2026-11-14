using System.Globalization;
using System.Text;

namespace Verao.App;

/// <summary>
/// Formatação e leitura dos números do financeiro. Não usa a cultura do
/// sistema, pela mesma razão das datas ficarem em ISO no banco: o que a
/// pessoa vê e o que ela digita não pode depender do idioma configurado na
/// máquina.
/// </summary>
public static class Numeros
{
    public static string FormatarMoeda(double valor) => $"R$ {ComVirgula(valor, 2)}";

    public static string FormatarHoras(double valor) => $"{ComVirgula(valor, 1)} h";

    public static string ComVirgula(double valor, int casas)
    {
        var negativo = valor < 0;
        valor = Math.Round(Math.Abs(valor), casas);

        var texto = valor.ToString("F" + casas, CultureInfo.InvariantCulture);
        var ponto = texto.IndexOf('.');
        var inteiro = ponto < 0 ? texto : texto[..ponto];
        var decimais = ponto < 0 ? "" : "," + texto[(ponto + 1)..];

        return (negativo ? "-" : "") + AgruparMilhares(inteiro) + decimais;
    }

    private static string AgruparMilhares(string digitos)
    {
        if (digitos.Length <= 3)
            return digitos;

        var sb = new StringBuilder();
        var primeiro = digitos.Length % 3;
        if (primeiro > 0)
        {
            sb.Append(digitos[..primeiro]);
            sb.Append('.');
        }

        for (var i = primeiro; i < digitos.Length; i += 3)
        {
            sb.Append(digitos, i, 3);
            if (i + 3 < digitos.Length)
                sb.Append('.');
        }

        return sb.ToString();
    }

    /// <summary>
    /// Lê o que a pessoa digitou, aceitando vírgula ou ponto como separador
    /// decimal — inclusive o "1.234,56" com ponto de milhar, desde que venha
    /// junto de uma vírgula. Texto que não dá para entender mantém o valor
    /// anterior, em vez de zerar o campo por engano. Nunca devolve negativo.
    /// </summary>
    public static double Ler(string texto, double valorAnterior)
    {
        texto = texto.Trim();
        if (texto.Length == 0)
            return 0;

        if (texto.Contains(','))
            texto = texto.Replace(".", "").Replace(",", ".");

        return double.TryParse(texto, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) && v >= 0
            ? v
            : valorAnterior;
    }
}
