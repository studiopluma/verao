using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Verao.App.ViewModels;

namespace Verao.App.Views;

/// <summary>Ficha de um contato. Sem botão salvar: cada campo grava ao sair dele.</summary>
public partial class ContatoView : UserControl
{
    public ContatoView() => InitializeComponent();

    private ContatoViewModel? Modelo => DataContext as ContatoViewModel;

    private void Nome_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.ConfirmarNome();
    private void Documento_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.ConfirmarDocumento();
    private void Telefone_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.ConfirmarTelefone();
    private void Cep_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.ConfirmarCep();
    private void Uf_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.ConfirmarUf();
    private void Texto_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.ConfirmarTexto();

    /// <summary>
    /// Enter e Esc confirmam e tiram o foco. Tirar o foco é o que dispara a
    /// formatação própria de cada campo.
    /// </summary>
    private void Campo_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;

        Modelo?.ConfirmarTudo();
        Focus();
        e.Handled = true;
    }

    /// <summary>Nas observações Enter quebra linha, então só Esc confirma.</summary>
    private void Observacoes_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;

        Modelo?.ConfirmarTudo();
        Focus();
        e.Handled = true;
    }
}
