using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Verao.App.ViewModels;

namespace Verao.App.Views;

/// <summary>
/// Painel de edição de uma tarefa. Mesmo componente no quadro e no cronograma:
/// duplicar essa tela em dois lugares seria garantia de divergência.
/// </summary>
public partial class EdicaoTarefaView : UserControl
{
    private static readonly DataFormat<ItemChecklistViewModel> FormatoItem =
        DataFormat.CreateInProcessFormat<ItemChecklistViewModel>("gea-item-checklist-painel");

    public EdicaoTarefaView()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, AoArrastarSobre);
        AddHandler(DragDrop.DropEvent, AoSoltar);
    }

    private EdicaoTarefaViewModel? Modelo => DataContext as EdicaoTarefaViewModel;

    private Window? Janela => TopLevel.GetTopLevel(this) as Window;

    /// <summary>Quem hospeda o painel decide o que fazer ao fechar ou excluir.</summary>
    public event Action? Fechou;
    public event Action<Guid>? Excluiu;

    private void Fechar_Click(object? sender, RoutedEventArgs e) => Fechou?.Invoke();

    private async void Excluir_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo is not { } edicao || Janela is null)
            return;

        var confirmou = await AvisoDialog.Perguntar(Janela,
            $"Excluir “{edicao.Titulo}”?",
            "A tarefa e todos os itens do checklist dela serão removidos. Esta ação não pode ser desfeita.",
            "Excluir");

        if (confirmou)
            Excluiu?.Invoke(edicao.Id);
    }

    // ------------------------------------------------------ campos de texto

    private void Titulo_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.ConfirmarTitulo();

    private void Titulo_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            Modelo?.ConfirmarTitulo();
            e.Handled = true;
        }
    }

    private void Descricao_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.ConfirmarDescricao();

    private void Descricao_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        Modelo?.ConfirmarDescricao();
        e.Handled = true;
    }

    private void Responsavel_LostFocus(object? sender, RoutedEventArgs e) =>
        Modelo?.ConfirmarResponsavel();

    private void Responsavel_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            Modelo?.ConfirmarResponsavel();
            e.Handled = true;
        }
    }

    private void Duracao_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.ConfirmarDuracao();

    private void Duracao_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            Modelo?.ConfirmarDuracao();
            e.Handled = true;
        }
    }

    // ---------------------------------------------------------- checklist

    private void ItemChecklist_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: ItemChecklistViewModel item })
            item.ConfirmarTexto();
    }

    private void ItemChecklist_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape)) return;

        if (sender is TextBox { DataContext: ItemChecklistViewModel item })
        {
            item.ConfirmarTexto();
            e.Handled = true;
        }
    }

    private void NovoItem_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        Modelo?.AdicionarItemCommand.Execute(null);
        e.Handled = true;
    }

    private void ExcluirItemChecklist_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ItemChecklistViewModel item })
            Modelo?.ExcluirItemCommand.Execute(item);
    }

    // ------------------------------------------- reordenar o checklist

    private async void ItemChecklist_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (!VeioDoPegador(e.Source))
            return;

        if (sender is not Border { DataContext: ItemChecklistViewModel item })
            return;

        var transporte = new DataTransfer();
        transporte.Add(DataTransferItem.Create(FormatoItem, item));

        await DragDrop.DoDragDropAsync(e, transporte, DragDropEffects.Move);
    }

    private static bool VeioDoPegador(object? origem)
    {
        var atual = origem as Visual;
        while (atual is not null)
        {
            if (atual is Border b && b.Classes.Contains("pegador"))
                return true;
            atual = atual.GetVisualParent();
        }
        return false;
    }

    private void AoArrastarSobre(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(FormatoItem) && ItemSob(e) is not null
            ? DragDropEffects.Move
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void AoSoltar(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetValue(FormatoItem) is not { } item)
            return;

        if (ItemSob(e) is { } alvo)
            Modelo?.MoverItem(item, alvo);

        e.Handled = true;
    }

    private static ItemChecklistViewModel? ItemSob(DragEventArgs e)
    {
        var alvo = e.Source as Visual;
        while (alvo is not null)
        {
            if (alvo is Border { Tag: ItemChecklistViewModel item })
                return item;
            alvo = alvo.GetVisualParent();
        }
        return null;
    }
}
