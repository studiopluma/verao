using System.Collections.ObjectModel;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GEA.Core;
using GEA.Core.Modelos;
using GEA.Data;

namespace GEA.App.ViewModels;

/// <summary>Uma coluna da régua: um dia.</summary>
public sealed class DiaViewModel : ViewModelBase
{
    public required DateOnly Data { get; init; }
    public required bool EhUtil { get; init; }
    public required bool EhFolgaMarcada { get; init; }
    public required bool EhHoje { get; init; }
    public required double Altura { get; init; }

    public string Numero => Data.Day.ToString();
    public string Inicial => Data.ToString("ddd")[..1].ToUpperInvariant();
    public bool NaoUtil => !EhUtil;

    public string DescricaoMenu => EhFolgaMarcada
        ? "Voltar a ser dia de trabalho"
        : "Marcar como dia sem trabalho";

    public bool PodeAlternar => EhFolgaMarcada || !IsFimDeSemana;
    public bool IsFimDeSemana => Data.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
}

/// <summary>Rótulo de uma semana, acima dos dias.</summary>
public sealed class SemanaViewModel
{
    public required string Rotulo { get; init; }
    public required double Largura { get; init; }
}

public partial class BarraViewModel : ViewModelBase
{
    public required int Id { get; init; }
    public required string Titulo { get; init; }
    public required string ProjetoCodigo { get; init; }
    public required string Responsavel { get; init; }

    public required DateOnly Inicio { get; init; }
    public required DateOnly Fim { get; init; }
    public required int DiasUteis { get; init; }

    public required double X { get; init; }
    public required double Y { get; init; }

    /// <summary>
    /// Muda enquanto a barra é esticada com o mouse. Só ao soltar é que o
    /// valor vira duração gravada e a cadeia se reorganiza — recarregar a cada
    /// pixel destruiria o próprio elemento que está sendo arrastado.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LarguraPreenchida), nameof(TituloDentro),
                              nameof(TituloFora), nameof(Direita))]
    public partial double Largura { get; set; }

    /// <summary>Quanto do checklist já foi marcado, de 0 a 1.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LarguraPreenchida), nameof(TemProgresso))]
    public partial double Progresso { get; set; }

    public double LarguraPreenchida => Largura * Math.Clamp(Progresso, 0, 1);
    public bool TemProgresso => Progresso > 0;

    public required bool Concluida { get; init; }
    public required bool Atrasada { get; init; }
    public required int ChecklistTotal { get; init; }
    public required int ChecklistFeitos { get; init; }

    public string ProgressoTexto => ChecklistTotal == 0
        ? (Concluida ? "concluída" : "sem checklist")
        : $"{ChecklistFeitos} de {ChecklistTotal} itens";

    public double Direita => X + Largura;
    public Thickness Margem => new(X, 5, 0, 5);

    public string Periodo =>
        $"{Inicio:dd MMM} — {Fim:dd MMM} · {DiasUteis} " +
        (DiasUteis == 1 ? "dia útil" : "dias úteis") + $" · {ProgressoTexto}";

    public bool TemResponsavel => !string.IsNullOrWhiteSpace(Responsavel);

    private const double LarguraMinimaParaTexto = 150;
    public bool TituloDentro => Largura >= LarguraMinimaParaTexto;
    public bool TituloFora => !TituloDentro;

    public string ResumoFora =>
        string.IsNullOrEmpty(ProjetoCodigo) ? Titulo : $"{ProjetoCodigo} · {Titulo}";
}

/// <summary>
/// Seta ligando uma tarefa à seguinte. O caminho é ortogonal: sai pela direita
/// da anterior, dá a volta e entra pela esquerda da seguinte.
/// </summary>
public sealed class LigacaoViewModel
{
    public required double X1 { get; init; }
    public required double Y1 { get; init; }
    public required double X2 { get; init; }
    public required double Y2 { get; init; }

    private const double Saida = 12;      // quanto anda para fora da barra
    private const double Entrada = 10;    // quanto sobra antes da ponta

    public Points Pontos
    {
        get
        {
            var pontos = new List<Point> { new(X1, Y1), new(X1 + Saida, Y1) };

            if (X2 - Entrada >= X1 + Saida)
            {
                // Cabe seguir em frente: desce na vertical e entra reto.
                pontos.Add(new Point(X1 + Saida, Y2));
            }
            else
            {
                // A seguinte começa à esquerda: contorna por baixo da linha,
                // volta e só então entra — é a volta das setas de cronograma.
                var meio = Y1 + (Y2 - Y1) / 2;
                pontos.Add(new Point(X1 + Saida, meio));
                pontos.Add(new Point(X2 - Entrada, meio));
                pontos.Add(new Point(X2 - Entrada, Y2));
            }

            pontos.Add(new Point(X2 - Entrada, Y2));
            pontos.Add(new Point(X2 - 4, Y2));
            return new Points(pontos);
        }
    }

