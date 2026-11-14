using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Verao.App.ViewModels;

namespace Verao.App.Views;

public partial class SalarioView : UserControl
{
    public SalarioView() => InitializeComponent();

    private static SalarioLinhaViewModel? Modelo(object? sender) =>
        (sender as Control)?.DataContext as SalarioLinhaViewModel;

    private void ChavePix_LostFocus(object? sender, RoutedEventArgs e) => Modelo(sender)?.ConfirmarChavePix();

    private void ChavePix_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape)) return;

        Modelo(sender)?.ConfirmarChavePix();
        Focus();
        e.Handled = true;
    }

    private async void PagamentoFeito_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo(sender) is { } linha) await linha.MarcarPagamentoFeitoAsync();
    }

    private void TipoChave_SelectionChanged(object? sender, SelectionChangedEventArgs e) =>
        Modelo(sender)?.ConfirmarChavePix();
}
