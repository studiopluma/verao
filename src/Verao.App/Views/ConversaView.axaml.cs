using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Verao.App.ViewModels;

namespace Verao.App.Views;

public partial class ConversaView : UserControl
{
    private ConversaViewModel? _modelo;

    /// <summary>
    /// Onde a conversa mora. "pagina": a tela inteira do menu (com cabeçalho). "aba": dentro de uma aba do projeto,
    /// sem cabeçalho e ocupando a altura que sobra. "bloco": dentro do painel da tarefa, sem cabeçalho e com altura
    /// limitada (a lista rola dentro dela, e o painel continua rolando por fora).
    /// </summary>
    public static readonly StyledProperty<string> ModoProperty =
        AvaloniaProperty.Register<ConversaView, string>(nameof(Modo), "pagina");

    public string Modo
    {
        get => GetValue(ModoProperty);
        set => SetValue(ModoProperty, value);
    }

    private void AplicarModo()
    {
        var embutida = Modo is "aba" or "bloco";
        Cabecalho.IsVisible = !embutida;
        Raiz.Margin = embutida ? new Thickness(0) : new Thickness(6, 6, 0, 0);
        Entrada.Margin = embutida ? new Thickness(0, 12, 0, 0) : new Thickness(0, 14, 18, 18);
        Lista.Margin = embutida ? new Thickness(0) : new Thickness(0, 0, 18, 0);
        Rolagem.MaxHeight = Modo == "bloco" ? 320 : double.PositiveInfinity;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ModoProperty) AplicarModo();
    }

    public ConversaView()
    {
        InitializeComponent();

        // Em TÚNEL (antes da caixa), e não pelo KeyDown do XAML: uma caixa de várias linhas trata o Enter por conta própria e o
        // marca como tratado, então o KeyDown do XAML (que vem depois) nunca via a tecla — o Enter só pulava a linha.
        Caixa.AddHandler(KeyDownEvent, Caixa_KeyDown, RoutingStrategies.Tunnel);

        // O DataContext chega depois da construção (e pode ser trocado).
        DataContextChanged += (_, _) =>
        {
            if (_modelo is not null) _modelo.ChegouMensagem -= RolarParaOFim;
            _modelo = DataContext as ConversaViewModel;
            if (_modelo is null) return;

            _modelo.ChegouMensagem += RolarParaOFim;

            // O seletor de emojis: o conteúdo é feito aqui, com o DataContext posto à mão.
            _modelo.Seletor.Escolhido -= InserirEmojiNoCursor;
            _modelo.Seletor.Escolhido += InserirEmojiNoCursor;
            BotaoEmoji.Flyout = new Flyout
            {
                Placement = PlacementMode.TopEdgeAlignedLeft,
                Content = new SeletorDeEmojiView { DataContext = _modelo.Seletor },
            };
            if (BotaoEmoji.Flyout is Flyout f) f.Opening += (_, _) => _modelo?.Seletor.Atualizar();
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

    /// <summary>Escreve o emoji onde está o cursor (e deixa o cursor depois dele), e fecha o seletor.</summary>
    private void InserirEmojiNoCursor(string emoji)
    {
        var texto = Caixa.Text ?? "";
        var posicao = Math.Clamp(Caixa.CaretIndex, 0, texto.Length);
        Caixa.Text = texto.Insert(posicao, emoji);
        Caixa.CaretIndex = posicao + emoji.Length;
        BotaoEmoji.Flyout?.Hide();
        Caixa.Focus();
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
