using CommunityToolkit.Mvvm.ComponentModel;
using Verao.Core;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>
/// O cronograma de um template, que é uma simulação: "se este template
/// começasse hoje, terminaria quando?".
///
/// Antes esta tela era um desenho pobre, sem datas, sem régua e sem setas, com
/// uma conta própria que media as barras em dias corridos enquanto o cálculo
/// pulava fim de semana — uma tarefa de cinco dias atravessando um sábado saía
/// com sete unidades de largura. Agora é o mesmo <see cref="GanttViewModel"/>
/// do cronograma de verdade, com o calendário de verdade do escritório.
///
/// O que muda é onde cada gesto vai parar: aqui não existe data marcada, porque
/// <see cref="ModeloTarefa"/> não tem coluna de início — e nem deve ter. Arrastar
/// uma tarefa solta grava <c>folga_dias</c>, lido como "dias úteis depois do
/// começo do template".
/// </summary>
public partial class CronogramaDoModeloViewModel : GanttViewModel
{
    private readonly Repositorio _repo;
    private readonly Action<Guid> _aoEditar;
    private readonly Action _aoMudar;

    public CronogramaDoModeloViewModel(Repositorio repo, Action<Guid> aoEditar, Action aoMudar)
    {
        _repo = repo;
        _aoEditar = aoEditar;
        _aoMudar = aoMudar;
    }

    /// <summary>Qual template está sendo simulado. Sem ele não há o que desenhar.</summary>
    public Guid? ModeloId { get; set; }

    /// <summary>
    /// O dia em que a simulação começa. Um template não tem começo; este é
    /// emprestado de hoje só para as barras terem onde cair.
    /// </summary>
    public DateOnly Referencia { get; private set; } = DateOnly.FromDateTime(DateTime.Today);

    [ObservableProperty]
    public partial string Resumo { get; set; } = "";

    /// <summary>
    /// A folga do escritório é do escritório inteiro. Mexer nela de dentro de um
    /// template surpreenderia quem só queria simular um prazo.
    /// </summary>
    public override bool PodeMarcarDiaSemTrabalho => false;

    public override void AlternarDiaSemTrabalho(DiaViewModel dia) { }

    // ------------------------------------------------------------------ desenho

    public override void Carregar()
    {
        Barras.Clear();
        Ligacoes.Clear();
        Dias.Clear();
        Semanas.Clear();

        var (tarefas, calculo, calendario) = Simular();

        Total = tarefas.Count;

        if (tarefas.Count == 0)
        {
            LarguraTotal = 0;
            AlturaTotal = 0;
            Resumo = "";
            return;
        }

        var primeiro = tarefas.Min(t => calculo[t.Id].Inicio);
        var ultimo = tarefas.Max(t => calculo[t.Id].Fim);

        var origem = primeiro.AddDays(-2);
        var fim = ultimo.AddDays(3);

        MontarRegua(origem, fim, calendario, DateOnly.FromDateTime(DateTime.Today), tarefas.Count);

        var linha = 0;

        foreach (var t in tarefas)
        {
            var b = calculo[t.Id];

            Barras.Add(new BarraViewModel
            {
                Id = t.Id,
                Titulo = t.Titulo,
                // A etapa ocupa o lugar do código do projeto: é o que agrupa as
                // tarefas na lista, e é o que ajuda a se achar entre as barras.
                ProjetoCodigo = t.Etapa,
                Responsavel = "",
                Inicio = b.Inicio,
                Fim = b.Fim,
                DiasUteis = calendario.ContarDiasUteis(b.Inicio, b.Fim),
                X = (b.Inicio.DayNumber - origem.DayNumber) * LarguraDia,
                Largura = b.DiasCorridos * LarguraDia,
                LarguraDoGrafico = LarguraTotal,
                Y = linha * AlturaLinha,
                Concluida = false,
                Atrasada = false,
                Progresso = 0,
                ChecklistTotal = _repo.ListarItensDoModelo(t.Id).Count,
                ChecklistFeitos = 0
            });

            linha++;
        }

        var anteriorDe = tarefas.ToDictionary(t => t.Id, t => t.DependeDe);
        LigarBarras(id => anteriorDe.GetValueOrDefault(id));

        var uteis = calendario.ContarDiasUteis(primeiro, ultimo);
        Resumo = (uteis == 1 ? "1 dia útil do começo ao fim" : $"{uteis} dias úteis do começo ao fim")
                 + $" · simulação a partir de {Referencia:dd MMM}";
    }

