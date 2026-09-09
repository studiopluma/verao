using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Verao.App.ViewModels;

namespace Verao.App.Views;

public partial class JanelaEntrada : Window
{
    public JanelaEntrada()
    {
        InitializeComponent();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private EntradaViewModel? Vm => DataContext as EntradaViewModel;

    private void TitleBar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void Fechar_Click(object? sender, RoutedEventArgs e) => Close();

    private async void Confirmar_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm is not null) await Vm.ConfirmarAsync();
    }

    private void Alternar_Click(object? sender, RoutedEventArgs e) => Vm?.Alternar();

    private void Esqueci_Click(object? sender, RoutedEventArgs e) => Vm?.EsqueciSenha();

    private void Voltar_Click(object? sender, RoutedEventArgs e) => Vm?.VoltarParaEntrar();

    private void MostrarSenha_Click(object? sender, RoutedEventArgs e) =>
        Vm?.AlternarMostrarSenha();

    /// <summary>Enter confirma de qualquer campo — ninguém procura o botão.</summary>
    private async void Campo_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Vm is null) return;
        e.Handled = true;
        await Vm.ConfirmarAsync();
    }
}
