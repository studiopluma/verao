using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Core;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>O quadro Kanban.</summary>
public partial class TarefasViewModel : ViewModelBase
{
    private readonly Repositorio _repo;

    public ObservableCollection<ColunaViewModel> Colunas { get; } = [];

    /// <summary>
    /// Filtro do quadro. O primeiro item é "Todos os projetos", representado
    /// por um projeto de id zero em vez de nulo — nulo em ComboBox significa
    /// "nada selecionado", e a caixa apareceria vazia.
    /// </summary>
    public ObservableCollection<Projeto> FiltroProjetos { get; } = [];

    [ObservableProperty]
    public partial Projeto? ProjetoFiltrado { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemAtrasadas))]
    public partial int TotalAtrasadas { get; set; }

    /// <summary>Texto sob o título do módulo. Editável e guardado no banco.</summary>
    [ObservableProperty]
    public partial string Subtitulo { get; set; } = "";

    [ObservableProperty]
    public partial bool EditandoSubtitulo { get; set; }

    /// <summary>Tarefa aberta no painel lateral. Nulo com o painel fechado.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PainelAberto))]
    public partial EdicaoTarefaViewModel? Edicao { get; set; }

    public bool PainelAberto => Edicao is not null;

    public bool TemAtrasadas => TotalAtrasadas > 0;

    /// <summary>Quem está com cada ficha. Sem servidor, ninguém trava nada.</summary>
    public TravaDeFicha Trava { get; }

    public TarefasViewModel(Repositorio repo, Sessao? sessao = null)
    {
        Trava = new TravaDeFicha("tarefa", sessao);
        _repo = repo;
        Subtitulo = _repo.LerConfig("tarefas.subtitulo",
            "Quadro Kanban das atividades do escritório.");

        RecarregarProjetos();
        Carregar();
    }

    /// <summary>
    /// Recarrega a lista do filtro. Chamada pelo módulo de Projetos sempre que
    /// algo muda lá, para que o quadro nunca ofereça um projeto que não existe
    /// mais nem esconda um recém-criado.
    /// </summary>
    public void RecarregarProjetos()
    {
        var escolhidoId = ProjetoFiltrado?.Id ?? Guid.Empty;

        FiltroProjetos.Clear();
        // O identificador vazio representa "todos" — nulo faria a caixa aparecer
        // em branco, como se nada estivesse escolhido.
        FiltroProjetos.Add(new Projeto { Id = Guid.Empty, Nome = "Todos os projetos" });

        foreach (var p in _repo.ListarProjetos())
            FiltroProjetos.Add(p);

        ProjetoFiltrado = FiltroProjetos.FirstOrDefault(p => p.Id == escolhidoId)
                          ?? FiltroProjetos[0];

        Carregar();
    }

    /// <summary>
    /// Chamada pelo módulo de Equipe quando alguém entra, sai ou muda de nome,
    /// para o campo de responsável nunca oferecer quem não existe mais.
    /// </summary>
    public void RecarregarEquipe()
    {
        Edicao?.RecarregarMembros();
        Carregar();
    }

    partial void OnProjetoFiltradoChanged(Projeto? value) => Carregar();

    public void Carregar()
    {
        Colunas.Clear();

        var filtro = ProjetoFiltrado?.Id ?? Guid.Empty;

        // O prazo do cartão vem do mesmo cálculo que desenha o cronograma.
        // É a única forma de as duas telas dizerem a mesma coisa sobre a mesma
        // tarefa sem ninguém precisar gravar nada.
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var plano = Cronograma.Calcular(
            _repo.ListarCronograma().Select(r => r.Tarefa),
            _repo.CarregarCalendario(), hoje);

        var porColuna = _repo.ListarTarefasDoQuadro()
            .Where(d => filtro == Guid.Empty || d.Tarefa.ProjetoId == filtro)
            .Select(d => plano.TryGetValue(d.Tarefa.Id, out var b)
                ? new TarefaViewModel(d, b.Fim, b.Atrasada)
                : new TarefaViewModel(d))
            .GroupBy(t => t.ColunaId)
            .ToDictionary(g => g.Key, g => g.ToList());

        foreach (var c in _repo.ListarColunas())
        {
            var vm = new ColunaViewModel(c.Id, c.Nome, c.Conclui);
            if (porColuna.TryGetValue(c.Id, out var tarefas))
                foreach (var t in tarefas)
                {
                    t.SelecaoMudou = ContarMarcadas;
                    vm.Tarefas.Add(t);
                }
            Colunas.Add(vm);
        }

        TotalAtrasadas = Colunas.SelectMany(c => c.Tarefas).Count(t => t.Atrasada);
        TotalMarcadas = 0;   // os cartões são outros; as marcas de antes não valem
    }

    // ------------------------------------------------------- apagar em lote

    /// <summary>
    /// No modo de seleção o clique no cartão marca em vez de abrir. É o mesmo
    /// quadro, com outro significado para o clique — por isso o aviso na barra
    /// que aparece no topo enquanto ele está ligado.
    /// </summary>
    [ObservableProperty]
    public partial bool Selecionando { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemMarcadas), nameof(TextoMarcadas))]
    public partial int TotalMarcadas { get; set; }

    public bool TemMarcadas => TotalMarcadas > 0;

    public string TextoMarcadas => TotalMarcadas switch
    {
        0 => "Clique nos cartões que quer apagar",
        1 => "1 tarefa marcada",
        _ => $"{TotalMarcadas} tarefas marcadas"
    };

    [RelayCommand]
    private void AlternarSelecao() => Selecionando = !Selecionando;

    partial void OnSelecionandoChanged(bool value)
    {
        if (!value) DesmarcarTudo();
    }

    public void DesmarcarTudo()
    {
        foreach (var t in Colunas.SelectMany(c => c.Tarefas))
            t.Selecionada = false;

        TotalMarcadas = 0;
    }

    private void ContarMarcadas() =>
        TotalMarcadas = Colunas.SelectMany(c => c.Tarefas).Count(t => t.Selecionada);

    public IReadOnlyList<TarefaViewModel> Marcadas =>
        Colunas.SelectMany(c => c.Tarefas).Where(t => t.Selecionada).ToList();

    /// <summary>Apaga de uma vez o que está marcado. Quem pergunta é a tela.</summary>
    public void ExcluirMarcadas()
    {
        var ids = Marcadas.Select(t => t.Id).ToList();
        if (ids.Count == 0) return;

        if (Edicao is { } aberta && ids.Contains(aberta.Id))
        {
            aberta.Encerrar();
            Edicao = null;
        }

        foreach (var id in ids)
            _repo.ExcluirTarefa(id);

        Selecionando = false;
        Carregar();
    }

    // ------------------------------------------------------------ painel lateral

    public void AbrirTarefa(TarefaViewModel cartao)
    {
        Edicao?.Encerrar();

        var tarefa = _repo.ObterTarefa(cartao.Id);
        if (tarefa is null)
        {
            Carregar();
            return;
        }

        // O quadro é recarregado a cada alteração para que o cartão reflita na
        // hora o que foi editado no painel.
        Edicao = new EdicaoTarefaViewModel(tarefa, _repo, RecarregarMantendoPainel, Trava);
        _ = Trava.AbrirAsync(tarefa.Id);
    }

    public void FecharPainel()
    {
        Edicao?.Encerrar();
        Edicao = null;
        _ = Trava.FecharAsync();
    }

    private void RecarregarMantendoPainel()
    {
        var aberta = Edicao;
        Carregar();
        Edicao = aberta;
    }

    [RelayCommand]
    private void ExcluirTarefaAberta()
    {
        if (Edicao is null)
            return;

        var id = Edicao.Id;
        Edicao.Encerrar();
        Edicao = null;

        _repo.ExcluirTarefa(id);
        Carregar();
    }

    // ---------------------------------------------------------------- subtítulo

    public void ConfirmarSubtitulo()
    {
        EditandoSubtitulo = false;

        var texto = Subtitulo.Trim();
        if (string.IsNullOrEmpty(texto))
        {
            Subtitulo = _repo.LerConfig("tarefas.subtitulo",
                "Quadro Kanban das atividades do escritório.");
            return;
        }

        Subtitulo = texto;
        _repo.GravarConfig("tarefas.subtitulo", texto);
    }

    // ------------------------------------------------------------------ colunas

    [RelayCommand]
    private void AdicionarColuna()
    {
        var id = _repo.CriarColuna("Nova coluna");
        var vm = new ColunaViewModel(id, "Nova coluna", false) { Editando = true };
        Colunas.Add(vm);
    }

    /// <summary>
    /// Grava o nome digitado no cabeçalho da coluna. Enter, Esc e clicar fora
    /// chamam este mesmo caminho — nenhum deles descarta o que foi escrito.
    /// </summary>
    public void ConfirmarNomeColuna(ColunaViewModel coluna)
    {
        coluna.Editando = false;

        var nome = coluna.Nome.Trim();
        if (string.IsNullOrEmpty(nome))
        {
            Carregar();
            return;
        }

        coluna.Nome = nome;
        _repo.RenomearColuna(coluna.Id, nome);
    }

    public int ContarTarefas(ColunaViewModel coluna) =>
        _repo.ContarTarefasDaColuna(coluna.Id);

    public void ExcluirColuna(ColunaViewModel coluna)
    {
        if (_repo.ExcluirColunaSeVazia(coluna.Id))
            Colunas.Remove(coluna);
    }

    // ------------------------------------------------------------------ tarefas

    /// <summary>Cria a tarefa digitada no rodapé da coluna.</summary>
    public void AdicionarTarefa(ColunaViewModel coluna)
    {
        var titulo = coluna.NovaTarefa.Trim();
        if (string.IsNullOrEmpty(titulo))
            return;

        // Se o quadro está filtrado, a tarefa nova já nasce naquele projeto.
        var projeto = ProjetoFiltrado is { } escolhido && escolhido.Id != Guid.Empty
            ? escolhido.Id
            : _repo.ListarProjetos().FirstOrDefault()?.Id;

        _repo.CriarTarefa(titulo, coluna.Id, projeto);
        coluna.NovaTarefa = "";
        Carregar();
    }

    /// <summary>Move um cartão para outra coluna.</summary>
    public void MoverTarefa(TarefaViewModel tarefa, ColunaViewModel destino)
    {
        if (tarefa.ColunaId == destino.Id)
            return;

        _repo.MoverTarefa(tarefa.Id, destino.Id, destino.Conclui);
        Carregar();
    }

    public void ExcluirTarefa(TarefaViewModel tarefa)
    {
        if (Edicao?.Id == tarefa.Id)
        {
            Edicao.Encerrar();
            Edicao = null;
        }

        _repo.ExcluirTarefa(tarefa.Id);
        Carregar();
    }
}
