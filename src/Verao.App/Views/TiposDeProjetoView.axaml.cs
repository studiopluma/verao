using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Verao.App.ViewModels;

namespace Verao.App.Views;

public partial class TiposDeProjetoView : UserControl
{
    public TiposDeProjetoView() => InitializeComponent();

    // ------------------------------------------------------------ catálogo de tipos

    private void Nome_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is TipoProjetoLinhaViewModel linha)
            linha.ConfirmarNome();
    }

    private void Fator_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is TipoProjetoLinhaViewModel linha)
            linha.ConfirmarFator();
    }

    private void AreaDireta_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is TipoProjetoLinhaViewModel linha)
            linha.ConfirmarAreaDireta();
    }

    private void AreaSlider_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is TipoProjetoLinhaViewModel linha)
            linha.ConfirmarAreaSlider();
    }

    private void QuantidadeTipologias_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is TipoProjetoLinhaViewModel linha)
            linha.ConfirmarQuantidadeTipologias();
    }

    private void Excluir_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is TipoProjetoLinhaViewModel linha)
            linha.ExcluirCommand.Execute(null);
    }

    private void Campo_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;

        if ((sender as Control)?.DataContext is TipoProjetoLinhaViewModel linha)
        {
            linha.ConfirmarNome();
            linha.ConfirmarFator();
            linha.ConfirmarAreaDireta();
            linha.ConfirmarAreaSlider();
            linha.ConfirmarQuantidadeTipologias();
        }

        Focus();
        e.Handled = true;
    }

    // ------------------------------------------------------------ ambientes

    private void AmbienteNome_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is AmbienteLinhaViewModel linha)
            linha.ConfirmarNome();
    }

    private void AmbienteArea_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is AmbienteLinhaViewModel linha)
            linha.ConfirmarArea();
    }

    private void Ambiente_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;

        if ((sender as Control)?.DataContext is AmbienteLinhaViewModel linha)
        {
            linha.ConfirmarNome();
            linha.ConfirmarArea();
        }

        Focus();
        e.Handled = true;
    }
}
