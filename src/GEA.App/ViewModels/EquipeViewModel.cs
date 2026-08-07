using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GEA.Data;

namespace GEA.App.ViewModels;

public partial class EquipeViewModel : ViewModelBase
{
    private readonly Repositorio _repo;

    /// <summary>Avisa o quadro quando a equipe muda, para o responsável acompanhar.</summary>
    private readonly Action? _aoMudarEquipe;

    public ObservableCollection<MembroViewModel> Membros { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemMembros))]
    public partial int Total { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstaEditando), nameof(MostrandoLista))]
    public partial MembroViewModel? Editando { get; set; }

    public bool EstaEditando => Editando is not null;
    public bool MostrandoLista => Editando is null;
    public bool TemMembros => Total > 0;

    public EquipeViewModel(Repositorio repo, Action? aoMudarEquipe = null)
    {
        _repo = repo;
        _aoMudarEquipe = aoMudarEquipe;
        Carregar();
    }

    public void Carregar()
    {
        Membros.Clear();

        // Desligados continuam à vista aqui, e só somem das listas de escolha.
        foreach (var m in _repo.ListarMembros(incluirInativos: true))
            Membros.Add(new MembroViewModel(m, _repo));

        Total = Membros.Count;
    }

    [RelayCommand]
    private void NovoMembro()
    {
        var id = _repo.CriarMembro();
        Carregar();
        _aoMudarEquipe?.Invoke();

        Editando = Membros.FirstOrDefault(m => m.Id == id);
    }

    public void Abrir(MembroViewModel membro) => Editando = membro;

    [RelayCommand]
    private void Voltar()
    {
        Editando?.ConfirmarTudo();
        Editando = null;
        Carregar();
        _aoMudarEquipe?.Invoke();
    }

    public int ContarTarefas(Guid membroId) => _repo.ContarTarefasDoMembro(membroId);

    public void Excluir(MembroViewModel membro)
    {
        if (Editando?.Id == membro.Id)
            Editando = null;

        _repo.ExcluirMembro(membro.Id);
        Carregar();
        _aoMudarEquipe?.Invoke();
    }
}
