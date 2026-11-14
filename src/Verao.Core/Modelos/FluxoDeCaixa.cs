namespace Verao.Core.Modelos;

/// <summary>
/// Um dia do gráfico de fluxo de caixa: o que entrou, o que saiu, e quanto o
/// caixa tinha acumulado ao fim dele. O acumulado carrega o que sobrou dos
/// períodos anteriores — o saldo de agosto é o ponto de partida de setembro —,
/// e não recomeça do zero a cada recorte.
///
/// Tem duas contas lado a lado. A <b>realizada</b> (<see cref="Entradas"/>,
/// <see cref="Saidas"/>, <see cref="SaldoAcumulado"/>) é só o que já aconteceu.
/// A <b>prevista</b> (<see cref="EntradasPrevistas"/>, <see cref="SaidasPrevistas"/>)
/// é o que se espera que aconteça, e <see cref="SaldoProjetado"/> é o acumulado
/// com as duas somadas: o caixa se tudo o que está previsto acontecer.
///
/// Os campos "Destaque" são a parte do dia que combina com a busca. Sem busca,
/// é tudo: iguais ao total.
/// </summary>
public readonly record struct DiaDeCaixa(
    DateTime Dia,
    double Entradas, double Saidas, double SaldoAcumulado,
    double EntradasDestaque, double SaidasDestaque,
    double EntradasPrevistas, double SaidasPrevistas, double SaldoProjetado,
    double EntradasPrevistasDestaque, double SaidasPrevistasDestaque)
{
    public bool TemPrevisto => EntradasPrevistas > 0 || SaidasPrevistas > 0;
}

/// <summary>Um lançamento, como o gráfico precisa enxergá-lo.</summary>
public readonly record struct ItemDeCaixa(
    DateTime? Data, bool Saida, double Valor, bool Previsto, bool Destaque);

public static class FluxoDeCaixa
{
    /// <summary>
    /// Mais que isto vira gráfico de barras de um pixel: o que apareceria é uma
    /// data digitada com o ano errado (1926 em vez de 2026), não um período.
    /// </summary>
    private const int MaximoDeDias = 1500;

    /// <summary>
    /// Soma por dia, de <paramref name="de"/> a <paramref name="ate"/>, os dois
    /// inclusive. Dia sem lançamento entra com zero — é o que faz o gráfico
    /// mostrar o intervalo como ele é, em vez de só os dias em que houve
    /// movimento. Lançamento sem data não tem onde cair e fica de fora.
    ///
    /// O gráfico mostra sempre o período inteiro, mesmo com uma busca na tela:
    /// o que a busca muda é só quanto de cada dia fica em destaque.
    ///
    /// <paramref name="saldoInicial"/> é o que o caixa tinha antes do primeiro
    /// dia: tudo o que entrou menos tudo o que saiu em datas anteriores.
    /// <paramref name="saldoInicialProjetado"/> é o mesmo, mas contando também o
    /// que estava previsto para antes do período e ainda não aconteceu.
    /// </summary>
    public static List<DiaDeCaixa> PorDia(
        IEnumerable<ItemDeCaixa> itens, DateTime de, DateTime ate,
        double saldoInicial = 0, double saldoInicialProjetado = 0)
    {
        de = de.Date;
        ate = ate.Date;
        if (ate < de) (de, ate) = (ate, de);
        if ((ate - de).Days > MaximoDeDias) ate = de.AddDays(MaximoDeDias);

        // Quatro baldes por dia: (realizado ou previsto) x (total ou destaque),
        // separados em entrada e saída.
        var entradas = new Dictionary<DateTime, double>();
        var saidas = new Dictionary<DateTime, double>();
        var entradasPrevistas = new Dictionary<DateTime, double>();
        var saidasPrevistas = new Dictionary<DateTime, double>();
        var entradasDestaque = new Dictionary<DateTime, double>();
        var saidasDestaque = new Dictionary<DateTime, double>();
        var entradasPrevistasDestaque = new Dictionary<DateTime, double>();
        var saidasPrevistasDestaque = new Dictionary<DateTime, double>();

        foreach (var item in itens)
        {
            if (item.Data is not { } quando) continue;

            var dia = quando.Date;
            if (dia < de || dia > ate) continue;

            var total = item.Previsto
                ? (item.Saida ? saidasPrevistas : entradasPrevistas)
                : (item.Saida ? saidas : entradas);
            total[dia] = total.GetValueOrDefault(dia) + item.Valor;

            if (!item.Destaque) continue;
            var parte = item.Previsto
                ? (item.Saida ? saidasPrevistasDestaque : entradasPrevistasDestaque)
                : (item.Saida ? saidasDestaque : entradasDestaque);
            parte[dia] = parte.GetValueOrDefault(dia) + item.Valor;
        }

        var dias = new List<DiaDeCaixa>();
        var saldo = saldoInicial;
        var projetado = saldoInicialProjetado;

        for (var dia = de; dia <= ate; dia = dia.AddDays(1))
        {
            var e = entradas.GetValueOrDefault(dia);
            var s = saidas.GetValueOrDefault(dia);
            var ep = entradasPrevistas.GetValueOrDefault(dia);
            var sp = saidasPrevistas.GetValueOrDefault(dia);

            saldo += e - s;
            projetado += e - s + ep - sp;

            dias.Add(new DiaDeCaixa(dia, e, s, saldo,
                entradasDestaque.GetValueOrDefault(dia), saidasDestaque.GetValueOrDefault(dia),
                ep, sp, projetado,
                entradasPrevistasDestaque.GetValueOrDefault(dia), saidasPrevistasDestaque.GetValueOrDefault(dia)));
        }

        return dias;
    }
}