    /// <summary>Ponta da seta, um triângulo apontando para a barra seguinte.</summary>
    public Points Ponta => new(new[]
    {
        new Point(X2, Y2),
        new Point(X2 - 6, Y2 - 4),
        new Point(X2 - 6, Y2 + 4)
    });
}

public partial class CronogramaViewModel : ViewModelBase
{
    private readonly Repositorio _repo;

    public const double LarguraDia = 30;
    public const double AlturaLinha = 40;

    public ObservableCollection<BarraViewModel> Barras { get; } = [];
    public ObservableCollection<LigacaoViewModel> Ligacoes { get; } = [];
    public ObservableCollection<DiaViewModel> Dias { get; } = [];
    public ObservableCollection<SemanaViewModel> Semanas { get; } = [];
    public ObservableCollection<Projeto> FiltroProjetos { get; } = [];

    [ObservableProperty]
    public partial Projeto? ProjetoFiltrado { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemBarras))]
    public partial int Total { get; set; }

    [ObservableProperty] public partial double LarguraTotal { get; set; }
    [ObservableProperty] public partial double AlturaTotal { get; set; }
    [ObservableProperty] public partial string Periodo { get; set; } = "";
    [ObservableProperty] public partial int Atrasadas { get; set; }

    /// <summary>Primeiro dia da régua. Converte posição em data e vice-versa.</summary>
    public DateOnly Origem { get; private set; }

    public CalendarioTrabalho Calendario { get; private set; } = new();

    /// <summary>Data correspondente a uma posição horizontal na régua.</summary>
    public DateOnly DataEm(double x) => Origem.AddDays((int)Math.Floor(x / LarguraDia));

    /// <summary>
    /// Estica ou encolhe a tarefa até a data indicada. A duração é recontada
    /// em dias úteis, e a cadeia inteira se reorganiza no recarregamento.
    /// </summary>
    public void RedimensionarAte(int tarefaId, DateOnly novoFim)
    {
        var barra = Barras.FirstOrDefault(b => b.Id == tarefaId);
        if (barra is null) return;

        var dias = Calendario.ContarDiasUteis(barra.Inicio, novoFim);
        if (dias < 1) dias = 1;

        _repo.AtualizarDuracao(tarefaId, dias);
        Carregar();
    }

    public bool TemBarras => Total > 0;
    public bool TemAtrasadas => Atrasadas > 0;

    public CronogramaViewModel(Repositorio repo)
    {
        _repo = repo;
        RecarregarProjetos();
    }

    /// <summary>
    /// O cronograma sempre mostra um projeto só. Misturar projetos numa régua
    /// única não ajuda: as correntes são independentes e as datas não se
    /// comparam.
    /// </summary>
    public void RecarregarProjetos()
    {
        var escolhido = ProjetoFiltrado?.Id;

        FiltroProjetos.Clear();
        foreach (var p in _repo.ListarProjetos())
            FiltroProjetos.Add(p);

        ProjetoFiltrado = FiltroProjetos.FirstOrDefault(p => p.Id == escolhido)
                          ?? FiltroProjetos.FirstOrDefault();

        Carregar();
    }

    partial void OnProjetoFiltradoChanged(Projeto? value) => Carregar();

    /// <summary>Marca ou desmarca um dia como sem trabalho e redesenha tudo.</summary>
    public void AlternarDiaSemTrabalho(DiaViewModel dia)
    {
        if (dia.EhFolgaMarcada)
            _repo.DesmarcarDiaSemTrabalho(dia.Data);
        else
            _repo.MarcarDiaSemTrabalho(dia.Data);

        Carregar();
    }

    public void Carregar()
    {
        Barras.Clear();
        Ligacoes.Clear();
        Dias.Clear();
        Semanas.Clear();

        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var calendario = _repo.CarregarCalendario();
        var registros = _repo.ListarCronograma();
        var todas = registros.Select(r => r.Tarefa).ToList();
        var progressoPorId = registros.ToDictionary(r => r.Tarefa.Id, r => r.Progresso);

        // O cálculo usa todas as tarefas mesmo com filtro: uma tarefa fora da
        // vista pode ser a anterior de outra que está à vista.
        var calculo = Cronograma.Calcular(todas, calendario, hoje);

        var filtro = ProjetoFiltrado?.Id ?? -1;
        var visiveis = todas
            .Where(t => t.ProjetoId == filtro)
            .OrderBy(t => calculo[t.Id].Inicio)
            .ThenBy(t => t.Id)
            .ToList();

        Total = visiveis.Count;
        Atrasadas = visiveis.Count(t => calculo[t.Id].Atrasada);

        if (visiveis.Count == 0)
        {
            LarguraTotal = 0;
            AlturaTotal = 0;
            Periodo = "";
            return;
        }

        var origem = visiveis.Min(t => calculo[t.Id].Inicio).AddDays(-3);
        var fim = visiveis.Max(t => calculo[t.Id].Fim).AddDays(4);
        Origem = origem;
        Calendario = calendario;

        // O prazo da tarefa passa a ser o fim calculado. Antes o prazo era um
        // compromisso escrito à mão e a barra era o plano; com a corrente
        // andando sozinha, manter os dois separados fazia o quadro dizer uma
        // coisa e o cronograma outra sobre a mesma tarefa.
        foreach (var t in todas)
        {
            var fimCalculado = calculo[t.Id].Fim;
            if (t.Prazo != fimCalculado)
                _repo.AtualizarPrazo(t.Id, fimCalculado);
        }

        var projetos = _repo.ListarProjetos(incluirArquivados: true).ToDictionary(p => p.Id);
        var membros = _repo.ListarMembros(incluirInativos: true).ToDictionary(m => m.Id);

        AlturaTotal = visiveis.Count * AlturaLinha;
        LarguraTotal = (fim.DayNumber - origem.DayNumber + 1) * LarguraDia;

        // Colunas de dia
        for (var d = origem; d <= fim; d = d.AddDays(1))
        {
            Dias.Add(new DiaViewModel
            {
                Data = d,
                EhUtil = calendario.EhDiaUtil(d),
                EhFolgaMarcada = calendario.EhFolgaMarcada(d),
                EhHoje = d == hoje,
                Altura = AlturaTotal
            });
        }

        // Rótulo por semana, alinhado às segundas
        var cursor = origem;
        while (cursor <= fim)
        {
            var fimSemana = cursor;
            while (fimSemana < fim && fimSemana.AddDays(1).DayOfWeek != DayOfWeek.Monday)
                fimSemana = fimSemana.AddDays(1);

            var dias = fimSemana.DayNumber - cursor.DayNumber + 1;
            Semanas.Add(new SemanaViewModel
            {
                Rotulo = cursor.ToString("dd MMM").ToUpperInvariant(),
                Largura = dias * LarguraDia
            });

            cursor = fimSemana.AddDays(1);
        }

        var linha = 0;
        var posicao = new Dictionary<int, BarraViewModel>();

        foreach (var t in visiveis)
        {
            var b = calculo[t.Id];

            var barra = new BarraViewModel
            {
                Id = t.Id,
                Titulo = t.Titulo,
                ProjetoCodigo = t.ProjetoId is { } pid && projetos.TryGetValue(pid, out var p) ? p.Codigo : "",
                Responsavel = t.MembroId is { } mid && membros.TryGetValue(mid, out var m) ? m.Iniciais : "",
                Inicio = b.Inicio,
                Fim = b.Fim,
                DiasUteis = calendario.ContarDiasUteis(b.Inicio, b.Fim),
                X = (b.Inicio.DayNumber - origem.DayNumber) * LarguraDia,
                Largura = b.DiasCorridos * LarguraDia,
                Y = linha * AlturaLinha,
                Concluida = t.ConcluidaEm is not null,
                Atrasada = b.Atrasada,
                Progresso = progressoPorId.GetValueOrDefault(t.Id),
                ChecklistTotal = registros.First(r => r.Tarefa.Id == t.Id).ChecklistTotal,
                ChecklistFeitos = registros.First(r => r.Tarefa.Id == t.Id).ChecklistFeitos
            };

            Barras.Add(barra);
            posicao[t.Id] = barra;
            linha++;
        }

        // Uma seta por dependente: duas tarefas ligadas à mesma anterior
        // geram duas setas, saindo do mesmo ponto.
        foreach (var t in visiveis)
        {
            if (t.DependeDe is not { } anteriorId) continue;
            if (!posicao.TryGetValue(anteriorId, out var de)) continue;
            if (!posicao.TryGetValue(t.Id, out var para)) continue;

            Ligacoes.Add(new LigacaoViewModel
            {
                X1 = de.Direita,
                Y1 = de.Y + AlturaLinha / 2,
                X2 = para.X,
                Y2 = para.Y + AlturaLinha / 2
            });
        }

        Periodo = $"{origem:dd MMM yyyy} — {fim:dd MMM yyyy}";
    }

    [RelayCommand]
    private void Atualizar() => RecarregarProjetos();
}
