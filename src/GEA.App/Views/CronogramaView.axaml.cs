using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using GEA.App.ViewModels;

namespace GEA.App.Views;

public partial class CronogramaView : UserControl
{
    /// <summary>Dia sobre o qual o menu de contexto foi aberto.</summary>
    private DiaViewModel? _diaDoMenu;

    /// <summary>Barra sendo esticada, e a última data já aplicada.</summary>
    private BarraViewModel? _esticando;
    private DateOnly _ultimaData;

    public CronogramaView() => InitializeComponent();

    private CronogramaViewModel? Modelo => DataContext as CronogramaViewModel;

    private void Dia_ContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is Border { DataContext: DiaViewModel dia })
            _diaDoMenu = dia;
    }

    private void AlternarDia_Click(object? sender, RoutedEventArgs e)
    {
        if (_diaDoMenu is { } dia)
            Modelo?.AlternarDiaSemTrabalho(dia);
    }

    // ------------------------------------------------ esticar a barra

    private void Pega_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border { DataContext: BarraViewModel barra } pega)
            return;

        _esticando = barra;
        _ultimaData = barra.Fim;
        e.Pointer.Capture(pega);
        e.Handled = true;   // não deixa virar clique de abrir a tarefa
    }

    private void Pega_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_esticando is null || Modelo is null)
            return;

        // A posição é medida na área do gráfico, não na barra, porque é ela
        // que corresponde à régua de dias.
        var x = e.GetPosition(Grade).X;
        var data = Modelo.DataEm(x);

        if (data == _ultimaData || data < _esticando.Inicio)
            return;

        _ultimaData = data;
        Modelo.RedimensionarAte(_esticando.Id, data);

        // Recarregar troca os objetos: reencontra a barra para continuar.
        _esticando = Modelo.Barras.FirstOrDefault(b => b.Id == _esticando.Id);
        e.Handled = true;
    }

    private void Pega_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _esticando = null;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    /// <summary>
    /// Clicar numa barra leva ao quadro com a tarefa aberta. O cronograma
    /// mostra o plano; editar continua acontecendo num lugar só.
    /// </summary>
    private void Barra_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (sender is Border { DataContext: BarraViewModel barra }
            && TopLevel.GetTopLevel(this) is Window { DataContext: MainViewModel principal })
        {
            principal.AbrirTarefaNoQuadro(barra.Id);
        }
    }
}
