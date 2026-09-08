using CommunityToolkit.Mvvm.ComponentModel;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>
/// Um subitem da tarefa. Grava sozinho: marcar a caixa ou sair do texto
/// já persiste, sem botão de salvar.
/// </summary>
public partial class ItemChecklistViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly Action _aoMudar;

    public Guid Id { get; }

    [ObservableProperty]
    public partial string Texto { get; set; }

    [ObservableProperty]
    public partial bool Feito { get; set; }

    public ItemChecklistViewModel(ItemChecklist item, Repositorio repo, Action aoMudar)
    {
        _repo = repo;
        _aoMudar = aoMudar;
        Id = item.Id;
        Texto = item.Texto;
        Feito = item.Feito;
    }

    /// <summary>Marcar e desmarcar grava na hora, porque é um clique só.</summary>
    partial void OnFeitoChanged(bool value)
    {
        _repo.SalvarItemChecklist(Id, Texto, value);
        _aoMudar();
    }

    /// <summary>Chamado ao sair do campo de texto.</summary>
    public void ConfirmarTexto()
    {
        var texto = Texto.Trim();
        if (string.IsNullOrEmpty(texto))
            return;

        Texto = texto;
        _repo.SalvarItemChecklist(Id, texto, Feito);
        _aoMudar();
    }
}
