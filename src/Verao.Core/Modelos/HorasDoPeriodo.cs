namespace Verao.Core.Modelos;

/// <summary>Quanto de um dia coube a um projeto — um pedaço da barra empilhada.</summary>
public readonly record struct ParteDoDia(string Nome, int Cor, double Horas);

/// <summary>
/// Um dia do gráfico de horas: quanto se trabalhou nele. Na visão de todos a
/// barra vem dividida por projeto (<see cref="Partes"/>); na visão de uma
/// pessoa só, <see cref="Partes"/> fica vazia e a barra é de uma cor só.
/// </summary>
public readonly record struct DiaDeHoras(DateTime Dia, double Horas, IReadOnlyList<ParteDoDia> Partes);

/// <summary>
/// As horas de UMA pessoa em cada dia do período, para a linha dela no gráfico
/// comparativo. <see cref="Horas"/> tem um valor por dia, na mesma ordem dos
/// dias do gráfico — inclusive os zeros, para a linha mostrar o dia parado em
/// vez de pular por cima dele.
/// </summary>
public sealed record LinhaDePessoa(string Nome, int Cor, IReadOnlyList<double> Horas)
{
    public double Total => Horas.Sum();
}

public static class HorasDoPeriodo
{
    /// <summary>O mesmo teto do fluxo de caixa: mais que isto é data digitada errada.</summary>
    private const int MaximoDeDias = 1500;

    private static (DateTime De, DateTime Ate)? Limites(DateTime de, DateTime ate)
    {
        de = de.Date;
        ate = ate.Date;
        if (ate < de) (de, ate) = (ate, de);
        return (ate - de).TotalDays > MaximoDeDias ? null : (de, ate);
    }

    /// <summary>
    /// Soma por dia, de <paramref name="de"/> a <paramref name="ate"/>, os dois
    /// inclusive. Dia sem hora entra com zero — é o que faz o gráfico mostrar o
    /// intervalo como ele é, e não só os dias em que houve trabalho. O registro
    /// pertence ao dia em que ele COMEÇOU, como na lista: quem começa às 22h e
    /// para às 2h trabalhou naquela noite, não "meio dia em cada dia".
    /// </summary>
    public static List<DiaDeHoras> PorDia(
        IEnumerable<(DateTime Inicio, TimeSpan Duracao)> registros, DateTime de, DateTime ate) =>
        PorDiaEProjeto(registros.Select(r => (r.Inicio, r.Duracao, Guid.Empty, "", 0)), de, ate, partes: false);

