using System.Collections.ObjectModel;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GEA.Core;
using GEA.Core.Modelos;
using GEA.Data;

namespace GEA.App.ViewModels;

/// <summary>Uma barra do cronograma, já posicionada em pixels.</summary>
public sealed class BarraViewModel : ViewModelBase
{
    public required int Id { get; init; }
    public required string Titulo { get; init; }
    public required string ProjetoCodigo { get; init; }
    public required string Responsavel { get; init; }

    public required DateOnly Inicio { get; init; }
    public required DateOnly Fim { get; init; }
    public required int Dias { get; init; }

    /// <summary>Distância da esquerda e largura, em pixels.</summary>
    public required double X { get; init; }
    public required double Largura { get; init; }
    public required double Y { get; init; }

    public required bool Concluida { get; init; }
    public required bool EstouraPrazo { get; init; }
    public required bool TemAnterior { get; init; }

    /// <summary>Ponto de saída da linha que liga à tarefa seguinte.</summary>
    public double Direita => X + Largura;

    /// <summary>
    /// Posição horizontal na forma de margem.
    ///
    /// Cada barra é uma linha empilhada, deslocada por margem, em vez de um
    /// item solto sobre uma tela livre. Posicionar itens de lista por
    /// coordenada exige mexer no contêiner que a lista cria em volta de cada
    /// item, e não no elemento em si — caminho que falha em silêncio.
    /// </summary>
    public Thickness Margem => new(X, 5, 0, 5);

    public string Periodo => $"{Inicio:dd MMM} — {Fim:dd MMM} · {Dias} " + (Dias == 1 ? "dia" : "dias");
    public bool TemResponsavel => !string.IsNullOrWhiteSpace(Responsavel);

    /// <summary>
    /// Barra curta não comporta texto dentro. Nesse caso o rótulo vai para o
    /// lado, como em qualquer cronograma impresso — melhor que espremer letras
    /// dentro de um retângulo de dois dias.
    /// </summary>
    private const double LarguraMinimaParaTexto = 150;

    public bool TituloDentro => Largura >= LarguraMinimaParaTexto;
    public bool TituloFora => !TituloDentro;

    public string ResumoFora =>
        string.IsNullOrEmpty(ProjetoCodigo) ? Titulo : $"{ProjetoCodigo} · {Titulo}";
}

/// <summary>Ligação desenhada entre uma tarefa e a que depende dela.</summary>
public sealed class LigacaoViewModel
{
    public required double X1 { get; init; }
    public required double Y1 { get; init; }
    public required double X2 { get; init; }
    public required double Y2 { get; init; }

    /// <summary>
    /// Pontos do cotovelo que liga uma barra à seguinte.
    ///
    /// É uma lista de pontos, não texto: o XAML converte texto em pontos
    /// apenas quando o valor está escrito no próprio arquivo. Vindo de uma
    /// ligação de dados, a conversão não acontece e a tela quebra ao desenhar.
    /// </summary>
    public Points Pontos => new(new[]
    {
        new Point(X1, Y1),
        new Point(X1 + 10, Y1),
        new Point(X1 + 10, Y2),
        new Point(X2, Y2)
    });
}

public partial class CronogramaViewModel : ViewModelBase
{
    private readonly Repositorio _repo;

    /// <summary>Largura de um dia na régua. Também define o zoom.</summary>
    public const double LarguraDia = 26;
    public const double AlturaLinha = 40;

    public ObservableCollection<BarraViewModel> Barras { get; } = [];
    public ObservableCollection<LigacaoViewModel> Ligacoes { get; } = [];
    public ObservableCollection<string> Meses { get; } = [];
    public ObservableCollection<Projeto> FiltroProjetos { get; } = [];

