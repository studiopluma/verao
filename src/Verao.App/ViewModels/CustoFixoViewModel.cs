using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>
/// Os quatro passos da Calculadora de Custo Fixo Inicial, dentro do Verão.
/// Só administrador chega aqui — <see cref="FinanceiroViewModel"/> é quem
/// decide isso, esta tela pressupõe que já foi verificado.
///
/// Dado financeiro sensível: nenhum valor daqui sai gravado numa coluna só
/// de leitura — o resultado é sempre recalculado a partir dos itens, para
/// nunca existir um Piso de Venda desatualizado na tela.
/// </summary>
public partial class CustoFixoViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private bool _silencioso = true;

    public ObservableCollection<CustoFixoLinhaViewModel> Custos { get; } = [];
    public ObservableCollection<ProdutividadeLinhaViewModel> Produtividade { get; } = [];
    public ObservableCollection<PedagioLinhaViewModel> Pedagio { get; } = [];

    [ObservableProperty] public partial string MarkupTexto { get; set; } = "";

    [ObservableProperty] public partial string CustoTotalMensalTexto { get; set; } = "";
    [ObservableProperty] public partial string HorasProdutivasTexto { get; set; } = "";
    [ObservableProperty] public partial string VhtTexto { get; set; } = "";
    [ObservableProperty] public partial string HorasPedagioTexto { get; set; } = "";
    [ObservableProperty] public partial string CustoSecoTexto { get; set; } = "";
    [ObservableProperty] public partial string PisoDeVendaTexto { get; set; } = "";

    public CustoFixoViewModel(Repositorio repo)
    {
        _repo = repo;
        Carregar();
    }

    public void Carregar()
    {
        _silencioso = true;

        Custos.Clear();
        foreach (var c in _repo.ListarCustosFixos())
            Custos.Add(new CustoFixoLinhaViewModel(c, _repo, Recalcular, RemoverCusto));

        // Quem está aqui é decidido pela Equipe, não por um botão desta tela:
        // entrar/sair do quadro de Equipe é o que cria e apaga a linha.
        _repo.SincronizarProdutividadeComEquipe();

        Produtividade.Clear();
        foreach (var p in _repo.ListarProdutividade())
            Produtividade.Add(new ProdutividadeLinhaViewModel(p, _repo, Recalcular, RemoverProdutividade));

        Pedagio.Clear();
        foreach (var p in _repo.ListarPedagio())
            Pedagio.Add(new PedagioLinhaViewModel(p, _repo, Recalcular, RemoverPedagio));

        MarkupTexto = Numeros.ComVirgula(_repo.ObterPrecificacaoConfig().Markup, 2);

        _silencioso = false;
        Recalcular();
    }

    [RelayCommand]
    private void NovoCusto()
    {
        var id = _repo.AdicionarCustoFixo("Novo custo");
        Custos.Add(new CustoFixoLinhaViewModel(
            _repo.ListarCustosFixos().First(c => c.Id == id), _repo, Recalcular, RemoverCusto));
        Recalcular();
    }

    [RelayCommand]
    private void NovoPedagio()
    {
        var id = _repo.AdicionarPedagio("Nova tarefa");
        Pedagio.Add(new PedagioLinhaViewModel(
            _repo.ListarPedagio().First(p => p.Id == id), _repo, Recalcular, RemoverPedagio));
        Recalcular();
    }

    private void RemoverCusto(CustoFixoLinhaViewModel linha)
    {
        Custos.Remove(linha);
        Recalcular();
    }

    private void RemoverPedagio(PedagioLinhaViewModel linha)
    {
        Pedagio.Remove(linha);
        Recalcular();
    }

    private void RemoverProdutividade(ProdutividadeLinhaViewModel linha)
    {
        Produtividade.Remove(linha);
        Recalcular();
    }

    public void ConfirmarMarkup()
    {
        if (_silencioso) return;

        var atual = _repo.ObterPrecificacaoConfig().Markup;
        var valor = Numeros.Ler(MarkupTexto, atual);
        if (valor <= 0) valor = atual;

        MarkupTexto = Numeros.ComVirgula(valor, 2);
        _repo.SalvarMarkup(valor);
        Recalcular();
    }

    private void Recalcular()
    {
        var r = _repo.CalcularCustoFixo();

        CustoTotalMensalTexto = Numeros.FormatarMoeda(r.CustoTotalMensal);
        HorasProdutivasTexto = Numeros.FormatarHoras(r.HorasProdutivasMes) + "/mês";
        VhtTexto = Numeros.FormatarMoeda(r.Vht) + "/h";
        HorasPedagioTexto = Numeros.FormatarHoras(r.HorasPedagio);
        CustoSecoTexto = Numeros.FormatarMoeda(r.CustoSeco);
        PisoDeVendaTexto = Numeros.FormatarMoeda(r.PisoDeVenda);
    }
}
