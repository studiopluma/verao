using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Verao.App.ViewModels;

namespace Verao.App.Views;

public partial class MembroView : UserControl
{
    public MembroView() => InitializeComponent();

    private MembroViewModel? Modelo => DataContext as MembroViewModel;

    private void Ativar_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo is not null) Modelo.Ativo = true;
    }

    private void Desligar_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo is not null) Modelo.Ativo = false;
    }

    private async void TornarAdmin_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo is not null) await Modelo.TornarAdministradorAsync();
    }

    private async void RemoverAdmin_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo is null || TopLevel.GetTopLevel(this) is not Window janela) return;

        // Tirar o acesso muda o que a pessoa vê e faz; confirma antes, com o nome.
        var confirmou = await AvisoDialog.Perguntar(janela,
            $"Remover {Modelo.Nome} como administrador?",
            "A pessoa continua na equipe e com a conta, mas deixa de ver o Financeiro e de gerenciar a equipe. " +
            "Você pode torná-la administradora de novo quando quiser.",
            "Remover");

        if (confirmou) await Modelo.RemoverAdministradorAsync();
    }

    private void Nome_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.ConfirmarNome();
    private void Documento_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.ConfirmarDocumento();
    private void Telefone_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.ConfirmarTelefone();
    private void Cep_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.ConfirmarCep();
    private void Uf_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.ConfirmarUf();
    private void Texto_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.ConfirmarTexto();

    private void Campo_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;

        Modelo?.ConfirmarTudo();
        Focus();
        e.Handled = true;
    }

    private void Observacoes_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;

        Modelo?.ConfirmarTudo();
        Focus();
        e.Handled = true;
    }
}
