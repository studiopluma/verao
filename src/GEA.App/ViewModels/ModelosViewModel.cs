using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GEA.Core;
using GEA.Core.Modelos;
using GEA.Data;

namespace GEA.App.ViewModels;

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
        Carregar();
    }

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

    /// <summary>As mesmas tarefas em barras.</summary>
    public ObservableCollection<BarraDeModelo> Barras { get; } = [];

    [ObservableProperty]
    public partial string ResumoCronograma { get; set; } = "";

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
        var id = _repo.CriarModelo("Novo modelo");
        Carregar();
        Abrir(id);
    }

    public void Abrir(Guid id)
    {
        Aberto = _repo.ObterModelo(id);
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
        Tarefas.Clear();
        Barras.Clear();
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
        if (Aberto is not { } m) return;

        var lista = _repo.ListarTarefasDoModelo(m.Id);
        var porId = lista.ToDictionary(t => t.Id, t => t.Titulo);

        string? etapaAnterior = null;
        foreach (var t in lista)
        {
            // A etapa aparece uma vez, na primeira tarefa dela. Repetir o nome
            // em cada linha é o que faz uma lista de trinta itens virar ruído.
            var abre = t.Etapa != etapaAnterior;
            etapaAnterior = t.Etapa;

            Tarefas.Add(new ModeloTarefaViewModel(
                t, _repo, abre,
                t.DependeDe is { } d && porId.TryGetValue(d, out var nome) ? nome : "",
                Recarregar));
        }

        MontarCronograma();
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
        _repo.CriarTarefaDoModelo(m.Id, "Nova tarefa", etapa);
        Recarregar();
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

    // ------------------------------------------------------------- cronograma

    /// <summary>Uma barra do cronograma do modelo, já em pixels.</summary>
    public sealed record BarraDeModelo(
        string Etapa, string Titulo, double LarguraNaTela,
        Avalonia.Thickness MargemNaTela, string Dias, bool AbreEtapa);

    /// <summary>
    /// Quanto espaço a régua tem. A tela avisa ao abrir e ao ser redimensionada;
    /// sem isso as barras não têm como saber que tamanho ter.
    /// </summary>
    private double _larguraDaRegua = 600;

    public void DefinirLarguraDaRegua(double largura)
    {
        var nova = Math.Max(120, largura);
        if (Math.Abs(nova - _larguraDaRegua) < 1) return;

        _larguraDaRegua = nova;
        MontarCronograma();
    }

    /// <summary>
    /// Desenha o modelo no tempo. Não há datas aqui — um modelo não tem começo,
    /// então a régua é contada em dias úteis a partir do dia 1. Mostrar datas
    /// seria inventar um calendário que só existe quando o modelo vira projeto.
    /// </summary>
    private void MontarCronograma()
    {
        Barras.Clear();
        ResumoCronograma = "";

        if (Aberto is not { } m) return;

        var tarefas = _repo.ListarTarefasDoModelo(m.Id);
        if (tarefas.Count == 0) return;

        // Reaproveita o cálculo do cronograma de verdade, com uma data de
        // referência qualquer: o que interessa é a distância entre as barras.
        var referencia = new DateOnly(2000, 1, 3);   // uma segunda-feira
        var equivalentes = tarefas.Select(t => new Tarefa
        {
            Id = t.Id,
            Titulo = t.Titulo,
            Inicio = t.DependeDe is null ? referencia : null,
            DuracaoDias = Math.Max(1, t.DuracaoDias),
            FolgaDias = Math.Max(0, t.FolgaDias),
            DependeDe = t.DependeDe
        }).ToList();

        var calculo = Cronograma.Calcular(equivalentes, new CalendarioTrabalho([]), referencia);

        var ultimo = calculo.Values.Max(b => b.Fim);
        var totalDias = Math.Max(1, ultimo.DayNumber - referencia.DayNumber + 1);

        var porDia = _larguraDaRegua / totalDias;

        string? etapaAnterior = null;
        foreach (var t in tarefas)
        {
            var b = calculo[t.Id];
            var comeco = b.Inicio.DayNumber - referencia.DayNumber;
            var dura = Math.Max(1, b.Fim.DayNumber - b.Inicio.DayNumber + 1);

            var abre = t.Etapa != etapaAnterior;
            etapaAnterior = t.Etapa;

            // Margem à esquerda em vez de posição absoluta: numa lista, a
            // posição vai para o contêiner e não para a barra — já me custou
            // um cronograma inteiro invisível.
            Barras.Add(new BarraDeModelo(
                t.Etapa, t.Titulo,
                Math.Max(18, dura * porDia),
                new Avalonia.Thickness(comeco * porDia, 0, 0, 0),
                t.DuracaoDias == 1 ? "1 dia" : $"{t.DuracaoDias} dias",
                abre));
        }

        var uteis = ContarUteis(referencia, ultimo);
        ResumoCronograma = uteis == 1
            ? "1 dia útil do começo ao fim"
            : $"{uteis} dias úteis do começo ao fim";
    }

    private static int ContarUteis(DateOnly de, DateOnly ate)
    {
        var n = 0;
        for (var d = de; d <= ate; d = d.AddDays(1))
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                n++;
        return n;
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
        using (var con = banco.Abrir()) GEA.Data.Servidor.EsquemaEspelho.Criar(con);
        return new Repositorio(banco);
    }
}
