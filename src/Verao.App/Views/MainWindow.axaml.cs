using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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
    }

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
