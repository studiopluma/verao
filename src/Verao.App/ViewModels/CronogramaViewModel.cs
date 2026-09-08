using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>Quanto tempo cabe numa tela.</summary>
public enum PeriodoVisivel
{
    Semana,
    Mes,
    Ano,
    Projeto
}

/// <summary>
/// O cronograma de um projeto de verdade. O desenho vem de
/// <see cref="GanttViewModel"/>; o que está aqui é de onde saem as tarefas, o
/// recorte de tempo mostrado e o que cada gesto grava.
/// </summary>
public partial class CronogramaViewModel : GanttViewModel
{
    private readonly Repositorio _repo;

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
        Carregar();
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

        Carregar();
    }

    public ObservableCollection<Projeto> FiltroProjetos { get; } = [];

    [ObservableProperty]
    public partial Projeto? ProjetoFiltrado { get; set; }

    /// <summary>Intervalo mostrado, escrito por extenso no cabeçalho.</summary>
    [ObservableProperty] public partial string PeriodoTexto { get; set; } = "";
    [ObservableProperty] public partial int Atrasadas { get; set; }

    public bool TemAtrasadas => Atrasadas > 0;

    /// <summary>
    /// Estica ou encolhe a tarefa até a data indicada. A duração é recontada
    /// em dias úteis, e a cadeia inteira se reorganiza no recarregamento.
    /// </summary>
    public override void RedimensionarAte(Guid tarefaId, DateOnly novoFim)
    {
        var barra = Barras.FirstOrDefault(b => b.Id == tarefaId);
        if (barra is null) return;

        var dias = Calendario.ContarDiasUteis(barra.Inicio, novoFim);
        if (dias < 1) dias = 1;

        _repo.AtualizarDuracao(tarefaId, dias);
        Carregar();
    }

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

    public override void AbrirTarefa(Guid tarefaId)
    {
        Edicao?.Encerrar();

        var tarefa = _repo.ObterTarefa(tarefaId);
        Edicao = tarefa is null ? null : new EdicaoTarefaViewModel(tarefa, _repo, Carregar);
    }

    public void FecharPainel()
    {
        Edicao?.Encerrar();
        Edicao = null;
        Carregar();
    }

    public override void ExcluirTarefa(Guid tarefaId)
    {
        if (Edicao?.Id == tarefaId)
        {
            Edicao.Encerrar();
            Edicao = null;
        }

        _repo.ExcluirTarefa(tarefaId);
        Carregar();
    }

    // ----------------------------------------------- mover e esticar barras

    /// <summary>
    /// Move a tarefa inteira para começar na data indicada, mantendo a
    /// duração. Quem depende dela anda junto.
    /// </summary>
    public override void MoverPara(Guid tarefaId, DateOnly novoInicio)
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

        Carregar();
    }

    /// <summary>
    /// Muda só o começo, mantendo o fim onde está. A duração encolhe ou cresce
    /// na mesma medida, então nada do que vem depois se mexe — abre-se apenas
    /// um vão entre esta tarefa e a anterior.
    /// </summary>
    public override void MoverInicioPara(Guid tarefaId, DateOnly novoInicio)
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

        Carregar();
    }

    /// <summary>Marca ou desmarca um dia como sem trabalho e redesenha tudo.</summary>
    public override void AlternarDiaSemTrabalho(DiaViewModel dia)
    {
        if (dia.EhFolgaMarcada)
            _repo.DesmarcarDiaSemTrabalho(dia.Data);
        else
            _repo.MarcarDiaSemTrabalho(dia.Data);

        Carregar();
    }

    public override void Carregar()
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

        MontarRegua(origem, fim, calendario, hoje, visiveis.Count);

        var projetos = _repo.ListarProjetos(incluirArquivados: true).ToDictionary(p => p.Id);
        var membros = _repo.ListarMembros(incluirInativos: true).ToDictionary(m => m.Id);

        var linha = 0;

        foreach (var t in visiveis)
        {
            var b = calculo[t.Id];

            Barras.Add(new BarraViewModel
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
                LarguraDoGrafico = LarguraTotal,
                Y = linha * AlturaLinha,
                Concluida = t.ConcluidaEm is not null,
                Atrasada = b.Atrasada,
                Progresso = progressoPorId.GetValueOrDefault(t.Id),
                ChecklistTotal = registros.First(r => r.Tarefa.Id == t.Id).ChecklistTotal,
                ChecklistFeitos = registros.First(r => r.Tarefa.Id == t.Id).ChecklistFeitos
            });

            linha++;
        }

        var anteriorDe = visiveis.ToDictionary(t => t.Id, t => t.DependeDe);
        LigarBarras(id => anteriorDe.GetValueOrDefault(id));

        PeriodoTexto = $"{origem:dd MMM yyyy} — {fim:dd MMM yyyy}";
    }

    [RelayCommand]
    private void Atualizar() => RecarregarProjetos();
}
