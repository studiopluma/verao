using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>
/// Painel de edição de uma tarefa. Não existe botão salvar: cada campo grava
/// ao perder o foco ou ao mudar de valor. Fechar o painel nunca perde nada.
/// </summary>
public partial class EdicaoTarefaViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly Tarefa _tarefa;
    private readonly Action _aoMudar;

    /// <summary>
    /// Enquanto verdadeiro, mudanças de campo não gravam. Vale na carga inicial
    /// e depois que o painel é encerrado — sem isso, ao fechar o painel os
    /// seletores perdem a lista de opções, limpam a seleção sozinhos, e essa
    /// limpeza seria gravada por cima do que o usuário havia escolhido.
    /// </summary>
    private bool _silencioso = true;

    public Guid Id => _tarefa.Id;

    public List<Projeto> Projetos { get; }

    /// <summary>Integrantes oferecidos na busca do responsável.</summary>
    public ObservableCollection<Membro> Membros { get; } = [];

    public ObservableCollection<ItemChecklistViewModel> Checklist { get; } = [];

    [ObservableProperty]
    public partial string Titulo { get; set; } = "";

    [ObservableProperty]
    public partial string Descricao { get; set; } = "";

    [ObservableProperty]
    public partial Projeto? Projeto { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResponsavelVinculado), nameof(PodeCriarMembro),
                              nameof(SituacaoResponsavel))]
    public partial Membro? Responsavel { get; set; }

    /// <summary>
    /// Texto digitado no campo de responsável. Pode ser alguém da equipe ou um
    /// nome solto, do mesmo jeito que o cliente no painel de projeto.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeCriarMembro), nameof(SituacaoResponsavel))]
    public partial string TextoResponsavel { get; set; } = "";

    [ObservableProperty]
    public partial Prioridade Prioridade { get; set; }

    [ObservableProperty]
    public partial DateTime? Prazo { get; set; }

    /// <summary>Início planejado. Fica desabilitado quando há tarefa anterior.</summary>
    [ObservableProperty]
    public partial DateTime? Inicio { get; set; }

    [ObservableProperty]
    public partial string Duracao { get; set; } = "1";

    /// <summary>Tarefas do mesmo projeto que podem vir antes desta.</summary>
    public ObservableCollection<Tarefa> Anteriores { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemAnterior), nameof(SemAnterior))]
    public partial Tarefa? Anterior { get; set; }

    public bool TemAnterior => Anterior is not null;
    public bool SemAnterior => Anterior is null;

    [ObservableProperty]
    public partial string NovoItem { get; set; } = "";

    [ObservableProperty]
    public partial string Situacao { get; set; } = "";

    /// <summary>
    /// Quem está com esta tarefa. Vem de fora porque quem pede e devolve a
    /// ficha é a tela do quadro, não o painel.
    /// </summary>
    public TravaDeFicha? Trava { get; }

    public EdicaoTarefaViewModel(Tarefa tarefa, Repositorio repo, Action aoMudar,
                                 TravaDeFicha? trava = null, ConversaViewModel? conversa = null)
    {
        Conversa = conversa;
        // O prazo é somente leitura na tela porque é consequência do plano.
        // Aqui ele é recalculado como no quadro e no cronograma, em vez de
        // vir do banco: um valor guardado envelheceria sozinho.
        var planoDeHoje = Cronograma.Calcular(
            repo.ListarCronograma().Select(r => r.Tarefa),
            repo.CarregarCalendario(),
            DateOnly.FromDateTime(DateTime.Today));

        Trava = trava;
        _tarefa = tarefa;
        _repo = repo;
        _aoMudar = aoMudar;

        Projetos = repo.ListarProjetos();
        RecarregarMembros();

        Titulo = tarefa.Titulo;
        Descricao = tarefa.Descricao;
        Projeto = Projetos.FirstOrDefault(p => p.Id == tarefa.ProjetoId);
        Responsavel = Membros.FirstOrDefault(m => m.Id == tarefa.MembroId);
        TextoResponsavel = Responsavel?.Nome ?? "";
        Prioridade = tarefa.Prioridade;
        Prazo = (planoDeHoje.TryGetValue(tarefa.Id, out var minha) ? minha.Fim : tarefa.Prazo)
                ?.ToDateTime(TimeOnly.MinValue);
        Inicio = tarefa.Inicio?.ToDateTime(TimeOnly.MinValue);
        Duracao = Math.Max(1, tarefa.DuracaoDias).ToString();

        RecarregarAnteriores();
        Anterior = Anteriores.FirstOrDefault(t => t.Id == tarefa.DependeDe);

        foreach (var item in repo.ListarChecklist(tarefa.Id))
            Checklist.Add(new ItemChecklistViewModel(item, repo, aoMudar));

        AtualizarSituacao();
        _silencioso = false;
    }

    // ------------------------------------------------------------ prioridade

    public bool PrioridadeBaixa => Prioridade == Prioridade.Baixa;
    public bool PrioridadeMedia => Prioridade == Prioridade.Media;
    public bool PrioridadeAlta => Prioridade == Prioridade.Alta;

    [RelayCommand]
    private void DefinirPrioridade(string nivel)
    {
        Prioridade = nivel switch
        {
            "baixa" => Prioridade.Baixa,
            "alta" => Prioridade.Alta,
            _ => Prioridade.Media
        };
    }

    partial void OnPrioridadeChanged(Prioridade value)
    {
        OnPropertyChanged(nameof(PrioridadeBaixa));
        OnPropertyChanged(nameof(PrioridadeMedia));
        OnPropertyChanged(nameof(PrioridadeAlta));
        Gravar();
    }

    // ---------------------------------------- campos que gravam ao mudar

    partial void OnProjetoChanged(Projeto? value) => Gravar();
    partial void OnResponsavelChanged(Membro? value)
    {
        if (value is not null)
            TextoResponsavel = value.Nome;

        Gravar();
    }

    public bool ResponsavelVinculado => Responsavel is not null;

    public bool PodeCriarMembro =>
        !string.IsNullOrWhiteSpace(TextoResponsavel) && Responsavel is null;

    public string SituacaoResponsavel => Responsavel is not null
        ? "integrante da equipe"
        : string.IsNullOrWhiteSpace(TextoResponsavel)
            ? ""
            : "não está na equipe";

    /// <summary>Fecha o campo de responsável, aceitando nome digitado por extenso.</summary>
    public void ConfirmarResponsavel()
    {
        TextoResponsavel = TextoResponsavel.Trim();

        Responsavel ??= Membros.FirstOrDefault(
            m => string.Equals(m.Nome, TextoResponsavel, StringComparison.CurrentCultureIgnoreCase));

        if (string.IsNullOrEmpty(TextoResponsavel))
            Responsavel = null;

        Gravar();
    }

    /// <summary>
    /// Cadastra o nome digitado como integrante e já o atribui. Evita sair da
    /// tarefa no meio da distribuição do trabalho.
    /// </summary>
    [RelayCommand]
    private void CriarMembroResponsavel()
    {
        var nome = TextoResponsavel.Trim();
        if (string.IsNullOrEmpty(nome))
            return;

        var id = _repo.CriarMembro(nome);
        RecarregarMembros();
        Responsavel = Membros.FirstOrDefault(m => m.Id == id);
    }

    /// <summary>Chamado quando a equipe muda em outro módulo.</summary>
    public void RecarregarMembros()
    {
        var atual = Responsavel?.Id;

        Membros.Clear();
        foreach (var m in _repo.ListarMembros())
            Membros.Add(m);

        if (atual is { } id)
            Responsavel = Membros.FirstOrDefault(m => m.Id == id) ?? Responsavel;
    }

    partial void OnPrazoChanged(DateTime? value)
    {
        AtualizarSituacao();
        Gravar();
    }

    [RelayCommand]
    private void LimparPrazo() => Prazo = null;

    partial void OnInicioChanged(DateTime? value) => Gravar();

    [RelayCommand]
    private void LimparInicio() => Inicio = null;

    partial void OnAnteriorChanged(Tarefa? value) => Gravar();

    [RelayCommand]
    private void LimparAnterior() => Anterior = null;

    /// <summary>
    /// A duração é digitada como texto para não brigar com o campo enquanto se
    /// apaga um número. Valores inválidos voltam a um dia.
    /// </summary>
    public void ConfirmarDuracao()
    {
        var dias = int.TryParse(Duracao.Trim(), out var n) && n > 0 ? n : 1;
        Duracao = dias.ToString();
        Gravar();
    }

    /// <summary>
    /// Só entram tarefas do mesmo projeto que não fechem um ciclo. A regra
    /// mora em Verao.Core, junto com o cálculo das datas.
    /// </summary>
    private void RecarregarAnteriores()
    {
        var atual = Anterior?.Id;

        Anteriores.Clear();
        foreach (var t in Cronograma.CandidatasA(_repo.ListarTarefasParaCronograma(), _tarefa.Id))
            Anteriores.Add(t);

        if (atual is { } id)
            Anterior = Anteriores.FirstOrDefault(t => t.Id == id);
    }

    // ------------------------------------- campos que gravam ao sair do foco

    public void ConfirmarTitulo()
    {
        var texto = Titulo.Trim();
        if (string.IsNullOrEmpty(texto))
        {
            Titulo = _tarefa.Titulo;
            return;
        }

        Titulo = texto;
        Gravar();
    }

    public void ConfirmarDescricao() => Gravar();

    // ------------------------------------------------------------- checklist

    [RelayCommand]
    private void AdicionarItem()
    {
        var texto = NovoItem.Trim();
        if (string.IsNullOrEmpty(texto))
            return;

        var id = _repo.AdicionarItemChecklist(Id, texto);
        Checklist.Add(new ItemChecklistViewModel(
            new ItemChecklist { Id = id, TarefaId = Id, Texto = texto },
            _repo, _aoMudar));

        NovoItem = "";
        _aoMudar();
    }

    /// <summary>O texto da pergunta de exclusão, com o aviso das horas se houver.</summary>
    public string TextoDeExclusao() => AvisoDeExclusao.Texto(_repo, [Id]);

    /// <summary>
    /// Relê o checklist do banco. Usado quando algo mudou os itens por fora
    /// do painel (a tarefa foi arrastada para a coluna que conclui e o
    /// checklist foi todo marcado): sem isto o painel aberto continuaria
    /// mostrando as caixas vazias.
    /// </summary>
    public void RecarregarChecklist()
    {
        Checklist.Clear();
        foreach (var item in _repo.ListarChecklist(Id))
            Checklist.Add(new ItemChecklistViewModel(item, _repo, _aoMudar));
    }

    [RelayCommand]
    private void ExcluirItem(ItemChecklistViewModel item)
    {
        _repo.ExcluirItemChecklist(item.Id);
        Checklist.Remove(item);
        _aoMudar();
    }

    // ------------------------------------------------------------ encerramento

    /// <summary>
    /// Chamado antes de o painel sumir. Grava o que estiver pendente e depois
    /// ignora qualquer eco vindo dos controles sendo desmontados.
    /// </summary>
    /// <summary>A conversa desta tarefa (os comentários). Nula onde o painel não conhece quem está logado.</summary>
    public ConversaViewModel? Conversa { get; }

    public bool TemConversa => Conversa is not null;

    public void Encerrar()
    {
        ConfirmarTudo();
        _silencioso = true;
    }

    /// <summary>
    /// Confirma todos os campos de texto de uma vez. Regravar o mesmo valor é
    /// inofensivo, então não precisamos rastrear qual campo foi alterado.
    /// </summary>
    public void ConfirmarTudo()
    {
        if (_silencioso)
            return;

        ConfirmarTitulo();
        ConfirmarDescricao();
        ConfirmarDuracao();

        foreach (var item in Checklist)
            item.ConfirmarTexto();
    }

    // -------------------------------------------------- ordem do checklist

    /// <summary>Move um item para a posição de outro e regrava a ordem.</summary>
    public void MoverItem(ItemChecklistViewModel arrastado, ItemChecklistViewModel alvo)
    {
        if (ReferenceEquals(arrastado, alvo))
            return;

        var de = Checklist.IndexOf(arrastado);
        var para = Checklist.IndexOf(alvo);
        if (de < 0 || para < 0)
            return;

        Checklist.Move(de, para);
        _repo.ReordenarChecklist(Checklist.Select(i => i.Id));
        _aoMudar();
    }

    // ----------------------------------------------------------------- apoio

    private void Gravar()
    {
        if (_silencioso)
            return;

        _tarefa.Titulo = Titulo;
        _tarefa.Descricao = Descricao;
        _tarefa.ProjetoId = Projeto?.Id;
        _tarefa.MembroId = Responsavel?.Id;
        _tarefa.Prioridade = Prioridade;
        _tarefa.Inicio = Inicio is { } i ? DateOnly.FromDateTime(i) : null;
        _tarefa.DuracaoDias = int.TryParse(Duracao, out var dias) && dias > 0 ? dias : 1;
        _tarefa.DependeDe = Anterior?.Id;

        _repo.SalvarTarefa(_tarefa);
        _aoMudar();
    }

    private void AtualizarSituacao()
    {
        if (_tarefa.ConcluidaEm is not null)
        {
            Situacao = "Concluída";
            return;
        }

        if (Prazo is not { } p)
        {
            Situacao = "Sem prazo";
            return;
        }

        var dias = DateOnly.FromDateTime(p).DayNumber
                 - DateOnly.FromDateTime(DateTime.Today).DayNumber;

        Situacao = dias switch
        {
            < 0 => $"Atrasada em {-dias} " + (-dias == 1 ? "dia" : "dias"),
            0 => "Vence hoje",
            1 => "Vence amanhã",
            _ => $"Vence em {dias} dias"
        };
    }
}
