using System.Text;

namespace Verao.Core;

/// <summary>
/// Formatação e conferência de documentos brasileiros. Funções puras, sem
/// dependência de tela ou banco — o que as torna fáceis de testar.
///
/// Guardamos sempre só os dígitos. A pontuação é aplicada na hora de mostrar,
/// porque assim uma busca por "12345678900" encontra o mesmo registro que uma
/// busca por "123.456.789-00".
/// </summary>
public static class Documentos
{
    public static string SoDigitos(string? texto)
    {
        if (string.IsNullOrEmpty(texto)) return "";

        var sb = new StringBuilder(texto.Length);
        foreach (var c in texto)
            if (char.IsAsciiDigit(c))
                sb.Append(c);
        return sb.ToString();
    }

    // ------------------------------------------------------------------ CPF

    public static bool CpfValido(string? entrada)
    {
        var d = SoDigitos(entrada);
        if (d.Length != 11) return false;

        // Sequências iguais passam na conta dos dígitos, mas não são válidas.
        if (d.All(c => c == d[0])) return false;

        return DigitoCpf(d, 9) == d[9] - '0' && DigitoCpf(d, 10) == d[10] - '0';
    }

    private static int DigitoCpf(string d, int ate)
    {
        var soma = 0;
        for (var i = 0; i < ate; i++)
            soma += (d[i] - '0') * (ate + 1 - i);

        var resto = soma * 10 % 11;
        return resto == 10 ? 0 : resto;
    }

    // ----------------------------------------------------------------- CNPJ

    public static bool CnpjValido(string? entrada)
    {
        var d = SoDigitos(entrada);
        if (d.Length != 14) return false;
        if (d.All(c => c == d[0])) return false;

        int[] peso1 = [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
        int[] peso2 = [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];

        return DigitoCnpj(d, peso1) == d[12] - '0'
            && DigitoCnpj(d, peso2) == d[13] - '0';
    }

    private static int DigitoCnpj(string d, int[] pesos)
    {
        var soma = 0;
        for (var i = 0; i < pesos.Length; i++)
            soma += (d[i] - '0') * pesos[i];

        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }

    // ------------------------------------------------------------ formatação

    /// <summary>Aplica a pontuação de CPF ou CNPJ conforme a quantidade de dígitos.</summary>
    public static string FormatarDocumento(string? entrada)
    {
        var d = SoDigitos(entrada);

        return d.Length switch
        {
            11 => $"{d[..3]}.{d[3..6]}.{d[6..9]}-{d[9..]}",
            14 => $"{d[..2]}.{d[2..5]}.{d[5..8]}/{d[8..12]}-{d[12..]}",
            _ => d
        };
    }

    public static bool DocumentoValido(string? entrada, bool juridica)
    {
        var d = SoDigitos(entrada);
        if (d.Length == 0) return true;   // vazio não é erro, é ausência
        return juridica ? CnpjValido(d) : CpfValido(d);
    }

    public static string FormatarTelefone(string? entrada)
    {
        var d = SoDigitos(entrada);

        return d.Length switch
        {
            10 => $"({d[..2]}) {d[2..6]}-{d[6..]}",
            11 => $"({d[..2]}) {d[2..7]}-{d[7..]}",
            _ => d
        };
    }

    public static string FormatarCep(string? entrada)
    {
        var d = SoDigitos(entrada);
        return d.Length == 8 ? $"{d[..5]}-{d[5..]}" : d;
    }
}
