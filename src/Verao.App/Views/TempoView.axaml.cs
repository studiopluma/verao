using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Verao.App.ViewModels;

namespace Verao.App.Views;

public partial class TempoView : UserControl
{
    public TempoView() => InitializeComponent();

    private TempoViewModel? Modelo => DataContext as TempoViewModel;

    private Window? Janela => TopLevel.GetTopLevel(this) as Window;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Modelo?.FormularioAberto == true)
        {
            Modelo.CancelarCommand.Execute(null);
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    /// <summary>
    /// Hora apagada não volta, e ninguém confere um total que encolheu sozinho.
    /// Por isso a pergunta antes.
    /// </summary>
    private async void Excluir_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: RegistroTempoViewModel linha }
            || Modelo is null || Janela is null)
            return;

        var confirmou = await AvisoDialog.Perguntar(Janela,
            "Excluir este lançamento?",
            $"{linha.DuracaoTexto} em “{linha.Tarefa}”, {linha.DiaTexto}. Esta ação não pode ser desfeita.",
            "Excluir");

        if (confirmou)
            Modelo.Excluir(linha.Id);
    }
}
