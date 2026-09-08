using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Verao.App.ViewModels;

namespace Verao.App.Views;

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

        // O X fica dentro da linha, então o clique nele também chega aqui.
        // Sem esta guarda, excluir abriria a ficha antes de perguntar.
        if (e.Source is Visual origem && origem.FindAncestorOfType<Button>(includeSelf: true) is not null)
            return;

        if (sender is Border { DataContext: ContatoViewModel contato })
            Modelo?.Abrir(contato);
    }

    private async void ExcluirDaLista_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ContatoViewModel contato)
            await PerguntarEExcluir(contato);
    }

    private async void Excluir_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo?.Editando is { } contato)
            await PerguntarEExcluir(contato);
    }

    private async Task PerguntarEExcluir(ContatoViewModel contato)
    {
        if (Modelo is null || Janela is null)
            return;

        var confirmou = await AvisoDialog.Perguntar(Janela,
            $"Excluir “{contato.Nome}”?",
            "O contato será removido do cadastro. Esta ação não pode ser desfeita.",
            "Excluir");

        if (confirmou)
            Modelo.Excluir(contato);
    }
}
