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

    /// <summary>
    /// Durante o arrasto só a largura da barra muda, sem tocar no banco.
    /// Recarregar a cada movimento destruiria o próprio elemento que está
    /// sendo arrastado, e o arrasto morria depois de um dia.
    /// </summary>
    private void Pega_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_esticando is null || Modelo is null)
            return;

        var x = e.GetPosition(Grade).X;
        var data = Modelo.DataEm(x);

        if (data < _esticando.Inicio)
            data = _esticando.Inicio;

        if (data == _ultimaData)
            return;

        _ultimaData = data;

        var dias = data.DayNumber - _esticando.Inicio.DayNumber + 1;
        _esticando.Largura = dias * CronogramaViewModel.LarguraDia;

        e.Handled = true;
    }

    /// <summary>Ao soltar, grava a duração e a cadeia inteira se reorganiza.</summary>
    private void Pega_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var barra = _esticando;
        var data = _ultimaData;

        _esticando = null;
        e.Pointer.Capture(null);
        e.Handled = true;

        if (barra is not null && Modelo is not null && data != barra.Fim)
            Modelo.RedimensionarAte(barra.Id, data);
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
