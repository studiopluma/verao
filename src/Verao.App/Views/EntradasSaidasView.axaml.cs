using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Verao.App.ViewModels;

namespace Verao.App.Views;

public partial class EntradasSaidasView : UserControl
{
    public EntradasSaidasView()
    {
        InitializeComponent();
    }

    private void Campo_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: LancamentoLinhaViewModel linha })
            linha.Confirmar();
    }

    private void Campo_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (sender is Control { DataContext: LancamentoLinhaViewModel linha })
            linha.Confirmar();
    }

    private void Categoria_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: CategoriaItem categoria })
            categoria.ConfirmarNome();
    }

    private void Categoria_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (sender is Control { DataContext: CategoriaItem categoria })
            categoria.ConfirmarNome();
    }

    private void NovaCategoria_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            (DataContext as EntradasSaidasViewModel)?.AdicionarCategoriaCommand.Execute(null);
    }
}