    /// <summary>
    /// O mesmo, com cada dia dividido por projeto: a barra empilhada da visão
    /// de todos. As partes saem da maior para a menor, e a mais pesada fica na
    /// base da barra.
    /// </summary>
    public static List<DiaDeHoras> PorDiaEProjeto(
        IEnumerable<(DateTime Inicio, TimeSpan Duracao, Guid ProjetoId, string Nome, int Cor)> registros,
        DateTime de, DateTime ate, bool partes = true)
    {
        if (Limites(de, ate) is not var (inicio, fim)) return [];

        var porDia = new Dictionary<DateTime, Dictionary<Guid, (string Nome, int Cor, double Horas)>>();
        foreach (var (comeco, duracao, projeto, nome, cor) in registros)
        {
            var dia = comeco.Date;
            if (dia < inicio || dia > fim || duracao <= TimeSpan.Zero) continue;

            if (!porDia.TryGetValue(dia, out var projetos))
                porDia[dia] = projetos = [];

            projetos[projeto] = projetos.TryGetValue(projeto, out var atual)
                ? (atual.Nome, atual.Cor, atual.Horas + duracao.TotalHours)
                : (nome, cor, duracao.TotalHours);
        }

        var lista = new List<DiaDeHoras>();
        for (var dia = inicio; dia <= fim; dia = dia.AddDays(1))
        {
            if (!porDia.TryGetValue(dia, out var projetos))
            {
                lista.Add(new DiaDeHoras(dia, 0, []));
                continue;
            }

            var fatias = partes
                ? (IReadOnlyList<ParteDoDia>)[.. projetos.Values
                    .OrderByDescending(p => p.Horas).ThenBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase)
                    .Select(p => new ParteDoDia(p.Nome, p.Cor, p.Horas))]
                : [];
            lista.Add(new DiaDeHoras(dia, projetos.Values.Sum(p => p.Horas), fatias));
        }
        return lista;
    }

    /// <summary>
    /// Uma linha por pessoa, com o que ela trabalhou em cada dia: o gráfico
    /// comparativo da visão de todos. Quem mais trabalhou no período vem
    /// primeiro, e quem não trabalhou nada fica de fora — uma linha reta no
    /// zero só polui.
    /// </summary>
    public static List<LinhaDePessoa> PorPessoa(
        IEnumerable<(DateTime Inicio, TimeSpan Duracao, Guid UsuarioId, string Nome, int Cor)> registros,
        DateTime de, DateTime ate)
    {
        if (Limites(de, ate) is not var (inicio, fim)) return [];

        var dias = (int)(fim - inicio).TotalDays + 1;
        var porPessoa = new Dictionary<Guid, (string Nome, int Cor, double[] Horas)>();

        foreach (var (comeco, duracao, usuario, nome, cor) in registros)
        {
            var dia = comeco.Date;
            if (dia < inicio || dia > fim || duracao <= TimeSpan.Zero) continue;

            if (!porPessoa.TryGetValue(usuario, out var pessoa))
                porPessoa[usuario] = pessoa = (nome, cor, new double[dias]);

            pessoa.Horas[(int)(dia - inicio).TotalDays] += duracao.TotalHours;
        }

        return [.. porPessoa.Values
            .Select(p => new LinhaDePessoa(p.Nome, p.Cor, p.Horas))
            .Where(l => l.Total > 0)
            .OrderByDescending(l => l.Total)];
    }

    // ------------------------------------------------------------ hora a hora

    /// <summary>
    /// A faixa de horas do dia que o gráfico hora a hora mostra: a do expediente
    /// (8h às 17h, no mínimo) ampliada para caber quem começou mais cedo ou
    /// terminou mais tarde. Um gráfico de 24 barras com 14 vazias esconderia o
    /// que importa.
    /// </summary>
    public static (int Primeira, int Ultima) Faixa(
        IEnumerable<(DateTime Inicio, TimeSpan Duracao)> registros, DateTime dia)
    {
        dia = dia.Date;
        int primeira = 8, ultima = 17;

        foreach (var (inicio, duracao) in registros)
        {
            var (a, b) = Recortar(inicio, duracao, dia);
            if (b <= a) continue;

            primeira = Math.Min(primeira, a.Hour);
            // O fim exatamente numa hora cheia (10:00) não toca a hora 10.
            ultima = Math.Max(ultima, (b - TimeSpan.FromTicks(1)).Hour);
        }
        return (primeira, ultima);
    }

    /// <summary>A parte de um registro que cai dentro do dia (um que atravessa a meia-noite é cortado nela).</summary>
    private static (DateTime Inicio, DateTime Fim) Recortar(DateTime inicio, TimeSpan duracao, DateTime dia)
    {
        var fim = inicio + duracao;
        var a = inicio < dia ? dia : inicio;
        var b = fim > dia.AddDays(1) ? dia.AddDays(1) : fim;
        return (a, b);
    }

    /// <summary>
    /// Um dia inteiro, hora a hora: cada barra é uma hora do relógio (9h = das 9
    /// às 10). Um registro das 9:30 às 11:15 vale 0,5 h na hora 9, 1 h na 10 e
    /// 0,25 h na 11 — o tempo fica onde foi gasto, e não todo na hora em que
    /// começou. O mesmo formato de <see cref="DiaDeHoras"/>, com a hora em
    /// <c>Dia</c>.
    /// </summary>
    public static List<DiaDeHoras> PorHora(
        IEnumerable<(DateTime Inicio, TimeSpan Duracao, Guid ProjetoId, string Nome, int Cor)> registros,
        DateTime dia, int primeira, int ultima, bool partes = true)
    {
        dia = dia.Date;
        var horas = ultima - primeira + 1;
        var porHora = new Dictionary<Guid, (string Nome, int Cor, double[] Horas)>[horas];
        for (var i = 0; i < horas; i++) porHora[i] = [];

        foreach (var (inicio, duracao, projeto, nome, cor) in registros)
        {
            var (a, b) = Recortar(inicio, duracao, dia);
            if (b <= a) continue;

            for (var h = a.Hour; h <= (b - TimeSpan.FromTicks(1)).Hour; h++)
            {
                if (h < primeira || h > ultima) continue;

                var comeco = dia.AddHours(h);
                var parte = (Min(b, comeco.AddHours(1)) - Max(a, comeco)).TotalHours;
                if (parte <= 0) continue;

                var slot = porHora[h - primeira];
                slot[projeto] = slot.TryGetValue(projeto, out var atual)
                    ? (atual.Nome, atual.Cor, [atual.Horas[0] + parte])
                    : (nome, cor, [parte]);
            }
        }

        var lista = new List<DiaDeHoras>();
        for (var i = 0; i < horas; i++)
        {
            var slot = porHora[i];
            var fatias = partes
                ? (IReadOnlyList<ParteDoDia>)[.. slot.Values
                    .OrderByDescending(p => p.Horas[0]).ThenBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase)
                    .Select(p => new ParteDoDia(p.Nome, p.Cor, p.Horas[0]))]
                : [];
            lista.Add(new DiaDeHoras(dia.AddHours(primeira + i), slot.Values.Sum(p => p.Horas[0]), fatias));
        }
        return lista;
    }

    /// <summary>Uma linha por pessoa, hora a hora, na mesma faixa de <see cref="PorHora"/>.</summary>
    public static List<LinhaDePessoa> PorPessoaPorHora(
        IEnumerable<(DateTime Inicio, TimeSpan Duracao, Guid UsuarioId, string Nome, int Cor)> registros,
        DateTime dia, int primeira, int ultima)
    {
        dia = dia.Date;
        var horas = ultima - primeira + 1;
        var porPessoa = new Dictionary<Guid, (string Nome, int Cor, double[] Horas)>();

        foreach (var (inicio, duracao, usuario, nome, cor) in registros)
        {
            var (a, b) = Recortar(inicio, duracao, dia);
            if (b <= a) continue;

            if (!porPessoa.TryGetValue(usuario, out var pessoa))
                porPessoa[usuario] = pessoa = (nome, cor, new double[horas]);

            for (var h = a.Hour; h <= (b - TimeSpan.FromTicks(1)).Hour; h++)
            {
                if (h < primeira || h > ultima) continue;
                var comeco = dia.AddHours(h);
                pessoa.Horas[h - primeira] += Math.Max(0, (Min(b, comeco.AddHours(1)) - Max(a, comeco)).TotalHours);
            }
        }

        return [.. porPessoa.Values
            .Select(p => new LinhaDePessoa(p.Nome, p.Cor, p.Horas))
            .Where(l => l.Total > 0)
            .OrderByDescending(l => l.Total)];
    }

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

    /// <summary>
    /// Divide as horas do recorte entre as tarefas, da que mais tomou tempo
    /// para a que menos. As que passam de <paramref name="maximo"/> viram uma
    /// fatia só, "Outras tarefas", em cinza: a pizza tem vinte cores, e a
    /// vigésima primeira fatia repetiria uma cor e levaria a pessoa a achar que
    /// são a mesma tarefa.
    ///
    /// A fatia reaproveita <see cref="FatiaDeCategoria"/> — a mesma que a pizza
    /// do Financeiro desenha —, com <c>Valor</c> em horas.
    /// </summary>
    public static List<FatiaDeCategoria> PorTarefa(
        IEnumerable<(Guid TarefaId, string Nome, int Cor, double Horas)> registros,
        int maximo = CoresDoAplicativo.Quantidade)
    {
        var grupos = registros
            .Where(r => r.Horas > 0)
            .GroupBy(r => r.TarefaId)
            .Select(g => (Nome: g.First().Nome, Cor: g.First().Cor, Horas: g.Sum(x => x.Horas)))
            .OrderByDescending(g => g.Horas)
            .ToList();

        var total = grupos.Sum(g => g.Horas);
        if (total <= 0) return [];

        var fatias = grupos.Take(maximo)
            .Select(g => new FatiaDeCategoria(g.Nome, g.Cor, g.Horas, g.Horas / total))
            .ToList();

        var resto = grupos.Skip(maximo).Sum(g => g.Horas);
        if (resto > 0)
            fatias.Add(new FatiaDeCategoria("Outras tarefas", 0, resto, resto / total));

        return fatias;
    }
}
