using Avalonia.Controls;
using Verao.App.ViewModels;

namespace Verao.App.Views;

public partial class SolicitacoesView : UserControl
{
    public SolicitacoesView()
    {
        InitializeComponent();

        // O DataContext chega depois da construção (e pode ser trocado).
        DataContextChanged += (_, _) =>
        {
            if (DataContext is SolicitacoesViewModel m)
                m.Confirmar = (titulo, mensagem, confirmar) =>
                    TopLevel.GetTopLevel(this) is Window j
                        ? AvisoDialog.Perguntar(j, titulo, mensagem, confirmar)
                        : Task.FromResult(true);
        };
    }
}
