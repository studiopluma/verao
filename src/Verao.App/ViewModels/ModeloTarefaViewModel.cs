using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>
/// Uma linha da lista de tarefas do modelo.
///
/// Grava ao sair do campo, como o resto do aplicativo: sem botão salvar, sem
/// perguntar. O que muda aqui não tem data nem responsável — é a receita.
/// </summary>
public partial class ModeloTarefaViewModel : ViewModelBase
{
    private readonly ModeloTarefa _tarefa;
    private readonly Repositorio _repo;
    private readonly Action _aoMudar;

    /// <summary>Grava assim que a pessoa escolhe, como a prioridade — mas
    /// construir a linha também passa por aqui (para marcar quem já era o
    /// anterior) e isso não pode virar uma gravação. Mesmo truque de
    /// <c>EdicaoTarefaViewModel</c>.</summary>
    private bool _silencioso = true;

    public ModeloTarefaViewModel(ModeloTarefa tarefa, Repositorio repo,
                                 IReadOnlyList<ModeloTarefa> todasDoModelo, Action aoMudar)
    {
        _tarefa = tarefa;
        _repo = repo;
        _aoMudar = aoMudar;

        Etapa = tarefa.Etapa;
        Titulo = tarefa.Titulo;
        Duracao = tarefa.DuracaoDias.ToString();
        Folga = tarefa.FolgaDias.ToString();
        Prioridade = tarefa.Prioridade;

        foreach (var t in Cronograma.CandidatasA(todasDoModelo, tarefa.Id))
            Anteriores.Add(t);
        Anterior = Anteriores.FirstOrDefault(t => t.Id == tarefa.DependeDe);

        foreach (var i in repo.ListarItensDoModelo(tarefa.Id))
            Checklist.Add(new ItemDoModeloViewModel(i, repo, aoMudar));

        _silencioso = false;
    }

    public Guid Id => _tarefa.Id;

    /// <summary>Só tarefas do mesmo template que não fechem um ciclo — a
    /// regra mora em Verao.Core, junto com o cálculo das datas.</summary>
    public ObservableCollection<ModeloTarefa> Anteriores { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemAnterior))]
    public partial ModeloTarefa? Anterior { get; set; }

    public bool TemAnterior => Anterior is not null;

    partial void OnAnteriorChanged(ModeloTarefa? value)
    {
        if (_silencioso) return;

        _tarefa.DependeDe = value?.Id;
        _repo.SalvarTarefaDoModelo(_tarefa);
        _aoMudar();
    }

    [RelayCommand]
    private void LimparAnterior() => Anterior = null;

    [ObservableProperty] public partial string Etapa { get; set; }
    [ObservableProperty] public partial string Titulo { get; set; }
    [ObservableProperty] public partial string Duracao { get; set; }
    [ObservableProperty] public partial string Folga { get; set; }
    [ObservableProperty] public partial Prioridade Prioridade { get; set; }

    public ObservableCollection<ItemDoModeloViewModel> Checklist { get; } = [];

    public bool TemChecklist => Checklist.Count > 0;
    public string ChecklistTexto =>
        Checklist.Count == 1 ? "1 item" : $"{Checklist.Count} itens";

    public bool PrioridadeAlta => Prioridade == Prioridade.Alta;
    public bool PrioridadeMedia => Prioridade == Prioridade.Media;
    public bool PrioridadeBaixa => Prioridade == Prioridade.Baixa;

    /// <summary>Grava o que está na tela. Chamado ao sair de qualquer campo.</summary>
    public void Confirmar()
    {
        var duracao = int.TryParse(Duracao, out var d) && d > 0 ? d : 1;
        var folga = int.TryParse(Folga, out var f) && f >= 0 ? f : 0;

        // Devolve à tela o valor que de fato foi gravado: digitar "abc" na
        // duração e ver "abc" continuar ali é pior que ver o 1.
        Duracao = duracao.ToString();
        Folga = folga.ToString();

        var titulo = Titulo.Trim();
        if (titulo.Length == 0) titulo = "Sem título";
        Titulo = titulo;

        if (_tarefa.Etapa == Etapa.Trim() && _tarefa.Titulo == titulo
            && _tarefa.DuracaoDias == duracao && _tarefa.FolgaDias == folga
            && _tarefa.Prioridade == Prioridade)
            return;

        _tarefa.Etapa = Etapa.Trim();
        _tarefa.Titulo = titulo;
        _tarefa.DuracaoDias = duracao;
        _tarefa.FolgaDias = folga;
        _tarefa.Prioridade = Prioridade;

        _repo.SalvarTarefaDoModelo(_tarefa);
        _aoMudar();
    }

    public void DefinirPrioridade(Prioridade p)
    {
        Prioridade = p;
        OnPropertyChanged(nameof(PrioridadeAlta));
        OnPropertyChanged(nameof(PrioridadeMedia));
        OnPropertyChanged(nameof(PrioridadeBaixa));
        Confirmar();
    }

    public void Excluir()
    {
        _repo.ExcluirTarefaDoModelo(_tarefa.Id);
        _aoMudar();
    }

    public void AdicionarItem(string texto)
    {
        if (texto.Trim().Length == 0) return;
        _repo.AdicionarItemDoModelo(_tarefa.Id, texto.Trim());
        _aoMudar();
    }
}

/// <summary>Um item de conferência dentro de uma tarefa do modelo.</summary>
public partial class ItemDoModeloViewModel : ViewModelBase
{
    private readonly ModeloItem _item;
    private readonly Repositorio _repo;
    private readonly Action _aoMudar;

    public ItemDoModeloViewModel(ModeloItem item, Repositorio repo, Action aoMudar)
    {
        _item = item;
        _repo = repo;
        _aoMudar = aoMudar;
        Texto = item.Texto;
    }

    public Guid Id => _item.Id;

    [ObservableProperty] public partial string Texto { get; set; }

    public void Confirmar()
    {
        var texto = Texto.Trim();
        if (texto.Length == 0 || texto == _item.Texto) return;

        _item.Texto = texto;
        _repo.SalvarItemDoModelo(_item.Id, texto);
    }

    public void Excluir()
    {
        _repo.ExcluirItemDoModelo(_item.Id);
        _aoMudar();
    }
}
