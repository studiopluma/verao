using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Verao.App.Views;

/// <summary>
/// Caixa de aviso do aplicativo. Serve tanto para perguntar antes de uma ação
/// destrutiva quanto para apenas informar por que algo não pode ser feito.
/// </summary>
public partial class AvisoDialog : Window
{
    private bool _resposta;

    public AvisoDialog()
    {
        InitializeComponent();
        KeyDown += AoTeclar;
    }

    private void AoTeclar(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Fechar(false);
        if (e.Key == Key.Enter) Fechar(true);
    }

    private void Confirmar_Click(object? sender, RoutedEventArgs e) => Fechar(true);
    private void Cancelar_Click(object? sender, RoutedEventArgs e) => Fechar(false);

    private void Fechar(bool resposta)
    {
        _resposta = resposta;
        Close(_resposta);
    }

    /// <summary>Define o texto da caixa. Público para permitir pré-visualização.</summary>
    public void Configurar(string titulo, string mensagem,
                           string textoConfirmar = "Apagar", bool comCancelar = true,
                           string textoCancelar = "Cancelar")
    {
        Titulo.Text = titulo;
        Mensagem.Text = mensagem;
        BotaoConfirmar.Content = textoConfirmar;
        BotaoCancelar.IsVisible = comCancelar;
        BotaoCancelar.Content = textoCancelar;
    }

    /// <summary>Pergunta e devolve verdadeiro se o usuário confirmou.</summary>
    public static async Task<bool> Perguntar(
        Window dono, string titulo, string mensagem, string textoConfirmar = "Apagar",
        string textoCancelar = "Cancelar")
    {
        var d = new AvisoDialog();
        d.Configurar(titulo, mensagem, textoConfirmar, textoCancelar: textoCancelar);
        return await d.ShowDialog<bool>(dono);
    }

    /// <summary>Apenas informa. Mostra um único botão.</summary>
    public static async Task Informar(Window dono, string titulo, string mensagem)
    {
        var d = new AvisoDialog();
        d.Configurar(titulo, mensagem, "Entendi", comCancelar: false);
        await d.ShowDialog<bool>(dono);
    }
}
