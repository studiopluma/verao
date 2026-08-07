using System.Collections.Specialized;
using Avalonia;
using Avalonia.Interactivity;
using Avalonia.Controls;
using Avalonia.Input;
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

    private static readonly DataFormat<ItemChecklistViewModel> FormatoItem =
        DataFormat.CreateInProcessFormat<ItemChecklistViewModel>("gea-item-checklist");

    /// <summary>Tarefa sobre a qual o menu de contexto foi aberto.</summary>
    private TarefaViewModel? _tarefaDoMenu;

    /// <summary>Cartão de origem, esmaecido enquanto o fantasma está no ar.</summary>
    private Border? _origem;

    /// <summary>Onde o ponteiro estava quando o cartão foi pressionado.</summary>
    private Point _pontoInicial;

    /// <summary>Vira verdadeiro se o ponteiro andou o bastante para ser arrasto.</summary>
    private bool _houveMovimento;

    private const double LimiarArrasto = 6;

    public TarefasView()
    {
        InitializeComponent();
        // Sem DragLeave de propósito: ele dispara assim que o ponteiro deixa o
        // cartão de origem, ou seja, no primeiro movimento do arrasto. Quem
        // esconde o fantasma é o fim do arrasto, no finally lá embaixo.
        AddHandler(DragDrop.DragOverEvent, AoArrastarSobre);
        AddHandler(DragDrop.DropEvent, AoSoltar);

        // Clicar num fundo que não aceita foco não tira o foco da caixa de
        // texto, então LostFocus sozinho nunca dispara. Este handler observa
        // o clique na descida do evento e fecha a edição aberta.
        AddHandler(PointerPressedEvent, AoClicarNaTela, RoutingStrategies.Tunnel);
    }

    private TarefasViewModel? Modelo => DataContext as TarefasViewModel;

    private Window? Janela => TopLevel.GetTopLevel(this) as Window;

    // ------------------------------------------------- largura mínima da janela

    /// <summary>Largura confortável de uma coluna, incluindo o vão ao lado.</summary>
    private const double LarguraColuna = 224;

    /// <summary>Barra lateral, margens e folga do quadro.</summary>
    private const double LarguraFixa = 282;

    /// <summary>Nunca exigir mais que isto, para caber em telas menores.</summary>
    private const double TetoLarguraMinima = 1500;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        AcompanharColunas();
        AjustarLarguraMinima();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        AcompanharColunas();
        AjustarLarguraMinima();
    }

    private INotifyCollectionChanged? _colunasObservadas;

    private void AcompanharColunas()
    {
        if (_colunasObservadas is not null)
            _colunasObservadas.CollectionChanged -= ColunasMudaram;

        _colunasObservadas = Modelo?.Colunas;

        if (_colunasObservadas is not null)
            _colunasObservadas.CollectionChanged += ColunasMudaram;
    }

    private void ColunasMudaram(object? sender, NotifyCollectionChangedEventArgs e) =>
        AjustarLarguraMinima();

    /// <summary>
    /// A janela passa a recusar larguras que espremeriam as colunas. Assim
    /// nenhuma coluna é cortada, porque simplesmente não existe tamanho de
    /// janela em que ela não caiba.
    /// </summary>
    private void AjustarLarguraMinima()
    {
        if (Janela is null || Modelo is null)
            return;

        var quantas = Math.Max(1, Modelo.Colunas.Count);
        var necessario = LarguraFixa + quantas * LarguraColuna;

        Janela.MinWidth = Math.Min(TetoLarguraMinima, necessario);

        if (Janela.Width < Janela.MinWidth)
            Janela.Width = Janela.MinWidth;
    }

    // ------------------------------------------------------- menu de contexto

    private void Cartao_ContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is Border { DataContext: TarefaViewModel tarefa })
            _tarefaDoMenu = tarefa;
    }

    private void MenuEditar_Click(object? sender, RoutedEventArgs e)
    {
        if (_tarefaDoMenu is { } tarefa)
            Modelo?.AbrirTarefa(tarefa);
    }

    private async void MenuExcluir_Click(object? sender, RoutedEventArgs e)
    {
        if (_tarefaDoMenu is not { } tarefa || Modelo is null || Janela is null)
            return;

        var confirmou = await AvisoDialog.Perguntar(Janela,
            $"Excluir “{tarefa.Titulo}”?",
            "A tarefa e todos os itens do checklist dela serão removidos. Esta ação não pode ser desfeita.",
            "Excluir");

        if (confirmou)
            Modelo.ExcluirTarefa(tarefa);
    }

    // ------------------------------------------- reordenar itens do checklist

    private async void ItemChecklist_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        // Só o pegador inicia o arrasto; clicar no texto ou na caixa continua
        // fazendo o de sempre.
        if (!VeioDoPegador(e.Source))
            return;

        if (sender is not Border { DataContext: ItemChecklistViewModel item })
            return;

        MostrarFantasma(item.Texto, null, 300, e.GetPosition(this));

        var transporte = new DataTransfer();
        transporte.Add(DataTransferItem.Create(FormatoItem, item));

        try
        {
            await DragDrop.DoDragDropAsync(e, transporte, DragDropEffects.Move);
        }
        finally
        {
            EsconderFantasma();
        }
    }

    /// <summary>O clique nasceu dentro do pegador de arrasto?</summary>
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

    // -------------------------------------------------------- painel de edição

    private void Veu_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        Modelo?.FecharPainel();
        e.Handled = true;
    }

    private void FecharPainel_Click(object? sender, RoutedEventArgs e) => Modelo?.FecharPainel();

    private async void ExcluirTarefa_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo?.Edicao is not { } edicao || Janela is null)
            return;

        var confirmou = await AvisoDialog.Perguntar(Janela,
            $"Excluir “{edicao.Titulo}”?",
            "A tarefa e todos os itens do checklist dela serão removidos. Esta ação não pode ser desfeita.",
            "Excluir");

        if (confirmou)
            Modelo.ExcluirTarefaAbertaCommand.Execute(null);
    }

    private void Titulo_LostFocus(object? sender, RoutedEventArgs e) =>
        Modelo?.Edicao?.ConfirmarTitulo();

    private void Titulo_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            Modelo?.Edicao?.ConfirmarTitulo();
            e.Handled = true;
        }
    }

    private void Duracao_LostFocus(object? sender, RoutedEventArgs e) =>
        Modelo?.Edicao?.ConfirmarDuracao();

    private void Duracao_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            Modelo?.Edicao?.ConfirmarDuracao();
            e.Handled = true;
        }
    }

    private void Responsavel_LostFocus(object? sender, RoutedEventArgs e) =>
        Modelo?.Edicao?.ConfirmarResponsavel();

    private void Responsavel_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            Modelo?.Edicao?.ConfirmarResponsavel();
            e.Handled = true;
        }
    }

    private void Descricao_LostFocus(object? sender, RoutedEventArgs e) =>
        Modelo?.Edicao?.ConfirmarDescricao();

    // Enter aqui quebra linha, então só Esc confirma.
    private void Descricao_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;

        Modelo?.Edicao?.ConfirmarDescricao();
        e.Handled = true;
    }

    private void ItemChecklist_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: ItemChecklistViewModel item })
            item.ConfirmarTexto();
    }

    private void ItemChecklist_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;

        if (sender is TextBox { DataContext: ItemChecklistViewModel item })
        {
            item.ConfirmarTexto();
            e.Handled = true;
        }
    }

    private void ExcluirItemChecklist_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ItemChecklistViewModel item })
            Modelo?.Edicao?.ExcluirItemCommand.Execute(item);
    }

    private void NovoItem_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        Modelo?.Edicao?.AdicionarItemCommand.Execute(null);
        e.Handled = true;
    }

    // ------------------------------------------------ fechar edições em aberto

    private void AoClicarNaTela(object? sender, PointerPressedEventArgs e)
    {
        if (Modelo is null)
            return;

        // Um clique dentro da própria caixa de texto não deve encerrar a edição.
        if (e.Source is Visual origem && origem.FindAncestorOfType<TextBox>(includeSelf: true) is not null)
            return;

        ConfirmarEdicoesPendentes();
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

    private void ConfirmarEdicoesPendentes()
    {
        if (Modelo is null)
            return;

        foreach (var coluna in Modelo.Colunas.Where(c => c.Editando).ToList())
            Modelo.ConfirmarNomeColuna(coluna);

        if (Modelo.EditandoSubtitulo)
            Modelo.ConfirmarSubtitulo();

        Modelo.Edicao?.ConfirmarTudo();
    }

    // ------------------------------------------------------------- subtítulo

    private void Subtitulo_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (Modelo is not null)
            Modelo.EditandoSubtitulo = true;
    }

    private void Subtitulo_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;

        Modelo?.ConfirmarSubtitulo();
        e.Handled = true;
    }

    private void Subtitulo_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (Modelo is { EditandoSubtitulo: true })
            Modelo.ConfirmarSubtitulo();
    }

    // ------------------------------------------------------------ nome da coluna

    private void Nome_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: ColunaViewModel coluna })
            coluna.Editando = true;
    }

    // Enter, Esc e clicar fora fazem a mesma coisa: gravam o nome digitado.
    private void NomeColuna_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;

        if (sender is TextBox { DataContext: ColunaViewModel coluna })
        {
            Modelo?.ConfirmarNomeColuna(coluna);
            e.Handled = true;
        }
    }

    private void NomeColuna_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: ColunaViewModel coluna } && coluna.Editando)
            Modelo?.ConfirmarNomeColuna(coluna);
    }

    // --------------------------------------------------------------- nova tarefa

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

    // ------------------------------------------------------------ apagar coluna

    private async void ApagarColuna_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ColunaViewModel coluna }) return;
        if (Modelo is null || Janela is null) return;

        var quantas = Modelo.ContarTarefas(coluna);

        if (quantas > 0)
        {
            await AvisoDialog.Informar(Janela,
                $"A coluna “{coluna.Nome}” não está vazia",
                quantas == 1
                    ? "Ela ainda tem 1 tarefa. Mova ou apague essa tarefa antes de remover a coluna."
                    : $"Ela ainda tem {quantas} tarefas. Mova ou apague essas tarefas antes de remover a coluna.");
            return;
        }

        var confirmou = await AvisoDialog.Perguntar(Janela,
            $"Apagar a coluna “{coluna.Nome}”?",
            "A coluna está vazia e será removida do quadro. Esta ação não pode ser desfeita.");

        if (confirmou)
            Modelo.ExcluirColuna(coluna);
    }

    // ----------------------------------------------------------- arrastar cartão

    private async void Cartao_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (sender is not Border { DataContext: TarefaViewModel tarefa } cartao)
            return;

        _pontoInicial = e.GetPosition(this);
        _houveMovimento = false;

        MostrarFantasma(tarefa.Titulo, tarefa.TemProjeto ? tarefa.ProjetoCodigo : null, 244, _pontoInicial);

        _origem = cartao;
        _origem.Opacity = 0.3;   // valor local, desfeito com ClearValue mais abaixo

        var transporte = new DataTransfer();
        transporte.Add(DataTransferItem.Create(FormatoTarefa, tarefa));

        try
        {
            await DragDrop.DoDragDropAsync(e, transporte, DragDropEffects.Move);
        }
        finally
        {
            EsconderFantasma();
        }

        // A API de arrasto exige começar no pressionar, então clique e arrasto
        // saem do mesmo evento. Se o ponteiro não andou, foi clique: abre o painel.
        if (!_houveMovimento)
            Modelo?.AbrirTarefa(tarefa);
    }

    /// <summary>
    /// Cópia do que está sendo arrastado, presa ao ponteiro. Serve tanto para
    /// o cartão do quadro quanto para o item do checklist.
    /// </summary>
    private void MostrarFantasma(string titulo, string? etiqueta, double largura, Point posicao)
    {
        FantasmaProjeto.Text = etiqueta ?? "";
        FantasmaProjeto.IsVisible = !string.IsNullOrEmpty(etiqueta);
        FantasmaTitulo.Text = titulo;

        Fantasma.Width = largura;
        Fantasma.IsVisible = true;
        PosicionarFantasma(posicao);
    }

    private void PosicionarFantasma(Point posicao)
    {
        // Segura o cartão um pouco abaixo e à direita do ponteiro, para que o
        // cursor não cubra o texto.
        Canvas.SetLeft(Fantasma, posicao.X + 14);
        Canvas.SetTop(Fantasma, posicao.Y + 10);
    }

    private void EsconderFantasma()
    {
        Fantasma.IsVisible = false;

        if (_origem is not null)
        {
            // ClearValue, e não Opacity = 1: atribuir um valor local venceria
            // para sempre o estilo que esmaece as tarefas concluídas, e o
            // esmaecimento sumiria no primeiro clique.
            _origem.ClearValue(OpacityProperty);
            _origem = null;
        }
    }

    // ------------------------------------------------------------ soltar cartão

    private void AoArrastarSobre(object? sender, DragEventArgs e)
    {
        var posicao = e.GetPosition(this);

        if (Math.Abs(posicao.X - _pontoInicial.X) + Math.Abs(posicao.Y - _pontoInicial.Y) > LimiarArrasto)
            _houveMovimento = true;

        if (Fantasma.IsVisible)
            PosicionarFantasma(posicao);

        if (e.DataTransfer.Contains(FormatoItem))
        {
            e.DragEffects = ItemSob(e) is not null ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
            return;
        }

        e.DragEffects = e.DataTransfer.Contains(FormatoTarefa) && ColunaSob(e) is not null
            ? DragDropEffects.Move
            : DragDropEffects.None;

        e.Handled = true;
    }

    private void AoSoltar(object? sender, DragEventArgs e)
    {
        EsconderFantasma();

        if (e.DataTransfer.TryGetValue(FormatoItem) is { } item)
        {
            if (ItemSob(e) is { } alvo)
                Modelo?.Edicao?.MoverItem(item, alvo);

            e.Handled = true;
            return;
        }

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
