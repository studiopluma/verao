namespace Verao.Core;

/// <summary>
/// Sabe quais dias o escritório trabalha. Sábado e domingo nunca contam;
/// além deles, qualquer data pode ser marcada como folga — feriado, ponte,
/// recesso, o que for.
/// </summary>
public sealed class CalendarioTrabalho
{
    private readonly HashSet<DateOnly> _folgas;

    public CalendarioTrabalho(IEnumerable<DateOnly>? folgas = null) =>
        _folgas = folgas is null ? [] : [.. folgas];

    public IReadOnlyCollection<DateOnly> Folgas => _folgas;

    public bool EhFolgaMarcada(DateOnly dia) => _folgas.Contains(dia);

    public bool EhFimDeSemana(DateOnly dia) =>
        dia.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    public bool EhDiaUtil(DateOnly dia) => !EhFimDeSemana(dia) && !_folgas.Contains(dia);

    /// <summary>O próprio dia, se for útil; senão o próximo que for.</summary>
    public DateOnly ProximoDiaUtil(DateOnly dia)
    {
        // O limite existe só para não girar para sempre caso alguém marque um
        // ano inteiro como folga.
        for (var i = 0; i < 3650; i++)
        {
            if (EhDiaUtil(dia)) return dia;
            dia = dia.AddDays(1);
        }
        return dia;
    }

    /// <summary>
    /// Data em que termina algo que começa em <paramref name="inicio"/> e dura
    /// <paramref name="diasUteis"/> dias de trabalho. O primeiro dia conta.
    /// </summary>
    public DateOnly Fim(DateOnly inicio, int diasUteis)
    {
        var dia = ProximoDiaUtil(inicio);

        for (var i = 1; i < Math.Max(1, diasUteis); i++)
            dia = ProximoDiaUtil(dia.AddDays(1));

        return dia;
    }

    /// <summary>Quantos dias úteis existem entre duas datas, incluindo as pontas.</summary>
    public int ContarDiasUteis(DateOnly de, DateOnly ate)
    {
        if (ate < de) return 0;

        var total = 0;
        for (var d = de; d <= ate; d = d.AddDays(1))
            if (EhDiaUtil(d)) total++;

        return total;
    }
}
