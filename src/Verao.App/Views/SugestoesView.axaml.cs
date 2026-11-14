using Avalonia.Controls;
using Verao.App.ViewModels;

namespace Verao.App.Views;

public partial class SugestoesView : UserControl
{
    public SugestoesView()
    {
        InitializeComponent();

        // O DataContext chega depois da construção (e pode ser trocado).
        DataContextChanged += (_, _) =>
        {
            if (DataContext is SugestoesViewModel m)
                m.Confirmar = (titulo, mensagem, confirmar) =>
                    TopLevel.GetTopLevel(this) is Window j
                        ? AvisoDialog.Perguntar(j, titulo, mensagem, confirmar)
                        : Task.FromResult(true);
        };
    }
}
