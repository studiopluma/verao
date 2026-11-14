using System.Globalization;

namespace Verao.Core.Geracao;

/// <summary>
/// Número, dinheiro e data por extenso, em português do Brasil — o que um
/// contrato escreve entre parênteses ao lado do valor ("R$ 1.500,00 (mil e
/// quinhentos reais)"). É pura: sem tela, sem banco, e provada caso a caso.
/// </summary>
public static class Extenso
{
    private static readonly string[] Unidades =
    [
        "zero", "um", "dois", "três", "quatro", "cinco", "seis", "sete", "oito", "nove", "dez",
        "onze", "doze", "treze", "quatorze", "quinze", "dezesseis", "dezessete", "dezoito", "dezenove"
    ];

    private static readonly string[] Dezenas =
        ["", "", "vinte", "trinta", "quarenta", "cinquenta", "sessenta", "setenta", "oitenta", "noventa"];

    private static readonly string[] Centenas =
        ["", "cento", "duzentos", "trezentos", "quatrocentos", "quinhentos", "seiscentos", "setecentos", "oitocentos", "novecentos"];

    private static readonly string[] Meses =
        ["janeiro", "fevereiro", "março", "abril", "maio", "junho",
         "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];

    /// <summary>De 0 a 999: "cento e vinte e três".</summary>
    private static string Ate999(int n)
    {
        if (n == 0) return "";
        if (n == 100) return "cem";

        var partes = new List<string>();
        if (n >= 100) partes.Add(Centenas[n / 100]);

        var resto = n % 100;
        if (resto > 0)
        {
            if (resto < 20) partes.Add(Unidades[resto]);
            else
            {
                partes.Add(Dezenas[resto / 10]);
                if (resto % 10 > 0) partes.Add(Unidades[resto % 10]);
            }
        }
        return string.Join(" e ", partes);
    }

    /// <summary>
    /// Um número inteiro, de 0 a 999.999.999.999: "mil e quinhentos", "dois
    /// milhões e trezentos mil". O "e" entra antes da última parte só quando
    /// ela é menor que cem ou uma centena redonda — "mil e um", "mil e cem",
    /// mas "mil duzentos e trinta e quatro".
    /// </summary>
    public static string Numero(long n)
    {
        if (n < 0) return "menos " + Numero(-n);
        if (n == 0) return "zero";
        if (n > 999_999_999_999) throw new ArgumentOutOfRangeException(nameof(n), "Grande demais para escrever por extenso.");

        var bilhoes = (int)(n / 1_000_000_000);
        var milhoes = (int)(n / 1_000_000 % 1000);
        var milhares = (int)(n / 1000 % 1000);
        var unidades = (int)(n % 1000);

        var grupos = new List<(string Texto, int Valor)>();
        if (bilhoes > 0) grupos.Add((bilhoes == 1 ? "um bilhão" : $"{Ate999(bilhoes)} bilhões", bilhoes));
        if (milhoes > 0) grupos.Add((milhoes == 1 ? "um milhão" : $"{Ate999(milhoes)} milhões", milhoes));
        if (milhares > 0) grupos.Add((milhares == 1 ? "mil" : $"{Ate999(milhares)} mil", milhares));
        if (unidades > 0) grupos.Add((Ate999(unidades), unidades));

        var texto = grupos[0].Texto;
        for (var i = 1; i < grupos.Count; i++)
        {
            // "e" só antes do último grupo, e só se ele for pequeno ou redondo;
            // entre grupos grandes, uma vírgula (dois milhões, trezentos mil).
            var ultimo = i == grupos.Count - 1;
            var v = grupos[i].Valor;
            var ligacao = ultimo && (v < 100 || v % 100 == 0) ? " e " : ultimo ? " " : ", ";
            texto += ligacao + grupos[i].Texto;
        }
        return texto;
    }

    /// <summary>
    /// Reais e centavos: "mil e quinhentos reais", "um real e cinquenta
    /// centavos", "cinquenta centavos". Milhão redondo leva "de reais".
    /// </summary>
    public static string Moeda(decimal valor)
    {
        valor = Math.Round(Math.Abs(valor), 2, MidpointRounding.AwayFromZero);
        var reais = (long)decimal.Truncate(valor);
        var centavos = (int)((valor - reais) * 100);

        var partes = new List<string>();

        if (reais > 0 || centavos == 0)
        {
            var de = reais >= 1_000_000 && reais % 1_000_000 == 0 ? " de" : "";
            partes.Add(reais == 1 ? "um real" : $"{Numero(reais)}{de} reais");
        }

        if (centavos > 0)
            partes.Add(centavos == 1 ? "um centavo" : $"{Numero(centavos)} centavos");

        return string.Join(" e ", partes);
    }

    /// <summary>"11 de outubro de 2026". O primeiro dia do mês é "1º".</summary>
    public static string Data(DateOnly data) =>
        $"{(data.Day == 1 ? "1º" : data.Day.ToString(CultureInfo.InvariantCulture))} de {Meses[data.Month - 1]} de {data.Year}";

    public static string Data(DateTime data) => Data(DateOnly.FromDateTime(data));

    /// <summary>
    /// Lê um valor em reais como a pessoa digita: "1500", "1.500,50", "R$ 1.500,50".
    /// Falso para o que não dá para entender — o campo não aceita o erro em silêncio.
    /// </summary>
    public static bool TentarLerMoeda(string? texto, out decimal valor)
    {
        valor = 0;
        var t = (texto ?? "").Replace("R$", "", StringComparison.OrdinalIgnoreCase).Trim();
        if (t.Length == 0) return false;

        // Com vírgula, o ponto é separador de milhar ("1.234,56"). Sem vírgula,
        // o ponto é decimal ("1234.56") — a menos que pareça milhar ("1.234").
        if (t.Contains(','))
            t = t.Replace(".", "").Replace(",", ".");
        else if (System.Text.RegularExpressions.Regex.IsMatch(t, @"^\d{1,3}(\.\d{3})+$"))
            t = t.Replace(".", "");

        return decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out valor) && valor >= 0;
    }

    /// <summary>"R$ 1.500,00" — o valor formatado como se escreve num documento.</summary>
    public static string MoedaEmNumeros(decimal valor) =>
        "R$ " + valor.ToString("N2", CultureInfo.GetCultureInfo("pt-BR"));
}