    /// <summary>
    /// Monta as tarefas do template como se fossem tarefas de projeto e roda o
    /// mesmo cálculo do cronograma de verdade. O calendário é o do escritório:
    /// é o que faz o fim de semana aparecer hachurado e a duração ser contada
    /// em dias de trabalho.
    /// </summary>
    private (List<ModeloTarefa>, Dictionary<Guid, Cronograma.Barra>, CalendarioTrabalho) Simular()
    {
        var calendario = _repo.CarregarCalendario();
        Referencia = calendario.ProximoDiaUtil(DateOnly.FromDateTime(DateTime.Today));

        var tarefas = ModeloId is { } id ? _repo.ListarTarefasDoModelo(id) : [];

        if (tarefas.Count == 0)
            return (tarefas, [], calendario);

        // O início só é usado por quem não depende de ninguém; para os demais o
        // cálculo emenda na anterior e ignora este valor.
        var equivalentes = tarefas.Select(t => new Tarefa
        {
            Id = t.Id,
            Titulo = t.Titulo,
            Inicio = Adiar(calendario, Referencia, t.FolgaDias),
            DuracaoDias = Math.Max(1, t.DuracaoDias),
            FolgaDias = Math.Max(0, t.FolgaDias),
            DependeDe = t.DependeDe
        });

        return (tarefas,
                Cronograma.Calcular(equivalentes, calendario, Referencia),
                calendario);
    }

    /// <summary>Quantos dias úteis depois de <paramref name="de"/>, contando dele.</summary>
    private static DateOnly Adiar(CalendarioTrabalho calendario, DateOnly de, int diasUteis)
    {
        var dia = calendario.ProximoDiaUtil(de);

        for (var i = 0; i < Math.Max(0, diasUteis); i++)
            dia = calendario.ProximoDiaUtil(dia.AddDays(1));

        return dia;
    }

    // ----------------------------------------------- mover e esticar barras

    public override void RedimensionarAte(Guid tarefaId, DateOnly novoFim)
    {
        var barra = Barras.FirstOrDefault(b => b.Id == tarefaId);
        var tarefa = Achar(tarefaId);
        if (barra is null || tarefa is null) return;

        tarefa.DuracaoDias = Math.Max(1, Calendario.ContarDiasUteis(barra.Inicio, novoFim));
        _repo.SalvarTarefaDoModelo(tarefa);
        _aoMudar();
    }

    /// <summary>
    /// Move a tarefa inteira. Com anterior, o que muda é a folga entre as duas;
    /// sem anterior, a folga passa a valer a partir do começo do template.
    /// </summary>
    public override void MoverPara(Guid tarefaId, DateOnly novoInicio)
    {
        var tarefa = Achar(tarefaId);
        if (tarefa is null) return;

        tarefa.FolgaDias = FolgaAte(tarefa, Calendario.ProximoDiaUtil(novoInicio));
        _repo.SalvarTarefaDoModelo(tarefa);
        _aoMudar();
    }

    /// <summary>
    /// Muda só o começo, mantendo o fim onde está: a duração encolhe ou cresce
    /// na mesma medida, e nada do que vem depois se mexe.
    /// </summary>
    public override void MoverInicioPara(Guid tarefaId, DateOnly novoInicio)
    {
        var barra = Barras.FirstOrDefault(b => b.Id == tarefaId);
        var tarefa = Achar(tarefaId);
        if (barra is null || tarefa is null) return;

        novoInicio = Calendario.ProximoDiaUtil(novoInicio);

        if (novoInicio > barra.Fim)
            novoInicio = barra.Inicio;

        tarefa.DuracaoDias = Math.Max(1, Calendario.ContarDiasUteis(novoInicio, barra.Fim));
        tarefa.FolgaDias = FolgaAte(tarefa, novoInicio);

        _repo.SalvarTarefaDoModelo(tarefa);
        _aoMudar();
    }

    /// <summary>
    /// Quantos dias úteis de espera a tarefa precisa ter para começar na data
    /// pedida — contados do fim da anterior, ou do começo do template.
    /// </summary>
    private int FolgaAte(ModeloTarefa tarefa, DateOnly novoInicio)
    {
        var (_, calculo, calendario) = Simular();

        var primeiroPossivel = tarefa.DependeDe is { } anteriorId
                               && calculo.TryGetValue(anteriorId, out var anterior)
            ? calendario.ProximoDiaUtil(anterior.FimEfetivo.AddDays(1))
            : Referencia;

        return Math.Max(0, calendario.ContarDiasUteis(primeiroPossivel, novoInicio) - 1);
    }

    private ModeloTarefa? Achar(Guid tarefaId) =>
        ModeloId is { } id
            ? _repo.ListarTarefasDoModelo(id).FirstOrDefault(t => t.Id == tarefaId)
            : null;

    // ------------------------------------------------------------ menu da barra

    /// <summary>Editar volta para a lista, que é onde se escreve.</summary>
    public override void AbrirTarefa(Guid tarefaId) => _aoEditar(tarefaId);

    public override void ExcluirTarefa(Guid tarefaId)
    {
        _repo.ExcluirTarefaDoModelo(tarefaId);
        _aoMudar();
    }
}
