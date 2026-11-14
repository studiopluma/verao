using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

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
        Tarefas.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Contagem));
            NotificarMarcadas();
        };
    }

    public string Contagem => Tarefas.Count.ToString();

    // ------------------------------------------------- marcar em lote (apagar)

    public bool TemTarefas => Tarefas.Count > 0;

    /// <summary>Toda tarefa da coluna está marcada (e há ao menos uma).</summary>
    public bool TodasMarcadas => Tarefas.Count > 0 && Tarefas.All(t => t.Selecionada);

    /// <summary>O mesmo botão marca e desmarca: o rótulo diz o que o próximo
    /// clique vai fazer.</summary>
    public string TextoMarcarTodas => TodasMarcadas ? "Desmarcar todas" : "Marcar todas";

    /// <summary>O quadro avisa quando uma marca muda, para o rótulo acompanhar.</summary>
    public void NotificarMarcadas()
    {
        OnPropertyChanged(nameof(TemTarefas));
        OnPropertyChanged(nameof(TodasMarcadas));
        OnPropertyChanged(nameof(TextoMarcarTodas));
    }

    /// <summary>
    /// Marca todas as tarefas desta coluna, ou desmarca se já estiverem todas
    /// marcadas. Só mexe nesta coluna: as marcas das outras ficam como estão,
    /// que é o que permite juntar "tudo de Concluído" com dois cartões soltos
    /// de outra coluna antes de apagar.
    /// </summary>
    [RelayCommand]
    private void AlternarMarcadas()
    {
        var marcar = !TodasMarcadas;
        foreach (var t in Tarefas)
            t.Selecionada = marcar;
    }
}
