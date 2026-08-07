using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using GEA.App.ViewModels;

namespace GEA.App.Views;

public partial class EquipeView : UserControl
{
    public EquipeView() => InitializeComponent();

    private EquipeViewModel? Modelo => DataContext as EquipeViewModel;

    private Window? Janela => TopLevel.GetTopLevel(this) as Window;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Modelo?.EstaEditando == true)
        {
            Modelo.VoltarCommand.Execute(null);
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    private void Linha_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (sender is Border { DataContext: MembroViewModel membro })
            Modelo?.Abrir(membro);
    }

    private async void Excluir_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo?.Editando is not { } membro || Janela is null)
            return;

        var tarefas = Modelo.ContarTarefas(membro.Id);

        var mensagem = tarefas == 0
            ? "O integrante será removido do cadastro. Esta ação não pode ser desfeita."
            : tarefas == 1
                ? "Há 1 tarefa com este responsável. Ela não será apagada, apenas ficará sem responsável."
                : $"Há {tarefas} tarefas com este responsável. Elas não serão apagadas, apenas ficarão sem responsável.";

        var confirmou = await AvisoDialog.Perguntar(Janela,
            $"Excluir “{membro.Nome}”?", mensagem, "Excluir");

        if (confirmou)
            Modelo.Excluir(membro);
    }
}
