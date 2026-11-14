using System.Globalization;

namespace Verao.Core;

/// <summary>
/// A meta de horas que a PESSOA define para a semana de hoje, na caixa "Horas da semana" da tela
/// Tempo. É um combinado dela consigo mesma e <b>não mexe no Salário nem no banco de horas</b>:
/// só vale para o contador.
///
/// Regras (decisão do dono):
///  1. Vale só para a semana presente. Na segunda seguinte a meta volta à sugerida.
///  2. A sugestão é a jornada do dia × os dias de trabalho da semana (o que o Custo Fixo diz), menos
///     uma jornada por feriado/folga cadastrado.
///  3. Não há teto de hora extra. Mas a meta nunca passa da sugerida MAIS o que a pessoa ficou
///     devendo nas semanas anteriores do mês (sobra de uma semana abate a falta de outra: o banco
///     de horas é mensal).
///
/// Conta pura, sem banco nem tela, para ser provada com datas à mão.
/// </summary>
public static class MetaPessoal
{
    /// <summary>Um período de trabalho já concluído (só importa o dia em que começou e a duração).</summary>
    public sealed record Registro(DateTime Inicio, DateTime Fim);

    public sealed record Limites(double Sugerida, double DevidoNoMes, double Maximo);

    public static DateOnly Segunda(DateOnly dia) => dia.AddDays(-(((int)dia.DayOfWeek + 6) % 7));

    private static bool Util(DateOnly dia, ISet<DateOnly> folgas) =>
        dia.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !folgas.Contains(dia);

    /// <summary>Quantos dias úteis (sem fim de semana nem folga) há de <paramref name="de"/> a <paramref name="ate"/>.</summary>
    public static int DiasUteis(DateOnly de, DateOnly ate, IReadOnlyCollection<DateOnly>? folgas = null)
    {
        var parados = folgas is null ? new HashSet<DateOnly>() : new HashSet<DateOnly>(folgas);
        var n = 0;
        for (var d = de; d <= ate; d = d.AddDays(1))
            if (Util(d, parados)) n++;
        return n;
    }

    /// <summary>
    /// A meta que o Verão sugere para a semana de <paramref name="hoje"/>. Se o escritório começou a contar
    /// no meio dela, só entram os dias dali em diante (a primeira semana é curta de verdade).
    /// </summary>
    public static double Sugerida(double jornadaDia, int diasPorSemana, DateOnly hoje,
                                  IReadOnlyCollection<DateOnly>? folgas = null, DateOnly? inicioDoControle = null)
    {
        var segunda = Segunda(hoje);
        var de = inicioDoControle is { } ic && ic > segunda && ic <= segunda.AddDays(6) ? ic : segunda;
        var uteis = DiasUteis(de, segunda.AddDays(4), folgas);
        return jornadaDia * Math.Min(Math.Max(diasPorSemana, 0), uteis);
    }

