using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Input;
using GEA.App.ViewModels;

namespace GEA.App.Views;

public partial class CronogramaView : UserControl
{
    public CronogramaView() => InitializeComponent();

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
