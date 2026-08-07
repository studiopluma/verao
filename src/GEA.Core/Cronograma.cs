using GEA.Core.Modelos;

namespace GEA.Core;

/// <summary>
/// Calcula quando cada tarefa começa e termina, seguindo a corrente de
/// dependências. Funções puras: recebem a lista de tarefas e devolvem datas,
/// sem tocar em banco nem em tela. É o que permite testar as regras difíceis
/// — corrente longa, ciclo, tarefa sem data — sem abrir o aplicativo.
///
/// As contas são em dias corridos. Ignorar fim de semana e feriado seria mais
/// realista e é uma melhoria natural, mas exigiria um calendário do escritório.
/// </summary>
public static class Cronograma
{
    /// <summary>Datas calculadas de uma tarefa.</summary>
    public readonly record struct Barra(int TarefaId, DateOnly Inicio, DateOnly Fim)
    {
        public int Dias => Fim.DayNumber - Inicio.DayNumber + 1;
    }

    /// <summary>
    /// Calcula as barras de um conjunto de tarefas.
    ///
    /// Uma tarefa que depende de outra começa no dia seguinte ao fim dela,
    /// mesmo que tenha data própria — a corrente manda. Sem dependência, vale
    /// a data escolhida; sem data escolhida, vale <paramref name="hoje"/>.
    /// </summary>
    public static Dictionary<int, Barra> Calcular(IEnumerable<Tarefa> tarefas, DateOnly hoje)
    {
        var porId = tarefas.ToDictionary(t => t.Id);
        var barras = new Dictionary<int, Barra>();
        var visitando = new HashSet<int>();

        foreach (var t in porId.Values)
            Resolver(t.Id);

        return barras;

        Barra Resolver(int id)
        {
            if (barras.TryGetValue(id, out var pronta))
                return pronta;

            var tarefa = porId[id];

            // Se a corrente voltar sobre si mesma, a tarefa é tratada como se
            // não tivesse dependência. Um ciclo não deve travar a tela inteira;
            // quem impede a criação de ciclos é a validação, mais abaixo.
            if (!visitando.Add(id))
                return Sozinha(tarefa);

            var inicio = tarefa.DependeDe is { } anteriorId && porId.ContainsKey(anteriorId)
                ? Resolver(anteriorId).Fim.AddDays(1)
                : tarefa.Inicio ?? hoje;

            visitando.Remove(id);

            var barra = new Barra(id, inicio, inicio.AddDays(Math.Max(1, tarefa.DuracaoDias) - 1));
            barras[id] = barra;
            return barra;
        }

        Barra Sozinha(Tarefa t)
        {
            var inicio = t.Inicio ?? hoje;
            return new Barra(t.Id, inicio, inicio.AddDays(Math.Max(1, t.DuracaoDias) - 1));
        }
    }

    /// <summary>
    /// Diz se <paramref name="candidata"/> pode virar a predecessora de
    /// <paramref name="tarefaId"/>. Barra três coisas: depender de si mesma,
    /// fechar um ciclo e atravessar projetos diferentes.
    /// </summary>
    public static bool PodeDependerDe(
        IReadOnlyDictionary<int, Tarefa> porId, int tarefaId, int candidataId)
    {
        if (tarefaId == candidataId)
            return false;

        if (!porId.TryGetValue(tarefaId, out var tarefa) ||
            !porId.TryGetValue(candidataId, out var candidata))
            return false;

        if (tarefa.ProjetoId != candidata.ProjetoId)
            return false;

        // Subir a corrente a partir da candidata: se ela já depende, direta ou
        // indiretamente, da própria tarefa, o vínculo fecharia um ciclo.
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

    /// <summary>
    /// Tarefas que podem ser escolhidas como anterior de uma dada tarefa.
    /// </summary>
    public static List<Tarefa> CandidatasA(IEnumerable<Tarefa> tarefas, int tarefaId)
    {
        var porId = tarefas.ToDictionary(t => t.Id);
        return porId.Values
            .Where(t => PodeDependerDe(porId, tarefaId, t.Id))
            .OrderBy(t => t.Titulo)
            .ToList();
    }
}
