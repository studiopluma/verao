namespace Verao.Core;

/// <summary>
/// O banco de horas MENSAL de quem é pago por hora: diz quantas das horas de um mês valem como
/// hora EXTRA. Quem decide o que é extra é o mês inteiro, não a semana nem o dia.
///
/// As regras (decisão do dono):
///
///  1. A meta do mês é a soma da meta de cada semana que toca o mês: jornada por dia × dias de
///     trabalho da semana (a conta do Custo Fixo), menos uma jornada por feriado/folga. Cada semana
///     conta só os dias que caem dentro do mês.
///  2. O que se trabalhou no mês é somado inteiro, em qualquer dia, inclusive sábado e domingo.
///     Um dia com menos horas que a jornada, ou um dia útil sem registro, é compensado por outro
///     dia com mais: o mês é que fecha a conta.
///  3. Só no fim do mês as horas ACIMA da meta viram extra. Enquanto o mês está aberto, nada é
///     extra (o Salário paga todas as horas pelo valor normal; o acréscimo entra quando o mês fecha).
///  4. Quem fechou o mês devendo horas não recebe extra, e a dívida NÃO passa para o mês seguinte:
///     o mês seguinte começa do zero.
///
/// Decisões que não estão nas regras e foram tomadas aqui:
///  - Semana sem NENHUM registro não entra na meta (férias, ausência não lançada): senão voltar
///    das férias já começaria devendo uma semana.
///  - A semana em que a pessoa começou só vale a partir do primeiro dia dela; se o escritório
///    começou a contar na mesma semana, vale a partir do início do controle.
///  - As horas extras do mês são atribuídas aos ÚLTIMOS registros do mês, para dizer qual era o
///    valor da hora (presencial ou remoto) em que o acréscimo cai.
///
/// É uma conta pura, sem banco nem tela, para poder ser provada com datas à mão.
/// </summary>
public static class BancoDeHoras
{
    public sealed record Entrada(DateTime Inicio, DateTime Fim, bool Presencial);

    /// <summary>
    /// Um registro dividido: <c>Extra</c> são as horas dele que são extras (só existe em mês já
    /// fechado) e <c>Normal</c> o resto. <c>Normal + Extra</c> é sempre a duração inteira.
    /// </summary>
    public sealed record Parte(Entrada Entrada, double Normal, double Extra);

    /// <summary>
    /// A conta de um mês. <c>FechaEm</c> é o primeiro dia do mês seguinte: o acréscimo das horas
    /// extras só passa a valer a partir dali. <c>Encerrado</c> é verdadeiro quando esse dia já chegou.
    /// </summary>
    public sealed record Mes(int Ano, int Numero, double Meta, double Feitas, double Extras, bool Encerrado, DateOnly FechaEm);

    public sealed record Resultado(IReadOnlyList<Parte> Partes, IReadOnlyList<Mes> Meses);

    /// <summary>O dia em que o mês do registro fecha (o primeiro do mês seguinte).</summary>
    public static DateOnly FechaEm(DateTime inicio) => new DateOnly(inicio.Year, inicio.Month, 1).AddMonths(1);

    private static DateOnly Segunda(DateOnly x) => x.AddDays(-(((int)x.DayOfWeek + 6) % 7));

    /// <param name="hoje">O dia de hoje: define quais meses já fecharam. Os testes passam uma data fixa.</param>
    /// <param name="inicioDoControle">O primeiro dia em que o escritório contou horas (ver as decisões acima).</param>
    /// <param name="folgas">Dias úteis em que o escritório não trabalha (o calendário do Cronograma).</param>
    public static Resultado Processar(double jornadaDia, int diasSemana, IEnumerable<Entrada> entradas, DateOnly hoje,
                                      DateOnly? inicioDoControle = null, IReadOnlyCollection<DateOnly>? folgas = null)
    {
        var lista = entradas.Where(e => e.Fim > e.Inicio).OrderBy(e => e.Inicio).ToList();
        if (lista.Count == 0) return new Resultado([], []);

        var parados = folgas is null ? new HashSet<DateOnly>() : new HashSet<DateOnly>(folgas);
        bool Util(DateOnly d) => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !parados.Contains(d);
        static DateOnly Dia(DateTime t) => DateOnly.FromDateTime(t);

        var primeiro = Dia(lista[0].Inicio);
        var ultimo = Dia(lista[^1].Inicio);
        var piso = inicioDoControle is { } ic && ic <= primeiro && Segunda(ic) == Segunda(primeiro) ? ic : primeiro;
        var semanasComRegistro = lista.Select(e => Segunda(Dia(e.Inicio))).ToHashSet();

        // A meta de cada mês: percorre as semanas que têm registro e entrega cada dia de trabalho ao
        // mês a que ele pertence. Os dias de trabalho de uma semana são os primeiros "diasSemana" dias
        // úteis dela (já descontadas as folgas e o que veio antes do piso).
        var metaDoMes = new Dictionary<(int, int), double>();
        for (var seg = Segunda(piso); seg <= Segunda(ultimo); seg = seg.AddDays(7))
        {
            if (!semanasComRegistro.Contains(seg)) continue;

            var daSemana = 0;
            for (var d = seg < piso ? piso : seg; d <= seg.AddDays(4); d = d.AddDays(1))
            {
                if (!Util(d) || daSemana >= Math.Max(diasSemana, 0)) continue;
                daSemana++;
                metaDoMes[(d.Year, d.Month)] = metaDoMes.GetValueOrDefault((d.Year, d.Month)) + jornadaDia;
            }
        }

        var partes = new List<Parte>();
        var meses = new List<Mes>();

        foreach (var grupo in lista.GroupBy(e => (e.Inicio.Year, e.Inicio.Month)).OrderBy(g => g.Key))
        {
            var (ano, numero) = grupo.Key;
            var meta = metaDoMes.GetValueOrDefault((ano, numero));
            var feitas = grupo.Sum(e => (e.Fim - e.Inicio).TotalHours);
            var fechaEm = FechaEm(grupo.First().Inicio);
            var encerrado = fechaEm <= hoje;
            var extras = encerrado ? Math.Max(feitas - meta, 0) : 0;

            // As extras caem nos últimos registros do mês, de trás para frente.
            var restante = extras;
            var divididas = new List<Parte>();
            foreach (var e in grupo.Reverse())
            {
                var horas = (e.Fim - e.Inicio).TotalHours;
                var extra = Math.Min(horas, restante);
                restante -= extra;
                divididas.Add(new Parte(e, horas - extra, extra));
            }
            divididas.Reverse();
            partes.AddRange(divididas);

            meses.Add(new Mes(ano, numero, meta, feitas, extras, encerrado, fechaEm));
        }

        return new Resultado(partes, meses);
    }
}
