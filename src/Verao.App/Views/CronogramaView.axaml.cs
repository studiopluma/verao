using Avalonia.Controls;
using Avalonia.Input;
using Verao.App.ViewModels;

namespace Verao.App.Views;

/// <summary>
/// A tela de Cronograma: cabeçalho, recorte de tempo, filtro e o painel de
/// edição. O gráfico e os gestos sobre ele vivem em <see cref="Gantt"/>.
/// </summary>
public partial class CronogramaView : UserControl
{
    public CronogramaView()
    {
        InitializeComponent();
        Painel.Fechou += () => Modelo?.FecharPainel();
        Painel.Excluiu += id => Modelo?.ExcluirTarefa(id);
    }

    private CronogramaViewModel? Modelo => DataContext as CronogramaViewModel;

    private void Veu_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        Modelo?.FecharPainel();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Modelo?.PainelAberto == true)
        {
            Modelo.FecharPainel();
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }
}
