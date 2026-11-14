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

    private async void Escritorio_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: Verao.Data.Servidor.EscritorioDaConta escritorio } && Vm is not null)
            await Vm.EscolherAsync(escritorio);
    }

    private void NovoEscritorio_Click(object? sender, RoutedEventArgs e) => Vm?.NovoEscritorio(porConvite: false);

    private void Convite_Click(object? sender, RoutedEventArgs e) => Vm?.NovoEscritorio(porConvite: true);

    private void VoltarParaLista_Click(object? sender, RoutedEventArgs e) => Vm?.VoltarParaLista();

    private void OutraConta_Click(object? sender, RoutedEventArgs e) => Vm?.UsarOutraConta();

    private void Esqueci_Click(object? sender, RoutedEventArgs e) => Vm?.EsqueciSenha();

    private void Voltar_Click(object? sender, RoutedEventArgs e) => Vm?.VoltarParaEntrar();

    /// <summary>Enter confirma de qualquer campo — ninguém procura o botão.</summary>
    private async void Campo_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Vm is null) return;
        e.Handled = true;
        await Vm.ConfirmarAsync();
    }
}
