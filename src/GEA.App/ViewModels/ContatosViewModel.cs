using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GEA.Core.Modelos;
using GEA.Data;

namespace GEA.App.ViewModels;

public partial class ContatosViewModel : ViewModelBase
{
    private readonly Repositorio _repo;

    public ObservableCollection<ContatoViewModel> Contatos { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemContatos), nameof(Resumo))]
    public partial int Total { get; set; }

    [ObservableProperty]
    public partial string Busca { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TodosOsPapeis), nameof(SoClientes),
                              nameof(SoFornecedores), nameof(SoColaboradores))]
    public partial PapelContato? PapelFiltrado { get; set; }

    public bool TemContatos => Total > 0;
    public string Resumo => Total == 1 ? "1 contato" : $"{Total} contatos";

    public bool TodosOsPapeis => PapelFiltrado is null;
    public bool SoClientes => PapelFiltrado == PapelContato.Cliente;
    public bool SoFornecedores => PapelFiltrado == PapelContato.Fornecedor;
    public bool SoColaboradores => PapelFiltrado == PapelContato.Colaborador;

    public ContatosViewModel(Repositorio repo)
    {
        _repo = repo;
        Carregar();
    }

    public void Carregar()
    {
        Contatos.Clear();

        foreach (var c in _repo.ListarContatos(Busca, PapelFiltrado))
            Contatos.Add(new ContatoViewModel(c, _repo));

        Total = Contatos.Count;
    }

    partial void OnBuscaChanged(string value) => Carregar();
    partial void OnPapelFiltradoChanged(PapelContato? value) => Carregar();

    [RelayCommand]
    private void FiltrarPapel(string qual)
    {
        PapelFiltrado = qual switch
        {
            "cliente" => PapelContato.Cliente,
            "fornecedor" => PapelContato.Fornecedor,
            "colaborador" => PapelContato.Colaborador,
            _ => null
        };
    }

    [RelayCommand]
    private void LimparBusca() => Busca = "";

    [RelayCommand]
    private void NovoContato()
    {
        // Um contato novo aparece no topo mesmo com busca ativa: limpar o
        // filtro evita a sensação de que o botão não fez nada.
        Busca = "";
        PapelFiltrado = null;

        _repo.CriarContato();
        Carregar();
    }

    public void Excluir(ContatoViewModel contato)
    {
        _repo.ExcluirContato(contato.Id);
        Carregar();
    }
}
