using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Verao.App.ViewModels;

namespace Verao.App.Views;

public partial class ConversaView : UserControl
{
    private ConversaViewModel? _modelo;

    public ConversaView()
    {
        InitializeComponent();

        // O DataContext chega depois da construção (e pode ser trocado).
        DataContextChanged += (_, _) =>
        {
            if (_modelo is not null) _modelo.ChegouMensagem -= RolarParaOFim;
            _modelo = DataContext as ConversaViewModel;
            if (_modelo is null) return;

            _modelo.ChegouMensagem += RolarParaOFim;
            _modelo.Confirmar = (titulo, mensagem, confirmar) =>
                TopLevel.GetTopLevel(this) is Window j
                    ? AvisoDialog.Perguntar(j, titulo, mensagem, confirmar)
                    : Task.FromResult(true);
        };

        AttachedToVisualTree += (_, _) =>
        {
            RolarParaOFim();
            Dispatcher.UIThread.Post(() => Caixa.Focus(), DispatcherPriority.Background);
        };
    }

    /// <summary>Depois do desenho, porque a altura nova da lista só existe depois dele.</summary>
    private void RolarParaOFim() =>
        Dispatcher.UIThread.Post(() => Rolagem.ScrollToEnd(), DispatcherPriority.Background);

    /// <summary>Enter envia; Shift+Enter pula a linha (que é o comportamento normal de uma caixa de várias linhas).</summary>
    private void Caixa_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers.HasFlag(KeyModifiers.Shift) || _modelo is null) return;
        e.Handled = true;
        if (_modelo.EnviarCommand.CanExecute(null)) _modelo.EnviarCommand.Execute(null);
    }

    private void Editar_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MensagemItem item } && _modelo is not null)
        {
            _modelo.EditarCommand.Execute(item);
            Caixa.Focus();
            Caixa.CaretIndex = Caixa.Text?.Length ?? 0;
        }
    }

    private void Apagar_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MensagemItem item } && _modelo is not null)
            _ = _modelo.ApagarCommand.ExecuteAsync(item);
    }

    private void Apelido_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Content: string apelido } && _modelo is not null)
        {
            _modelo.MencionarCommand.Execute(apelido);
            BotaoMencionar.Flyout?.Hide();
            Caixa.Focus();
            Caixa.CaretIndex = Caixa.Text?.Length ?? 0;
        }
    }
}
