using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using System.Threading.Tasks;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

public partial class ContatosViewModel : ViewModelBase
{
    private readonly Repositorio _repo;

    public ObservableCollection<ContatoViewModel> Contatos { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemContatos), nameof(Resumo))]
    public partial int Total { get; set; }

    [ObservableProperty]
    public partial string Busca { get; set; } = "";

    /// <summary>
    /// Contato aberto na ficha. Nulo significa que a lista está à mostra.
    /// A lista e a ficha são a mesma tela em dois estados, não duas telas.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstaEditando), nameof(MostrandoLista))]
    public partial ContatoViewModel? Editando { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TodosOsPapeis), nameof(SoClientes),
                              nameof(SoFornecedores), nameof(SoColaboradores))]
    public partial PapelContato? PapelFiltrado { get; set; }

    public bool EstaEditando => Editando is not null;
    // Durante a conferência da planilha a lista dá lugar ao painel de importação.
    public bool MostrandoLista => Editando is null && !ImportacaoAberta;

    public bool TemContatos => Total > 0;
    public string Resumo => Total == 1 ? "1 contato" : $"{Total} contatos";

    public bool TodosOsPapeis => PapelFiltrado is null;
    public bool SoClientes => PapelFiltrado == PapelContato.Cliente;
    public bool SoFornecedores => PapelFiltrado == PapelContato.Fornecedor;
    public bool SoColaboradores => PapelFiltrado == PapelContato.Colaborador;

    /// <summary>Quem está com cada ficha. Sem servidor, ninguém trava nada.</summary>
    public TravaDeFicha Trava { get; }

    public ContatosViewModel(Repositorio repo, Sessao? sessao = null)
    {
        _repo = repo;
        Trava = new TravaDeFicha("contato", sessao);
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

        var id = _repo.CriarContato();
        Carregar();

        // Abre a ficha em seguida: um contato novo só tem o nome provisório,
        // então a lista não teria nada de útil para mostrar.
        Editando = Contatos.FirstOrDefault(c => c.Id == id);
    }

    public void Abrir(ContatoViewModel contato)
    {
        Editando = contato;
        _ = Trava.AbrirAsync(contato.Id);
    }

    /// <summary>
    /// Fecha a ficha. Grava o que estiver pendente e recarrega, para que nome
    /// e telefone alterados apareçam já corrigidos na lista.
    /// </summary>
    [RelayCommand]
    private void Voltar()
    {
        Editando?.ConfirmarTudo();
        Editando = null;
        _ = Trava.FecharAsync();
        Carregar();
    }

    public void Excluir(ContatoViewModel contato)
    {
        if (Editando?.Id == contato.Id)
            Editando = null;

        _repo.ExcluirContato(contato.Id);
        Carregar();
    }
}
