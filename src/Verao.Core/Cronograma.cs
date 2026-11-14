using Verao.Core.Modelos;

namespace Verao.Core;

/// <summary>
/// Calcula quando cada tarefa começa e termina, seguindo a corrente de
/// dependências e o calendário do escritório.
///
/// A conta não é só do plano: ela olha o andamento real. Uma tarefa que
/// passou do fim previsto e ainda não foi concluída empurra tudo que vem
/// depois, dia após dia, até ser concluída. Uma concluída antes do previsto
/// puxa a corrente de volta. É isso que faz o cronograma valer alguma coisa
/// depois da primeira semana de projeto.
///
/// Funções puras: recebem tarefas, calendário e a data de hoje, devolvem
/// datas. Sem banco, sem tela — o que permite testar as regras difíceis.
/// </summary>
public static class Cronograma
{
    public readonly record struct Barra(
        Guid TarefaId,
        DateOnly Inicio,
        DateOnly Fim,
        DateOnly FimEfetivo,
        bool Atrasada)
    {
        /// <summary>Dias corridos ocupados na régua, incluindo fins de semana atravessados.</summary>
        public int DiasCorridos => Fim.DayNumber - Inicio.DayNumber + 1;
    }

    public static Dictionary<Guid, Barra> Calcular(
        IEnumerable<Tarefa> tarefas, CalendarioTrabalho calendario, DateOnly hoje)
    {
        var porId = tarefas.ToDictionary(t => t.Id);
        var barras = new Dictionary<Guid, Barra>();
        var visitando = new HashSet<Guid>();

        foreach (var t in porId.Values)
            Resolver(t.Id);

        return barras;

        Barra Resolver(Guid id)
        {
            if (barras.TryGetValue(id, out var pronta))
                return pronta;

            var tarefa = porId[id];

            // Corrente que volta sobre si mesma: trata como se não houvesse
            // dependência, em vez de girar para sempre. Criar ciclo pela
            // interface é impedido; isto é só a rede de segurança.
            if (!visitando.Add(id))
                return Montar(tarefa, tarefa.Inicio ?? hoje);

            DateOnly inicio;

            if (tarefa.DependeDe is { } anteriorId && porId.ContainsKey(anteriorId))
            {
                // Emenda na anterior, mais a folga escolhida. A folga é o vão
                // aberto ao arrastar o começo da barra.
                inicio = calendario.ProximoDiaUtil(Resolver(anteriorId).FimEfetivo.AddDays(1));

                for (var i = 0; i < Math.Max(0, tarefa.FolgaDias); i++)
                    inicio = calendario.ProximoDiaUtil(inicio.AddDays(1));
            }
            else
            {
                inicio = tarefa.Inicio ?? hoje;
            }

            visitando.Remove(id);

            var barra = Montar(tarefa, inicio);
            barras[id] = barra;
            return barra;
        }

        Barra Montar(Tarefa tarefa, DateOnly inicioBruto)
        {
            var inicio = calendario.ProximoDiaUtil(inicioBruto);
            var fim = calendario.Fim(inicio, tarefa.DuracaoDias);

            DateOnly fimEfetivo;
            bool atrasada;

            if (tarefa.ConcluidaEm is { } concluida)
            {
                // Terminou: vale a data real, mesmo que antes do previsto.
                var real = DateOnly.FromDateTime(concluida);
                fimEfetivo = real < inicio ? inicio : real;
                atrasada = false;
            }
            else if (fim < hoje)
            {
                // Devia ter acabado e não acabou: enquanto não concluir, o fim
                // efetivo é hoje, e a corrente inteira anda junto.
                fimEfetivo = hoje;
                atrasada = true;
            }
            else
            {
                fimEfetivo = fim;
                atrasada = false;
            }

            // A barra desenhada vai até onde a tarefa de fato se estende.
            var fimDesenhado = fimEfetivo > fim ? fimEfetivo : fim;

            return new Barra(tarefa.Id, inicio, fimDesenhado, fimEfetivo, atrasada);
        }
    }

    /// <summary>
    /// Diz se <paramref name="candidataId"/> pode virar a anterior de
    /// <paramref name="tarefaId"/>: nem ela mesma, nem ciclo, nem outro projeto.
    /// </summary>
    public static bool PodeDependerDe(
        IReadOnlyDictionary<Guid, Tarefa> porId, Guid tarefaId, Guid candidataId)
    {
        if (tarefaId == candidataId)
            return false;

        if (!porId.TryGetValue(tarefaId, out var tarefa) ||
            !porId.TryGetValue(candidataId, out var candidata))
            return false;

        if (tarefa.ProjetoId != candidata.ProjetoId)
            return false;

        var atual = candidata.DependeDe;
        var passos = 0;

        while (atual is { } id && passos++ < porId.Count + 1)
        {
            if (id == tarefaId)
                return false;

            atual = porId.TryGetValue(id, out var anterior) ? anterior.DependeDe : null;
        }

        return true;
    }

    public static List<Tarefa> CandidatasA(IEnumerable<Tarefa> tarefas, Guid tarefaId)
    {
        var porId = tarefas.ToDictionary(t => t.Id);
        return porId.Values
            .Where(t => PodeDependerDe(porId, tarefaId, t.Id))
            .OrderBy(t => t.Titulo)
            .ToList();
    }

    /// <summary>
    /// Mesma regra de <see cref="PodeDependerDe(IReadOnlyDictionary{Guid,Tarefa},Guid,Guid)"/>,
    /// para tarefas de um template — sem projeto para comparar, porque a
    /// lista já vem inteira de um modelo só.
    /// </summary>
    public static bool PodeDependerDe(
        IReadOnlyDictionary<Guid, ModeloTarefa> porId, Guid tarefaId, Guid candidataId)
    {
        if (tarefaId == candidataId)
            return false;

        if (!porId.ContainsKey(tarefaId) || !porId.TryGetValue(candidataId, out var candidata))
            return false;

        var atual = candidata.DependeDe;
        var passos = 0;

        while (atual is { } id && passos++ < porId.Count + 1)
        {
            if (id == tarefaId)
                return false;

            atual = porId.TryGetValue(id, out var anterior) ? anterior.DependeDe : null;
        }

        return true;
    }

    public static List<ModeloTarefa> CandidatasA(IEnumerable<ModeloTarefa> tarefas, Guid tarefaId)
    {
        var porId = tarefas.ToDictionary(t => t.Id);
        return porId.Values
            .Where(t => PodeDependerDe(porId, tarefaId, t.Id))
            .OrderBy(t => t.Titulo)
            .ToList();
    }
}
