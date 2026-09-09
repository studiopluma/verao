using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>Como o modelo aberto está sendo visto.</summary>
public enum VisaoModelo
{
    /// <summary>Lista agrupada por etapa. É onde se escreve.</summary>
    Lista,

    /// <summary>As mesmas tarefas em barras, para ver o tempo que dão.</summary>
    Cronograma
}

/// <summary>
/// Os modelos de projeto do escritório.
///
/// A tela tem dois estados: a lista de modelos e um modelo aberto. Com um
/// modelo aberto dá para ver as tarefas em lista, que é onde se escreve, ou em
/// cronograma, que é onde se enxerga quanto tempo aquilo tudo leva.
/// </summary>
public partial class ModelosViewModel : ViewModelBase
{
    private readonly Repositorio _repo;

    public ModelosViewModel() : this(RepositorioDePrevia()) { }

    public ModelosViewModel(Repositorio repo)
    {
        _repo = repo;
        Gantt = new CronogramaDoModeloViewModel(repo, IrPara, Recarregar);
        Carregar();
    }

    /// <summary>
    /// O cronograma do template, que é o mesmo gráfico da tela de Cronograma.
    /// Vive num objeto separado porque o controle do desenho espera um
    /// <see cref="GanttViewModel"/> no contexto, e esta tela é muito mais que o
    /// gráfico.
    /// </summary>
    public CronogramaDoModeloViewModel Gantt { get; }

    /// <summary>A tela usa para importar e exportar arquivos.</summary>
    public Repositorio Repositorio => _repo;

