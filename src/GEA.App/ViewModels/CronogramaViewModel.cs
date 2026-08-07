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
    public required double Largura { get; init; }
    public required bool MostrarNumero { get; init; }
    public required bool MostrarInicial { get; init; }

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
    public required Guid Id { get; init; }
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

    /// <summary>Verdadeiro enquanto a barra está sendo arrastada.</summary>
    [ObservableProperty]
    public partial bool Arrastando { get; set; }

    /// <summary>
    /// Posição e tamanho do fantasma tracejado mostrado durante o arrasto.
    /// Nada é gravado enquanto ele existe; ao soltar é que o plano muda.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MargemFantasma), nameof(MostrarFantasma))]
    public partial double DeslocamentoFantasma { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrarFantasma))]
    public partial double LarguraFantasma { get; set; }

    public Thickness MargemFantasma => new(DeslocamentoFantasma, 0, 0, 0);
    public bool MostrarFantasma => LarguraFantasma > 0;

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

/// <summary>Quanto tempo cabe numa tela.</summary>
public enum PeriodoVisivel
{
    Semana,
    Mes,
    Ano,
    Projeto
}

public partial class CronogramaViewModel : ViewModelBase
{
    private readonly Repositorio _repo;

    public const double AlturaLinha = 40;

    /// <summary>
    /// Largura de um dia. Deixou de ser fixa: ela é calculada para o período
    /// escolhido caber na largura disponível, o que dispensa rolagem lateral.
    /// </summary>
    [ObservableProperty]
    public partial double LarguraDia { get; set; } = 30;

    /// <summary>Largura útil da área do gráfico, informada pela tela.</summary>
    private double _larguraDisponivel = 900;

