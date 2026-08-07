using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using GEA.App.ViewModels;

namespace GEA.App.Views;

public partial class CronogramaView : UserControl
{
    /// <summary>Dia sobre o qual o menu de contexto foi aberto.</summary>
    private DiaViewModel? _diaDoMenu;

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