    public ObservableCollection<ModeloNaLista> Modelos { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemModelos))]
    public partial int Total { get; set; }

    public bool TemModelos => Total > 0;

    // ------------------------------------------------------------ modelo aberto

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstaAberto), nameof(MostrandoLista),
                              nameof(MostrandoTarefas), nameof(MostrandoCronograma))]
    public partial ModeloProjeto? Aberto { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrandoTarefas), nameof(MostrandoCronograma),
                              nameof(EmLista), nameof(EmCronograma))]
    public partial VisaoModelo Visao { get; set; } = VisaoModelo.Lista;

    public bool EstaAberto => Aberto is not null;
    public bool MostrandoLista => Aberto is null;
    public bool MostrandoTarefas => Aberto is not null && Visao == VisaoModelo.Lista;
    public bool MostrandoCronograma => Aberto is not null && Visao == VisaoModelo.Cronograma;

    public bool EmLista => Visao == VisaoModelo.Lista;
    public bool EmCronograma => Visao == VisaoModelo.Cronograma;

    [ObservableProperty]
    public partial string NomeAberto { get; set; } = "";

    /// <summary>As tarefas do modelo aberto, na ordem, com a etapa marcada.</summary>
    public ObservableCollection<ModeloTarefaViewModel> Tarefas { get; } = [];

    /// <summary>As mesmas tarefas agrupadas por etapa, que é como a tela mostra.</summary>
    public ObservableCollection<EtapaDoModeloViewModel> Etapas { get; } = [];

    /// <summary>
    /// Quais etapas estão dobradas, pelo nome. Fica aqui e não dentro da etapa
    /// porque a lista inteira é refeita a cada gravação: se o estado morasse no
    /// grupo, digitar um número de dias reabriria tudo que a pessoa fechou.
    /// </summary>
    private readonly HashSet<string> _recolhidas = [];

    /// <summary>
    /// A tela precisa levar a pessoa até uma tarefa — a que acabou de ser
    /// criada, ou a que se pediu para editar vindo do cronograma. Quem sabe
    /// rolar e pôr o cursor no campo é a View.
    /// </summary>
    public event Action<Guid>? PedirFoco;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemRecado))]
    public partial string Recado { get; set; } = "";

    public bool TemRecado => Recado.Length > 0;

    // ------------------------------------------------------------------- lista

    public void Carregar()
    {
        Modelos.Clear();

        foreach (var m in _repo.ListarModelos())
        {
            var tarefas = _repo.ListarTarefasDoModelo(m.Id);
            var itens = tarefas.Sum(t => _repo.ListarItensDoModelo(t.Id).Count);
            var etapas = tarefas.Select(t => t.Etapa).Distinct().Count(e => e.Length > 0);

            Modelos.Add(new ModeloNaLista(m, etapas, tarefas.Count, itens));
        }

        Total = Modelos.Count;

        // Um modelo aberto que sumiu de outra máquina não pode continuar aberto.
        if (Aberto is { } a && !Modelos.Any(m => m.Id == a.Id))
            Fechar();
        else if (Aberto is not null)
            CarregarTarefas();
    }

    [RelayCommand]
    private void NovoModelo()
    {
        var id = _repo.CriarModelo("Novo template");
        Carregar();
        Abrir(id);
    }

    public void Abrir(Guid id)
    {
        Aberto = _repo.ObterModelo(id);
        Gantt.ModeloId = Aberto?.Id;
        NomeAberto = Aberto?.Nome ?? "";
        Visao = VisaoModelo.Lista;
        Recado = "";
        CarregarTarefas();
    }

    [RelayCommand]
    private void Fechar()
    {
        GravarNome();
        Aberto = null;
        Gantt.ModeloId = null;
        Tarefas.Clear();
        Etapas.Clear();
        Gantt.Carregar();
        Carregar();
    }

    /// <summary>O nome é editado direto no cabeçalho, e grava ao sair do campo.</summary>
    public void GravarNome()
    {
        if (Aberto is not { } m) return;

        var nome = NomeAberto.Trim();
        if (nome.Length == 0 || nome == m.Nome) return;

        m.Nome = nome;
        _repo.SalvarModelo(m);
    }

    [RelayCommand]
    private void Duplicar()
    {
        if (Aberto is not { } m) return;

        GravarNome();
        var id = _repo.DuplicarModelo(m.Id, $"{m.Nome} (cópia)");
        Carregar();
        Abrir(id);
    }

    public void Excluir(Guid id)
    {
        _repo.ExcluirModelo(id);
        if (Aberto?.Id == id) Aberto = null;
        Carregar();
    }

    // ---------------------------------------------------------------- tarefas

    private void CarregarTarefas()
    {
        Tarefas.Clear();
        Etapas.Clear();
        Gantt.Carregar();
        if (Aberto is not { } m) return;

        var lista = _repo.ListarTarefasDoModelo(m.Id);
        var porId = lista.ToDictionary(t => t.Id, t => t.Titulo);

        // Agrupa na ordem em que as tarefas estão, e não em ordem alfabética:
        // a sequência das etapas é a do trabalho, não a do dicionário.
        foreach (var grupo in lista.GroupBy(t => t.Etapa))
        {
            var etapa = new EtapaDoModeloViewModel(
                grupo.Key, [.. grupo], _repo, Recarregar,
                _recolhidas.Contains(grupo.Key));

            etapa.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(EtapaDoModeloViewModel.Recolhida)) return;

                if (etapa.Recolhida) _recolhidas.Add(etapa.Original);
                else _recolhidas.Remove(etapa.Original);
            };

            foreach (var t in grupo)
            {
                var tarefa = new ModeloTarefaViewModel(
                    t, _repo,
                    t.DependeDe is { } d && porId.TryGetValue(d, out var nome) ? nome : "",
                    Recarregar);

                Tarefas.Add(tarefa);
                etapa.Tarefas.Add(tarefa);
            }

            Etapas.Add(etapa);
        }
    }

    private void Recarregar()
    {
        CarregarTarefas();
        Carregar();
    }

    [RelayCommand]
    private void NovaTarefa()
    {
        if (Aberto is not { } m) return;

        // Entra na etapa da última: o normal é continuar a fase em que se está.
        var etapa = _repo.ListarTarefasDoModelo(m.Id).LastOrDefault()?.Etapa ?? "";
        var id = _repo.CriarTarefaDoModelo(m.Id, "Nova tarefa", etapa);

        // A tarefa nasce no fim de uma lista que pode ter trinta linhas, fora
        // da tela. Se a etapa dela estiver dobrada, abre antes: mandar o foco
        // para um campo invisível é pior do que não mandar.
        _recolhidas.Remove(etapa);
        Recarregar();

        PedirFoco?.Invoke(id);
    }

    /// <summary>
    /// Leva a tela até uma tarefa, abrindo a etapa dela e voltando para a
    /// lista. É por aqui que o cronograma manda editar uma tarefa.
    /// </summary>
    public void IrPara(Guid tarefaId)
    {
        var etapa = Etapas.FirstOrDefault(e => e.Tarefas.Any(t => t.Id == tarefaId));
        if (etapa is null) return;

        etapa.Recolhida = false;
        Visao = VisaoModelo.Lista;
        PedirFoco?.Invoke(tarefaId);
    }

    /// <summary>
    /// Liga cada tarefa à anterior, na ordem da lista. Serve para transformar
    /// um modelo importado — que vem sem corrente nenhuma — num cronograma de
    /// uma vez, para depois soltar o que corre em paralelo.
    /// </summary>
    [RelayCommand]
    private void EncadearEmFila()
    {
        if (Aberto is not { } m) return;

        var lista = _repo.ListarTarefasDoModelo(m.Id);
        for (var i = 0; i < lista.Count; i++)
        {
            lista[i].DependeDe = i == 0 ? null : lista[i - 1].Id;
            _repo.SalvarTarefaDoModelo(lista[i]);
        }

        Recado = lista.Count == 0
            ? ""
            : $"{lista.Count} tarefas ligadas em sequência. Solte as que correm juntas.";

        Recarregar();
    }

    [RelayCommand]
    private void SoltarCorrente()
    {
        if (Aberto is not { } m) return;

        foreach (var t in _repo.ListarTarefasDoModelo(m.Id))
        {
            t.DependeDe = null;
            _repo.SalvarTarefaDoModelo(t);
        }

        Recado = "Todas as tarefas soltas. Elas passam a começar no mesmo dia.";
        Recarregar();
    }

    // ------------------------------------------------------------------ apoio

    /// <summary>Um modelo na lista, com os números que o cartão mostra.</summary>
    public sealed record ModeloNaLista(ModeloProjeto Modelo, int Etapas, int Tarefas, int Itens)
    {
        public Guid Id => Modelo.Id;
        public string Nome => Modelo.Nome;
        public string Descricao => Modelo.Descricao;

        public string Resumo =>
            $"{Frase(Etapas, "etapa", "etapas")} · "
            + $"{Frase(Tarefas, "tarefa", "tarefas")} · "
            + $"{Frase(Itens, "item de checklist", "itens de checklist")}";

        private static string Frase(int n, string um, string varios) =>
            $"{n} {(n == 1 ? um : varios)}";
    }

    private static Repositorio RepositorioDePrevia()
    {
        var banco = new Banco(Path.Combine(Path.GetTempPath(), "gea-previa.db"));
        using (var con = banco.Abrir()) Verao.Data.Servidor.EsquemaEspelho.Criar(con);
        return new Repositorio(banco);
    }
}