    public void DefinirLarguraDisponivel(double largura)
    {
        if (largura < 200 || Math.Abs(largura - _larguraDisponivel) < 1)
            return;

        _larguraDisponivel = largura;
        Carregar();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EhSemana), nameof(EhMes), nameof(EhAno), nameof(EhProjeto),
                              nameof(PodeAndar))]
    public partial PeriodoVisivel Periodo { get; set; } = PeriodoVisivel.Mes;

    public bool EhSemana => Periodo == PeriodoVisivel.Semana;
    public bool EhMes => Periodo == PeriodoVisivel.Mes;
    public bool EhAno => Periodo == PeriodoVisivel.Ano;
    public bool EhProjeto => Periodo == PeriodoVisivel.Projeto;

    /// <summary>Com o projeto inteiro à vista não há para onde andar.</summary>
    public bool PodeAndar => Periodo != PeriodoVisivel.Projeto;

    /// <summary>Primeiro dia da janela mostrada.</summary>
    private DateOnly _janela = DateOnly.FromDateTime(DateTime.Today);

    [RelayCommand]
    private void DefinirPeriodo(string qual)
    {
        Periodo = qual switch
        {
            "semana" => PeriodoVisivel.Semana,
            "ano" => PeriodoVisivel.Ano,
            "projeto" => PeriodoVisivel.Projeto,
            _ => PeriodoVisivel.Mes
        };

        _janela = DateOnly.FromDateTime(DateTime.Today);
        Carregar(gravarPlano: true);
    }

    [RelayCommand]
    private void Avancar() => Andar(1);

    [RelayCommand]
    private void Recuar() => Andar(-1);

    private void Andar(int passos)
    {
        _janela = Periodo switch
        {
            PeriodoVisivel.Semana => _janela.AddDays(7 * passos),
            PeriodoVisivel.Mes => _janela.AddMonths(passos),
            PeriodoVisivel.Ano => _janela.AddYears(passos),
            _ => _janela
        };

        Carregar(gravarPlano: true);
    }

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
    /// <summary>Intervalo mostrado, escrito por extenso no cabeçalho.</summary>
    [ObservableProperty] public partial string PeriodoTexto { get; set; } = "";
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
    public void RedimensionarAte(Guid tarefaId, DateOnly novoFim)
    {
        var barra = Barras.FirstOrDefault(b => b.Id == tarefaId);
        if (barra is null) return;

        var dias = Calendario.ContarDiasUteis(barra.Inicio, novoFim);
        if (dias < 1) dias = 1;

        _repo.AtualizarDuracao(tarefaId, dias);
        Carregar(gravarPlano: true);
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

    /// <summary>Tarefa aberta no painel, do mesmo jeito que no quadro.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PainelAberto))]
    public partial EdicaoTarefaViewModel? Edicao { get; set; }

    public bool PainelAberto => Edicao is not null;

    public void AbrirTarefa(Guid tarefaId)
    {
        Edicao?.Encerrar();

        var tarefa = _repo.ObterTarefa(tarefaId);
        Edicao = tarefa is null ? null : new EdicaoTarefaViewModel(tarefa, _repo, () => Carregar(gravarPlano: true));
    }

    public void FecharPainel()
    {
        Edicao?.Encerrar();
        Edicao = null;
        Carregar();
    }

    public void ExcluirTarefa(Guid tarefaId)
    {
        if (Edicao?.Id == tarefaId)
        {
            Edicao.Encerrar();
            Edicao = null;
        }

        _repo.ExcluirTarefa(tarefaId);
        Carregar(gravarPlano: true);
    }

    // ----------------------------------------------- mover e esticar barras

    /// <summary>
    /// Move a tarefa inteira para começar na data indicada, mantendo a
    /// duração. Quem depende dela anda junto.
    /// </summary>
    public void MoverPara(Guid tarefaId, DateOnly novoInicio)
    {
        var tarefa = _repo.ObterTarefa(tarefaId);
        if (tarefa is null) return;

        // A data precisa cair num dia útil antes de virar conta de folga.
        // Sem isso, soltar a barra num sábado dá uma folga que, ao ser
        // recalculada, aponta para outro dia — e a tarefa escorrega sozinha.
        novoInicio = Calendario.ProximoDiaUtil(novoInicio);

        if (tarefa.DependeDe is { } anteriorId)
        {
            // Com tarefa anterior, mover significa mudar a folga entre as duas.
            var barras = Cronograma.Calcular(
                _repo.ListarCronograma().Select(r => r.Tarefa),
                Calendario, DateOnly.FromDateTime(DateTime.Today));

            if (!barras.TryGetValue(anteriorId, out var anterior))
                return;

            var primeiroPossivel = Calendario.ProximoDiaUtil(anterior.FimEfetivo.AddDays(1));
            var folga = Calendario.ContarDiasUteis(primeiroPossivel, novoInicio) - 1;
            _repo.AtualizarPlano(tarefaId, tarefa.Inicio, tarefa.DuracaoDias, Math.Max(0, folga));
        }
        else
        {
            _repo.AtualizarPlano(tarefaId, novoInicio, tarefa.DuracaoDias, 0);
        }

        Carregar(gravarPlano: true);
    }

    /// <summary>
    /// Muda só o começo, mantendo o fim onde está. A duração encolhe ou cresce
    /// na mesma medida, então nada do que vem depois se mexe — abre-se apenas
    /// um vão entre esta tarefa e a anterior.
    /// </summary>
    public void MoverInicioPara(Guid tarefaId, DateOnly novoInicio)
    {
        var barra = Barras.FirstOrDefault(b => b.Id == tarefaId);
        var tarefa = _repo.ObterTarefa(tarefaId);
        if (barra is null || tarefa is null) return;

        novoInicio = Calendario.ProximoDiaUtil(novoInicio);

        if (novoInicio > barra.Fim)
            novoInicio = barra.Inicio;

        var duracao = Math.Max(1, Calendario.ContarDiasUteis(novoInicio, barra.Fim));

        if (tarefa.DependeDe is { } anteriorId)
        {
            var barras = Cronograma.Calcular(
                _repo.ListarCronograma().Select(r => r.Tarefa),
                Calendario, DateOnly.FromDateTime(DateTime.Today));

            if (!barras.TryGetValue(anteriorId, out var anterior))
                return;

            var primeiroPossivel = Calendario.ProximoDiaUtil(anterior.FimEfetivo.AddDays(1));
            var folga = Calendario.ContarDiasUteis(primeiroPossivel, novoInicio) - 1;
            _repo.AtualizarPlano(tarefaId, tarefa.Inicio, duracao, Math.Max(0, folga));
        }
        else
        {
            _repo.AtualizarPlano(tarefaId, novoInicio, duracao, 0);
        }

        Carregar(gravarPlano: true);
    }

    /// <summary>Marca ou desmarca um dia como sem trabalho e redesenha tudo.</summary>
    public void AlternarDiaSemTrabalho(DiaViewModel dia)
    {
        if (dia.EhFolgaMarcada)
            _repo.DesmarcarDiaSemTrabalho(dia.Data);
        else
            _repo.MarcarDiaSemTrabalho(dia.Data);

        Carregar(gravarPlano: true);
    }

    /// <param name="gravarPlano">
    /// Verdadeiro só quando a chamada vem de uma alteração de plano feita por
    /// alguém. Redesenhar a tela nunca grava.
    /// </param>
    public void Carregar(bool gravarPlano = false)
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

        // Sem projeto escolhido não há cronograma: o identificador vazio não
        // casa com nenhuma tarefa, e a tela mostra o aviso de vazio.
        var filtro = ProjetoFiltrado?.Id ?? Guid.Empty;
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
            PeriodoTexto = "";
            return;
        }

        var primeiro = visiveis.Min(t => calculo[t.Id].Inicio);
        var ultimo = visiveis.Max(t => calculo[t.Id].Fim);

        // A janela decide o recorte de tempo; a largura do dia decorre dela,
        // para o período escolhido caber na tela sem rolagem lateral.
        DateOnly origem, fim;

        if (Periodo == PeriodoVisivel.Projeto)
        {
            origem = primeiro.AddDays(-2);
            fim = ultimo.AddDays(3);
        }
        else
        {
            origem = Periodo switch
            {
                PeriodoVisivel.Semana => _janela.AddDays(-(int)_janela.DayOfWeek + 1),
                PeriodoVisivel.Mes => new DateOnly(_janela.Year, _janela.Month, 1),
                _ => new DateOnly(_janela.Year, 1, 1)
            };

            fim = Periodo switch
            {
                PeriodoVisivel.Semana => origem.AddDays(6),
                PeriodoVisivel.Mes => origem.AddMonths(1).AddDays(-1),
                _ => origem.AddYears(1).AddDays(-1)
            };
        }

        var totalDias = fim.DayNumber - origem.DayNumber + 1;
        LarguraDia = Math.Max(3, _larguraDisponivel / totalDias);

        Origem = origem;
        Calendario = calendario;

        // O prazo da tarefa passa a ser o fim calculado. Antes o prazo era um
        // compromisso escrito à mão e a barra era o plano; com a corrente
        // andando sozinha, manter os dois separados fazia o quadro dizer uma
        // coisa e o cronograma outra sobre a mesma tarefa.
        //
        // Mas só se alguém mexeu no plano. Desenhar a tela não pode gravar:
        // tarefa atrasada empurra a corrente usando a data de hoje, então o
        // fim calculado muda sozinho — e gravar a cada desenho fazia o
        // aplicativo mandar alterações ao servidor sem ninguém pedir. Com
        // sincronismo em tempo real isso virou um laço: gravava, o servidor
        // avisava, a tela se refazia, gravava de novo. Foi assim que a tela
        // dos colegas parou de atualizar — não faltava aviso, sobrava conversa.
        if (gravarPlano)
            foreach (var t in todas)
            {
                var fimCalculado = calculo[t.Id].Fim;
                if (t.Prazo != fimCalculado)
                    _repo.AtualizarPrazo(t.Id, fimCalculado);
            }

        var projetos = _repo.ListarProjetos(incluirArquivados: true).ToDictionary(p => p.Id);
        var membros = _repo.ListarMembros(incluirInativos: true).ToDictionary(m => m.Id);

        AlturaTotal = visiveis.Count * AlturaLinha;
        LarguraTotal = totalDias * LarguraDia;

        // Colunas de dia
        for (var d = origem; d <= fim; d = d.AddDays(1))
        {
            Dias.Add(new DiaViewModel
            {
                Data = d,
                EhUtil = calendario.EhDiaUtil(d),
                EhFolgaMarcada = calendario.EhFolgaMarcada(d),
                EhHoje = d == hoje,
                Altura = AlturaTotal,
                Largura = LarguraDia,
                MostrarNumero = LarguraDia >= 16,
                MostrarInicial = LarguraDia >= 24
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
        var posicao = new Dictionary<Guid, BarraViewModel>();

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

        PeriodoTexto = $"{origem:dd MMM yyyy} — {fim:dd MMM yyyy}";
    }

    [RelayCommand]
    private void Atualizar() => RecarregarProjetos();
}