    [ObservableProperty]
    public partial Projeto? ProjetoFiltrado { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemBarras))]
    public partial int Total { get; set; }

    [ObservableProperty] public partial double LarguraTotal { get; set; }
    [ObservableProperty] public partial double AlturaTotal { get; set; }
    [ObservableProperty] public partial string Periodo { get; set; } = "";
    [ObservableProperty] public partial double XHoje { get; set; }
    [ObservableProperty] public partial bool HojeVisivel { get; set; }

    public bool TemBarras => Total > 0;

    public CronogramaViewModel(Repositorio repo)
    {
        _repo = repo;
        RecarregarProjetos();
    }

    public void RecarregarProjetos()
    {
        var escolhido = ProjetoFiltrado?.Id ?? 0;

        FiltroProjetos.Clear();
        FiltroProjetos.Add(new Projeto { Id = 0, Nome = "Todos os projetos" });
        foreach (var p in _repo.ListarProjetos())
            FiltroProjetos.Add(p);

        ProjetoFiltrado = FiltroProjetos.FirstOrDefault(p => p.Id == escolhido) ?? FiltroProjetos[0];
        Carregar();
    }

    partial void OnProjetoFiltradoChanged(Projeto? value) => Carregar();

    public void Carregar()
    {
        Barras.Clear();
        Ligacoes.Clear();
        Meses.Clear();

        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var todas = _repo.ListarTarefasParaCronograma();

        // O cálculo usa todas as tarefas, mesmo com filtro: uma tarefa filtrada
        // pode ser a predecessora de outra que está à vista.
        var calculo = Cronograma.Calcular(todas, hoje);

        var filtro = ProjetoFiltrado?.Id ?? 0;
        var visiveis = todas
            .Where(t => filtro == 0 || t.ProjetoId == filtro)
            .OrderBy(t => calculo[t.Id].Inicio)
            .ThenBy(t => t.Id)
            .ToList();

        Total = visiveis.Count;
        if (visiveis.Count == 0)
        {
            LarguraTotal = 0;
            AlturaTotal = 0;
            Periodo = "";
            HojeVisivel = false;
            return;
        }

        var primeiro = visiveis.Min(t => calculo[t.Id].Inicio);
        var ultimo = visiveis.Max(t => calculo[t.Id].Fim);

        // Uma folga de cada lado evita a barra colada na borda da tela.
        var origem = primeiro.AddDays(-2);
        var fim = ultimo.AddDays(3);

        var projetos = _repo.ListarProjetos(incluirArquivados: true).ToDictionary(p => p.Id);
        var membros = _repo.ListarMembros(incluirInativos: true).ToDictionary(m => m.Id);

        var linha = 0;
        var posicaoPorId = new Dictionary<int, BarraViewModel>();

        foreach (var t in visiveis)
        {
            var b = calculo[t.Id];
            var x = (b.Inicio.DayNumber - origem.DayNumber) * LarguraDia;

            var barra = new BarraViewModel
            {
                Id = t.Id,
                Titulo = t.Titulo,
                ProjetoCodigo = t.ProjetoId is { } pid && projetos.TryGetValue(pid, out var p) ? p.Codigo : "",
                Responsavel = t.MembroId is { } mid && membros.TryGetValue(mid, out var m) ? m.Iniciais : "",
                Inicio = b.Inicio,
                Fim = b.Fim,
                Dias = b.Dias,
                X = x,
                Largura = b.Dias * LarguraDia,
                Y = linha * AlturaLinha,
                Concluida = t.ConcluidaEm is not null,
                // O plano estoura o compromisso: a barra termina depois do prazo.
                EstouraPrazo = t.ConcluidaEm is null && t.Prazo is { } prazo && b.Fim > prazo,
                TemAnterior = t.DependeDe is not null
            };

            Barras.Add(barra);
            posicaoPorId[t.Id] = barra;
            linha++;
        }

        foreach (var t in visiveis)
        {
            if (t.DependeDe is not { } anteriorId) continue;
            if (!posicaoPorId.TryGetValue(anteriorId, out var de)) continue;
            if (!posicaoPorId.TryGetValue(t.Id, out var para)) continue;

            Ligacoes.Add(new LigacaoViewModel
            {
                X1 = de.Direita,
                Y1 = de.Y + AlturaLinha / 2,
                X2 = para.X,
                Y2 = para.Y + AlturaLinha / 2
            });
        }

        LarguraTotal = (fim.DayNumber - origem.DayNumber) * LarguraDia;
        AlturaTotal = linha * AlturaLinha;
        Periodo = $"{origem:dd MMM yyyy} — {fim:dd MMM yyyy}";

        var xHoje = (hoje.DayNumber - origem.DayNumber) * LarguraDia;
        HojeVisivel = xHoje >= 0 && xHoje <= LarguraTotal;
        XHoje = xHoje;

        // Régua: um rótulo por semana, o suficiente para se localizar.
        for (var d = origem; d <= fim; d = d.AddDays(7))
            Meses.Add(d.ToString("dd MMM"));
    }

    [RelayCommand]
    private void Atualizar() => RecarregarProjetos();
}
