using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Verao.App.ViewModels;

/// <summary>Uma raia do quadro.</summary>
public partial class ColunaViewModel : ViewModelBase
{
    public Guid Id { get; }
    public bool Conclui { get; }

    [ObservableProperty]
    public partial string Nome { get; set; }

    /// <summary>Verdadeiro enquanto o nome está sendo editado.</summary>
    [ObservableProperty]
    public partial bool Editando { get; set; }

    /// <summary>Texto digitado na caixa de nova tarefa.</summary>
    [ObservableProperty]
    public partial string NovaTarefa { get; set; } = "";

    public ObservableCollection<TarefaViewModel> Tarefas { get; } = [];

    public ColunaViewModel(Guid id, string nome, bool conclui)
    {
        Id = id;
        Nome = nome;
        Conclui = conclui;
        Tarefas.CollectionChanged += (_, _) => OnPropertyChanged(nameof(Contagem));
    }

    public string Contagem => Tarefas.Count.ToString();
}
