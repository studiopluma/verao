using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Verao.App.ViewModels;

namespace Verao.App.Views;

public partial class CustoFixoView : UserControl
{
    public CustoFixoView() => InitializeComponent();

    // ------------------------------------------------------------ markup

    private void Markup_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is CustoFixoViewModel vm)
            vm.ConfirmarMarkup();
    }

    private void Markup_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;

        if ((sender as Control)?.DataContext is CustoFixoViewModel vm)
            vm.ConfirmarMarkup();

        Focus();
        e.Handled = true;
    }

    // ------------------------------------------------------------ passo 1 — custos fixos

    private void CustoDescricao_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is CustoFixoLinhaViewModel linha)
            linha.ConfirmarDescricao();
    }

    private void CustoValor_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is CustoFixoLinhaViewModel linha)
            linha.ConfirmarValor();
    }

    private void LinhaCusto_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;

        if ((sender as Control)?.DataContext is CustoFixoLinhaViewModel linha)
        {
            linha.ConfirmarDescricao();
            linha.ConfirmarValor();
        }

        Focus();
        e.Handled = true;
    }

    // ------------------------------------------------------------ passo 2 — produtividade

    private void ProdJornada_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ProdutividadeLinhaViewModel linha)
            linha.ConfirmarJornada();
    }

    private void ProdDias_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ProdutividadeLinhaViewModel linha)
            linha.ConfirmarDias();
    }

    private void ProdProdutividade_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ProdutividadeLinhaViewModel linha)
            linha.ConfirmarProdutividade();
    }

    private void ProdValorRemuneracao_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ProdutividadeLinhaViewModel linha)
            linha.ConfirmarValorRemuneracao();
    }

    private void ProdValorRemoto_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ProdutividadeLinhaViewModel linha)
            linha.ConfirmarValorRemoto();
    }

    private void ProdValorPresencial_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ProdutividadeLinhaViewModel linha)
            linha.ConfirmarValorPresencial();
    }

    private void ProdMultiplicador_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ProdutividadeLinhaViewModel linha)
            linha.ConfirmarMultiplicador();
    }

    private void LinhaProd_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;

        if ((sender as Control)?.DataContext is ProdutividadeLinhaViewModel linha)
        {
            linha.ConfirmarJornada();
            linha.ConfirmarDias();
            linha.ConfirmarProdutividade();
            linha.ConfirmarValorRemuneracao();
            linha.ConfirmarValorRemoto();
            linha.ConfirmarValorPresencial();
            linha.ConfirmarMultiplicador();
        }

        Focus();
        e.Handled = true;
    }

    // ------------------------------------------------------------ passo 3 — pedágio

    private void PedagioNome_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is PedagioLinhaViewModel linha)
            linha.ConfirmarNome();
    }

    private void PedagioHoras_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is PedagioLinhaViewModel linha)
            linha.ConfirmarHoras();
    }

    private void LinhaPedagio_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;

        if ((sender as Control)?.DataContext is PedagioLinhaViewModel linha)
        {
            linha.ConfirmarNome();
            linha.ConfirmarHoras();
        }

        Focus();
        e.Handled = true;
    }
}
