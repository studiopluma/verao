using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Verao.App.Views;

/// <summary>
/// A pergunta que aparece DEPOIS de entrar, quando o aplicativo abriu e achou
/// alterações feitas antes que nunca chegaram ao servidor (internet caiu, o
/// programa foi fechado no meio). Antes isso travava o login; agora o app abre e
/// a decisão é da pessoa.
///
/// Esc e fechar a janela significam "decidir depois", NUNCA "descartar": numa
/// pergunta em que um dos lados perde trabalho, a tecla de escape não pode ser
/// um dos lados. Enter também não escolhe nada, pelo mesmo motivo.
/// </summary>
public partial class SobrasDialog : Window
{
    /// <summary>"enviar", "descartar" ou "depois".</summary>
    public const string Enviar = "enviar", Descartar = "descartar", Depois = "depois";

    private string _resposta = Depois;

    public SobrasDialog()
    {
        InitializeComponent();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Fechar(Depois); };
        // Fechar pelo X ou por Alt+F4 devolve nulo, que quem chama trata como "depois".
    }

    /// <summary>Define o texto. Público para permitir pré-visualização.</summary>
    public void Configurar(int quantidade)
    {
        Mensagem.Text = quantidade == 1
            ? "Quando o Verão abriu, havia 1 alteração feita neste computador que ainda não tinha chegado "
              + "ao servidor (por exemplo, a internet caiu, ou o programa foi fechado no meio)."
            : $"Quando o Verão abriu, havia {quantidade} alterações feitas neste computador que ainda não "
              + "tinham chegado ao servidor (por exemplo, a internet caiu, ou o programa foi fechado no meio).";
    }

    private void Enviar_Click(object? sender, RoutedEventArgs e) => Fechar(Enviar);
    private void Descartar_Click(object? sender, RoutedEventArgs e) => Fechar(Descartar);
    private void Depois_Click(object? sender, RoutedEventArgs e) => Fechar(Depois);

    private void Fechar(string resposta)
    {
        _resposta = resposta;
        Close(_resposta);
    }

    /// <summary>Pergunta e devolve "enviar", "descartar" ou "depois".</summary>
    public static async Task<string> Perguntar(Window dono, int quantidade)
    {
        var d = new SobrasDialog();
        d.Configurar(quantidade);
        return await d.ShowDialog<string?>(dono) ?? Depois;
    }
}
