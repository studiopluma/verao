using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Verao.App.ViewModels;

/// <summary>Uma etapa do funil do Acompanhamento (CRM) — mesma ideia de
/// <see cref="ColunaViewModel"/>, mas para leads: sem "Conclui" (o CRM não
/// tem hoje uma etapa especial de "ganho"/"perdido") e sem caixa de "nova
/// tarefa", porque um lead nunca é criado por aqui — só chega do Briefing.</summary>
public partial class ColunaCrmViewModel : ViewModelBase
{
    public Guid Id { get; }

    [ObservableProperty]
    public partial string Nome { get; set; }

    /// <summary>Verdadeiro enquanto o nome está sendo editado.</summary>
    [ObservableProperty]
    public partial bool Editando { get; set; }

    public ObservableCollection<LeadCrmViewModel> Leads { get; } = [];

    public ColunaCrmViewModel(Guid id, string nome)
    {
        Id = id;
        Nome = nome;
        Leads.CollectionChanged += (_, _) => OnPropertyChanged(nameof(Contagem));
    }

    public string Contagem => Leads.Count.ToString();
}
