using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Verao.App.Tema;

namespace Verao.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // O céu está atrás de todo mundo, inclusive da barra de título, que é
        // quem recebe o mouse na faixa onde as andorinhas voam. Evento de
        // ponteiro sobe para o pai, nunca desce para o irmão de baixo — então
        // é o pai que escuta e repassa.
        Root.PointerMoved += (_, e) => CeuDoTopo?.Apontar(e.GetPosition(CeuDoTopo));
        Root.PointerExited += (_, _) => CeuDoTopo?.Apontar(null);

        // F12 fotografa a tela nas quatro horas do dia. Fica sem botão de
        // propósito: é ferramenta de quem faz o aplicativo, não função de
        // quem o usa. Túnel, e não bolha, para o atalho valer mesmo com o
        // foco dentro de um campo de texto.
        AddHandler(KeyDownEvent, Previa_Atalho, RoutingStrategies.Tunnel);

        // Quem pergunta é o modelo; quem sabe onde está o cursor é a janela.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ViewModels.MainViewModel modelo)
                modelo.CampoDeTextoComCursor = CampoDeTextoTemCursor;
        };

        // Sair de um campo grava (cada tela cuida do seu), e só depois disso a
        // atualização que ficou esperando pode refazer a lista. "Background"
        // garante essa ordem: os gravadores rodam antes deste Post.
        AddHandler(LostFocusEvent, (_, e) =>
        {
            if (e.Source is TextBox)
                Dispatcher.UIThread.Post(
                    () => (DataContext as ViewModels.MainViewModel)?.RecarregarSeAdiado(),
                    DispatcherPriority.Background);
        }, RoutingStrategies.Bubble, handledEventsToo: true);

        IniciarVigiaDoCampo();
    }

    /// <summary>
    /// Quanto tempo um campo de texto pode ficar parado, com o cursor dentro,
    /// antes de o Verão tirar a pessoa dele. Existe porque a atualização da
    /// tela espera enquanto há cursor num campo: sem este limite, quem deixa o
    /// cursor parado e sai do computador ficaria com a tela desatualizada.
    /// </summary>
    public static readonly TimeSpan TempoParado = TimeSpan.FromMinutes(2);

    /// <summary>O relógio é trocável só para o teste conseguir "passar" dois minutos.</summary>
    public Func<DateTime> Relogio { get; set; } = () => DateTime.UtcNow;

    private DateTime _ultimaAtividade;
    private DispatcherTimer? _vigiaDoCampo;

    /// <summary>
    /// Conta a partir da última tecla — e não de quando a pessoa entrou no
    /// campo —, senão quem escreve um texto longo seria tirado dele no meio
    /// da digitação.
    /// </summary>
    private void IniciarVigiaDoCampo()
    {
        _ultimaAtividade = Relogio();

        void Atividade(object? _, RoutedEventArgs e) => _ultimaAtividade = Relogio();
        AddHandler(KeyDownEvent, Atividade, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(TextInputEvent, Atividade, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(GotFocusEvent, Atividade, RoutingStrategies.Bubble, handledEventsToo: true);

        _vigiaDoCampo = new DispatcherTimer(TimeSpan.FromSeconds(5), DispatcherPriority.Background,
            (_, _) => VerificarCampoParado());
        Opened += (_, _) => _vigiaDoCampo.Start();
        Closed += (_, _) => _vigiaDoCampo.Stop();
    }

    /// <summary>
    /// Passados dois minutos sem digitar, grava o que estiver no campo como se
    /// fosse Enter e tira o cursor — mesmo sem novidade de outro computador.
    /// </summary>
    public void VerificarCampoParado()
    {
        if (FocusManager?.GetFocusedElement() is not TextBox { IsReadOnly: false } campo) return;
        if (Relogio() - _ultimaAtividade < TempoParado) return;

        // O Enter de verdade faz o que cada tela já sabe fazer com ele
        // (gravar, e em algumas, passar o foco adiante). Em campo de várias
        // linhas o Enter seria um parágrafo novo no texto, então ali quem grava
        // é a saída do campo, logo abaixo.
        if (!campo.AcceptsReturn)
            campo.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = KeyDownEvent,
                Key = Key.Enter,
                Source = campo
            });

        // O foco vai para o painel de fundo, que não é campo nem botão: a
        // saída do campo grava (cada tela cuida disso) e nada ganha o cursor.
        Root.Focusable = true;
        Root.Focus();
    }

    /// <summary>Campo somente de leitura não conta: não se digita nele.</summary>
    public bool CampoDeTextoTemCursor()
        => FocusManager?.GetFocusedElement() is TextBox { IsReadOnly: false };

    private async void Previa_Atalho(object? remetente, KeyEventArgs e)
    {
        if (e.Key != Key.F12) return;
        e.Handled = true;

        try
        {
            var quantas = await Previa.GerarAsync(this);
            await AvisoDialog.Informar(this, "Prévia gerada",
                $"Saíram {quantas} imagens da tela de agora, uma por momento do dia, " +
                $"em {Previa.Pasta}.");
        }
        catch (Exception erro)
        {
            await AvisoDialog.Informar(this, "Não consegui gerar a prévia", erro.Message);
        }
    }

    /// <summary>
    /// Com a área do cliente estendida até as bordas, o Windows deixa parte da
    /// janela fora da tela quando ela é maximizada. OffScreenMargin compensa isso.
    /// </summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == OffScreenMarginProperty && Root is not null)
            Root.Margin = OffScreenMargin;
    }

    private void TitleBar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        BeginMoveDrag(e);
    }

    private void Minimize_Click(object? sender, RoutedEventArgs e)
        => WindowState = WindowState.Minimized;

    private void Maximize_Click(object? sender, RoutedEventArgs e)
        => ToggleMaximize();

    private void Close_Click(object? sender, RoutedEventArgs e)
        => Close();

    private void ToggleMaximize()
        => WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
}
