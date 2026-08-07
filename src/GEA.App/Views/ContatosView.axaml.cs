using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using GEA.App.ViewModels;

namespace GEA.App.Views;

public partial class ContatosView : UserControl
{
    public ContatosView() => InitializeComponent();

    private ContatosViewModel? Modelo => DataContext as ContatosViewModel;

    private Window? Janela => TopLevel.GetTopLevel(this) as Window;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // Esc volta da ficha para a lista, gravando o que estiver pendente.
        if (e.Key == Key.Escape && Modelo?.EstaEditando == true)
        {
            Modelo.VoltarCommand.Execute(null);
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    private void Linha_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (sender is Border { DataContext: ContatoViewModel contato })
            Modelo?.Abrir(contato);
    }

    private async void Excluir_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo?.Editando is not { } contato || Janela is null)
            return;

        var confirmou = await AvisoDialog.Perguntar(Janela,
            $"Excluir “{contato.Nome}”?",
            "O contato será removido do cadastro. Esta ação não pode ser desfeita.",
            "Excluir");

        if (confirmou)
            Modelo.Excluir(contato);
    }
}
