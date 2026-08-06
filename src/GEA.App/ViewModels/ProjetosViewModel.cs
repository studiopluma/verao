using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GEA.Data;

namespace GEA.App.ViewModels;

public partial class ProjetosViewModel : ViewModelBase
{
    private readonly Repositorio _repo;

    /// <summary>Avisa o quadro de tarefas quando a lista de projetos muda.</summary>
    private readonly Action? _aoMudarProjetos;

    public ObservableCollection<ProjetoCardViewModel> Projetos { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemProjetos))]
    public partial int Total { get; set; }

    [ObservableProperty]
    public partial bool MostrarArquivados { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PainelAberto))]
    public partial EdicaoProjetoViewModel? Edicao { get; set; }

    public bool PainelAberto => Edicao is not null;
    public bool TemProjetos => Total > 0;

    public ProjetosViewModel(Repositorio repo, Action? aoMudarProjetos = null)
    {
        _repo = repo;
        _aoMudarProjetos = aoMudarProjetos;
        Carregar();
    }

    public void Carregar()
    {
        Projetos.Clear();

        foreach (var p in _repo.ListarProjetosDoPainel(MostrarArquivados))
            Projetos.Add(new ProjetoCardViewModel(p));

        Total = Projetos.Count;
    }

    partial void OnMostrarArquivadosChanged(bool value) => Carregar();

    [RelayCommand]
    private void NovoProjeto()
    {
        var id = _repo.CriarProjeto("Novo projeto");
        Carregar();
        _aoMudarProjetos?.Invoke();

        var criado = _repo.ObterProjeto(id);
        if (criado is not null)
            Edicao = new EdicaoProjetoViewModel(criado, _repo, RecarregarMantendoPainel);
    }

    public void Abrir(ProjetoCardViewModel cartao)
    {
        Edicao?.Encerrar();

        var projeto = _repo.ObterProjeto(cartao.Id);
        if (projeto is null)
        {
            Carregar();
            return;
        }

        Edicao = new EdicaoProjetoViewModel(projeto, _repo, RecarregarMantendoPainel);
    }

    public void FecharPainel()
    {
        Edicao?.Encerrar();
        Edicao = null;
        _aoMudarProjetos?.Invoke();
    }

    private void RecarregarMantendoPainel()
    {
        var aberto = Edicao;
        Carregar();
        Edicao = aberto;
        _aoMudarProjetos?.Invoke();
    }

    /// <summary>Quantas tarefas ficariam sem projeto se este for excluído.</summary>
    public int ContarTarefas(int projetoId) => _repo.ContarTarefasDoProjeto(projetoId);

    public void Excluir(int projetoId)
    {
        if (Edicao?.Id == projetoId)
        {
            Edicao.Encerrar();
            Edicao = null;
        }

        _repo.ExcluirProjeto(projetoId);
        Carregar();
        _aoMudarProjetos?.Invoke();
    }
}