    /// <summary>
    /// O que a pessoa deve nas semanas ANTERIORES do mês de <paramref name="hoje"/>: a meta dessas semanas
    /// menos o que ela fez nelas, nunca abaixo de zero. Cada semana conta só os dias que caem no mês; semana
    /// sem nenhum registro não cria dívida (férias, ausência não lançada); e a semana em que a pessoa
    /// começou só vale a partir do primeiro dia dela.
    /// </summary>
    public static double DevidoNoMes(double jornadaDia, int diasPorSemana, IEnumerable<Registro> registros, DateOnly hoje,
                                     IReadOnlyCollection<DateOnly>? folgas = null, DateOnly? inicioDoControle = null)
    {
        var lista = registros.Where(r => r.Fim > r.Inicio).ToList();
        if (lista.Count == 0) return 0;

        var segundaDeHoje = Segunda(hoje);
        var inicioDoMes = new DateOnly(hoje.Year, hoje.Month, 1);
        if (segundaDeHoje <= inicioDoMes) return 0;   // a semana de hoje já abre o mês: não há semana anterior nele

        var primeiro = lista.Min(r => DateOnly.FromDateTime(r.Inicio));
        var piso = inicioDoMes;
        if (inicioDoControle is { } ic && ic > piso) piso = ic;
        if (primeiro > piso) piso = primeiro;

        var parados = folgas is null ? new HashSet<DateOnly>() : new HashSet<DateOnly>(folgas);
        double meta = 0, feito = 0;

        for (var segunda = Segunda(piso); segunda < segundaDeHoje; segunda = segunda.AddDays(7))
        {
            var de = segunda < piso ? piso : segunda;
            var ate = segunda.AddDays(6);

            var doPeriodo = lista.Where(r =>
            {
                var dia = DateOnly.FromDateTime(r.Inicio);
                return dia >= de && dia <= ate;
            }).ToList();
            if (doPeriodo.Count == 0) continue;

            var uteis = 0;
            for (var d = de; d <= segunda.AddDays(4); d = d.AddDays(1))
                if (Util(d, parados)) uteis++;

            meta += jornadaDia * Math.Min(Math.Max(diasPorSemana, 0), uteis);
            feito += doPeriodo.Sum(r => (r.Fim - r.Inicio).TotalHours);
        }

        return Math.Max(meta - feito, 0);
    }

    public static Limites CalcularLimites(double jornadaDia, int diasPorSemana, IEnumerable<Registro> registros, DateOnly hoje,
                                          IReadOnlyCollection<DateOnly>? folgas = null, DateOnly? inicioDoControle = null)
    {
        var sugerida = Sugerida(jornadaDia, diasPorSemana, hoje, folgas, inicioDoControle);
        var devido = DevidoNoMes(jornadaDia, diasPorSemana, registros, hoje, folgas, inicioDoControle);
        return new Limites(sugerida, devido, sugerida + devido);
    }

    /// <summary>A meta que vale agora: a da pessoa (se for desta semana), dentro do máximo; senão a sugerida.</summary>
    public static double Efetiva(double? daPessoa, Limites limites) =>
        daPessoa is { } v ? Math.Clamp(v, 0, limites.Maximo) : limites.Sugerida;

    // ------------------------------------------------------------- o que se guarda

    /// <summary>"2026-11-16|36,5": a segunda-feira da semana e as horas. Só vale se a segunda for a de hoje.</summary>
    public static string Guardar(DateOnly segunda, double horas) =>
        $"{segunda:yyyy-MM-dd}|{horas.ToString("0.##", CultureInfo.InvariantCulture)}";

    public static double? LerGuardado(string? texto, DateOnly hoje)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var partes = texto.Split('|');
        if (partes.Length != 2 || !DateOnly.TryParseExact(partes[0], "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                                          DateTimeStyles.None, out var segunda)) return null;
        if (segunda != Segunda(hoje)) return null;   // meta de outra semana não vale mais
        return double.TryParse(partes[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var h) && h >= 0 ? h : null;
    }

    // ------------------------------------------------------------- o que a pessoa digita

    /// <summary>"36", "36,5", "36.5", "36:30" e "36h30" viram horas. Vazio, negativo ou lixo viram nulo.</summary>
    public static double? Ler(string? digitado)
    {
        if (string.IsNullOrWhiteSpace(digitado)) return null;
        var t = digitado.Trim().ToLowerInvariant().Replace(" ", "");

        foreach (var sep in new[] { ':', 'h' })
        {
            var i = t.IndexOf(sep);
            if (i < 0) continue;
            var h = t[..i];
            var m = t[(i + 1)..].TrimEnd('m');
            if (!int.TryParse(h, NumberStyles.None, CultureInfo.InvariantCulture, out var horas)) return null;
            var minutos = 0;
            if (m.Length > 0 && (!int.TryParse(m, NumberStyles.None, CultureInfo.InvariantCulture, out minutos) || minutos > 59))
                return null;
            return horas + minutos / 60.0;
        }

        t = t.Replace(',', '.');
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v >= 0 ? v : null;
    }
}
