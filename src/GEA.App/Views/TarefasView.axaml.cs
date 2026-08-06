using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using GEA.App.ViewModels;

namespace GEA.App.Views;

public partial class TarefasView : UserControl
{
    /// <summary>
    /// Formato de transporte do arrasto. "InProcess" significa que o objeto
    /// viaja dentro do próprio aplicativo, sem passar pela área de transferência
    /// do sistema — mais rápido e sem risco de vazar dado para fora.
    /// </summary>
    private static readonly DataFormat<TarefaViewModel> FormatoTarefa =
        DataFormat.CreateInProcessFormat<TarefaViewModel>("gea-tarefa");

    public TarefasView()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, AoArrastarSobre);
        AddHandler(DragDrop.DropEvent, AoSoltar);
    }

    private TarefasViewModel? Modelo => DataContext as TarefasViewModel;

    // ------------------------------------------------------------ nome da coluna

    private void Nome_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: ColunaViewModel coluna })
            coluna.Editando = true;
    }

    private void NomeColuna_KeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: ColunaViewModel coluna })
            return;

        if (e.Key == Key.Enter)
        {
            Modelo?.ConfirmarNomeColuna(coluna);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            coluna.Editando = false;
            Modelo?.Carregar();
            e.Handled = true;
        }
    }

    private void NomeColuna_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: ColunaViewModel coluna } && coluna.Editando)
            Modelo?.ConfirmarNomeColuna(coluna);
    }

    // ---------------------------------------------------------------- nova tarefa

    private void NovaTarefa_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        if (sender is TextBox { DataContext: ColunaViewModel coluna })
        {
            Modelo?.AdicionarTarefa(coluna);
            e.Handled = true;
        }
    }

    // ------------------------------------------------------------ arrastar cartão

    private async void Cartao_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (sender is not Border { DataContext: TarefaViewModel tarefa })
            return;

        var transporte = new DataTransfer();
        transporte.Add(DataTransferItem.Create(FormatoTarefa, tarefa));

        await DragDrop.DoDragDropAsync(e, transporte, DragDropEffects.Move);
    }

    // --------------------------------------------------------------- soltar cartão

    private void AoArrastarSobre(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(FormatoTarefa) && ColunaSob(e) is not null
            ? DragDropEffects.Move
            : DragDropEffects.None;

        e.Handled = true;
    }

    private void AoSoltar(object? sender, DragEventArgs e)
    {
        var tarefa = e.DataTransfer.TryGetValue(FormatoTarefa);
        if (tarefa is null)
            return;

        if (ColunaSob(e) is { } destino)
            Modelo?.MoverTarefa(tarefa, destino);

        e.Handled = true;
    }

    /// <summary>Sobe a árvore visual a partir de onde o cartão foi solto até achar a raia.</summary>
    private static ColunaViewModel? ColunaSob(DragEventArgs e)
    {
        var alvo = e.Source as Visual;
        while (alvo is not null)
        {
            if (alvo is Border { Tag: ColunaViewModel coluna })
                return coluna;
            alvo = alvo.GetVisualParent();
        }
        return null;
    }
}
