using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Verao.App.ViewModels;

namespace Verao.App.Views;

public partial class AcompanhamentoBriefingView : UserControl
{
    private static readonly DataFormat<LeadCrmViewModel> FormatoLead =
        DataFormat.CreateInProcessFormat<LeadCrmViewModel>("gea-lead-crm");

    /// <summary>Cartão de origem, esmaecido enquanto o fantasma está no ar.</summary>
    private Border? _origem;

    private Point _pontoInicial;
    private bool _houveMovimento;

    private const double LimiarArrasto = 6;

    public AcompanhamentoBriefingView()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, AoArrastarSobre);
        AddHandler(DragDrop.DropEvent, AoSoltar);
    }

    private AcompanhamentoBriefingViewModel? Modelo => DataContext as AcompanhamentoBriefingViewModel;

    // ------------------------------------------------------------ nome da etapa

    private void Nome_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: ColunaCrmViewModel coluna })
            coluna.Editando = true;
    }

    private void NomeColuna_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;

        if (sender is TextBox { DataContext: ColunaCrmViewModel coluna })
        {
            Modelo?.ConfirmarNomeColuna(coluna);
            e.Handled = true;
        }
    }

    private void NomeColuna_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: ColunaCrmViewModel coluna } && coluna.Editando)
            Modelo?.ConfirmarNomeColuna(coluna);
    }

    // ---------------------------------------------------------- apagar etapa

    private async void ApagarColuna_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ColunaCrmViewModel coluna }) return;
        if (Modelo is null) return;

        var janela = TopLevel.GetTopLevel(this) as Window;
        if (janela is null) return;

        var quantas = Modelo.ContarLeads(coluna);

        if (quantas > 0)
        {
            await AvisoDialog.Informar(janela,
                $"A etapa “{coluna.Nome}” não está vazia",
                quantas == 1
                    ? "Ela ainda tem 1 lead. Mova esse lead antes de remover a etapa."
                    : $"Ela ainda tem {quantas} leads. Mova esses leads antes de remover a etapa.");
            return;
        }

        var confirmou = await AvisoDialog.Perguntar(janela,
            $"Apagar a etapa “{coluna.Nome}”?",
            "A etapa está vazia e será removida do quadro. Esta ação não pode ser desfeita.");

        if (confirmou)
            Modelo.ExcluirColuna(coluna);
    }

    // --------------------------------------------------------- painel do lead

    private void Veu_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        Modelo?.FecharPainel();
        e.Handled = true;
    }

    private void FecharPainel_Click(object? sender, RoutedEventArgs e) => Modelo?.FecharPainel();

    private async void ExcluirLead_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo?.Aberto is not { } lead) return;

        var janela = TopLevel.GetTopLevel(this) as Window;
        if (janela is null) return;

        var confirmou = await AvisoDialog.Perguntar(janela,
            $"Excluir “{lead.Nome}”?",
            "O lead e a resposta do formulário que o originou serão removidos. "
            + "Esta ação não pode ser desfeita.",
            "Excluir");

        if (confirmou)
            Modelo.ExcluirLeadAberto();
    }

    // -------------------------------------------------------------- arrastar

    private async void Cartao_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (sender is not Border { DataContext: LeadCrmViewModel lead } cartao)
            return;

        _pontoInicial = e.GetPosition(this);
        _houveMovimento = false;

        MostrarFantasma(lead.Nome, _pontoInicial);

        _origem = cartao;
        _origem.Opacity = 0.3;

        var transporte = new DataTransfer();
        transporte.Add(DataTransferItem.Create(FormatoLead, lead));

        try
        {
            await DragDrop.DoDragDropAsync(e, transporte, DragDropEffects.Move);
        }
        finally
        {
            EsconderFantasma();
        }

        if (!_houveMovimento)
            Modelo?.AbrirLead(lead);
    }

    private void MostrarFantasma(string titulo, Point posicao)
    {
        FantasmaTitulo.Text = titulo;
        Fantasma.Width = 244;
        Fantasma.IsVisible = true;
        PosicionarFantasma(posicao);
    }

    private void PosicionarFantasma(Point posicao)
    {
        Canvas.SetLeft(Fantasma, posicao.X + 14);
        Canvas.SetTop(Fantasma, posicao.Y + 10);
    }

    private void EsconderFantasma()
    {
        Fantasma.IsVisible = false;

        if (_origem is not null)
        {
            _origem.ClearValue(OpacityProperty);
            _origem = null;
        }
    }

    private void AoArrastarSobre(object? sender, DragEventArgs e)
    {
        var posicao = e.GetPosition(this);

        if (Math.Abs(posicao.X - _pontoInicial.X) + Math.Abs(posicao.Y - _pontoInicial.Y) > LimiarArrasto)
            _houveMovimento = true;

        if (Fantasma.IsVisible)
            PosicionarFantasma(posicao);

        e.DragEffects = e.DataTransfer.Contains(FormatoLead) && ColunaSob(e) is not null
            ? DragDropEffects.Move
            : DragDropEffects.None;

        e.Handled = true;
    }

    private void AoSoltar(object? sender, DragEventArgs e)
    {
        EsconderFantasma();

        var lead = e.DataTransfer.TryGetValue(FormatoLead);
        if (lead is null)
            return;

        if (ColunaSob(e) is { } destino)
            Modelo?.MoverLead(lead, destino);

        e.Handled = true;
    }

    private static ColunaCrmViewModel? ColunaSob(DragEventArgs e)
    {
        var alvo = e.Source as Visual;
        while (alvo is not null)
        {
            if (alvo is Border { Tag: ColunaCrmViewModel coluna })
                return coluna;
            alvo = alvo.GetVisualParent();
        }
        return null;
    }
}
