using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using GEA.App.ViewModels;

namespace GEA.App.Views;

public partial class ContatosView : UserControl
{
    public ContatosView()
    {
        InitializeComponent();

        // Mesmo motivo dos outros módulos: clicar num fundo que não aceita
        // foco não dispara LostFocus, então o clique é observado na descida.
        AddHandler(PointerPressedEvent, AoClicarNaTela, RoutingStrategies.Tunnel);
    }

    private ContatosViewModel? Modelo => DataContext as ContatosViewModel;

    private Window? Janela => TopLevel.GetTopLevel(this) as Window;

    private void AoClicarNaTela(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Visual origem && origem.FindAncestorOfType<TextBox>() is not null)
            return;

        // Sem painel lateral, qualquer linha pode estar com edição pendente.
        if (Modelo is null) return;

        foreach (var contato in Modelo.Contatos)
            contato.ConfirmarTudo();
    }

    // ------------------------------------------------- campos da linha

    private static ContatoViewModel? Contato(object? sender) =>
        (sender as Control)?.DataContext as ContatoViewModel;

    private void Nome_LostFocus(object? sender, RoutedEventArgs e) => Contato(sender)?.ConfirmarNome();
    private void Documento_LostFocus(object? sender, RoutedEventArgs e) => Contato(sender)?.ConfirmarDocumento();
    private void Telefone_LostFocus(object? sender, RoutedEventArgs e) => Contato(sender)?.ConfirmarTelefone();
    private void Cep_LostFocus(object? sender, RoutedEventArgs e) => Contato(sender)?.ConfirmarCep();
    private void Uf_LostFocus(object? sender, RoutedEventArgs e) => Contato(sender)?.ConfirmarUf();
    private void Texto_LostFocus(object? sender, RoutedEventArgs e) => Contato(sender)?.ConfirmarTexto();

    /// <summary>
    /// Enter e Esc confirmam e tiram o foco do campo. Tirar o foco é o que faz
    /// o LostFocus de cada campo rodar a sua própria formatação.
    /// </summary>
    private void Campo_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;

        Contato(sender)?.ConfirmarTudo();
        Focus();
        e.Handled = true;
    }

    // ------------------------------------------------------------ excluir

    private async void Excluir_Click(object? sender, RoutedEventArgs e)
    {
        if (Contato(sender) is not { } contato || Modelo is null || Janela is null)
            return;

        var confirmou = await AvisoDialog.Perguntar(Janela,
            $"Excluir “{contato.Nome}”?",
            "O contato será removido do cadastro. Esta ação não pode ser desfeita.",
            "Excluir");

        if (confirmou)
            Modelo.Excluir(contato);
    }
}
