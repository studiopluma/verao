using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GEA.Core.Modelos;
using GEA.Data;

namespace GEA.App.ViewModels;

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

    public int Id => _tarefa.Id;

    public List<Projeto> Projetos { get; }
    public List<Membro> Membros { get; }

    public ObservableCollection<ItemChecklistViewModel> Checklist { get; } = [];

    [ObservableProperty]
    public partial string Titulo { get; set; } = "";

    [ObservableProperty]
    public partial string Descricao { get; set; } = "";

    [ObservableProperty]
    public partial Projeto? Projeto { get; set; }

    [ObservableProperty]
    public partial Membro? Responsavel { get; set; }

    [ObservableProperty]
    public partial Prioridade Prioridade { get; set; }

    [ObservableProperty]
    public partial DateTime? Prazo { get; set; }

    [ObservableProperty]
    public partial string NovoItem { get; set; } = "";

    [ObservableProperty]
    public partial string Situacao { get; set; } = "";

    public EdicaoTarefaViewModel(Tarefa tarefa, Repositorio repo, Action aoMudar)
    {
        _tarefa = tarefa;
        _repo = repo;
        _aoMudar = aoMudar;

        Projetos = repo.ListarProjetos();
        Membros = repo.ListarMembros();

        Titulo = tarefa.Titulo;
        Descricao = tarefa.Descricao;
        Projeto = Projetos.FirstOrDefault(p => p.Id == tarefa.ProjetoId);
        Responsavel = Membros.FirstOrDefault(m => m.Id == tarefa.MembroId);
        Prioridade = tarefa.Prioridade;
        Prazo = tarefa.Prazo?.ToDateTime(TimeOnly.MinValue);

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
    partial void OnResponsavelChanged(Membro? value) => Gravar();

    partial void OnPrazoChanged(DateTime? value)
    {
        AtualizarSituacao();
        Gravar();
    }

    [RelayCommand]
    private void LimparPrazo() => Prazo = null;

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
        _tarefa.Prazo = Prazo is { } p ? DateOnly.FromDateTime(p) : null;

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
