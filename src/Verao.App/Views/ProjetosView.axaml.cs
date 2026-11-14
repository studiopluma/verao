using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Verao.App.ViewModels;

namespace Verao.App.Views;

public partial class ProjetosView : UserControl
{
    /// <summary>Projeto sobre o qual o menu de contexto foi aberto.</summary>
    private ProjetoCardViewModel? _projetoDoMenu;

    public ProjetosView()
    {
        InitializeComponent();

        // Mesmo motivo do módulo de Tarefas: clicar num fundo que não aceita
        // foco não dispara LostFocus, então o clique é observado na descida.
        AddHandler(PointerPressedEvent, AoClicarNaTela, RoutingStrategies.Tunnel);
    }

    private ProjetosViewModel? Modelo => DataContext as ProjetosViewModel;

    private Window? Janela => TopLevel.GetTopLevel(this) as Window;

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

    private void AoClicarNaTela(object? sender, PointerPressedEventArgs e)
    {
        if (Modelo?.Edicao is null)
            return;

        if (e.Source is Visual origem && origem.FindAncestorOfType<TextBox>(includeSelf: true) is not null)
            return;

        Modelo.Edicao.ConfirmarTudo();
    }

    // ------------------------------------------------------------- cartões

    private void Projeto_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (sender is Border { DataContext: ProjetoCardViewModel cartao })
            Modelo?.Abrir(cartao);
    }

    private void Projeto_ContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is Border { DataContext: ProjetoCardViewModel cartao })
            _projetoDoMenu = cartao;
    }

    private void MenuEditar_Click(object? sender, RoutedEventArgs e)
    {
        if (_projetoDoMenu is { } cartao)
            Modelo?.Abrir(cartao);
    }

    private async void MenuExcluir_Click(object? sender, RoutedEventArgs e)
    {
        if (_projetoDoMenu is { } cartao)
            await PerguntarEExcluir(cartao.Id, cartao.Nome);
    }

    // -------------------------------------------------------------- painel

    private void Veu_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        Modelo?.FecharPainel();
        e.Handled = true;
    }

    private void FecharPainel_Click(object? sender, RoutedEventArgs e) => Modelo?.FecharPainel();

    private void CriarPastaDrive_Click(object? sender, RoutedEventArgs e) =>
        Modelo?.Edicao?.CriarPastaDoProjeto();

    private void ResumoReuniao_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ReuniaoItemViewModel item) item.ConfirmarResumo();
    }

    /// <summary>Copia o e-mail mensal e avisa para quem é (cliente e projeto), para conferir antes de colar.</summary>
    private async void CopiarEmail_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo?.Edicao?.Acompanhamento is not { } acompanhamento) return;

        var area = TopLevel.GetTopLevel(this)?.Clipboard;
        if (area is null) return;

        await area.SetTextAsync(acompanhamento.EmailMensal);
        acompanhamento.AvisarCopiado();
    }

    private void VincularPasta_Click(object? sender, RoutedEventArgs e) =>
        Modelo?.Edicao?.VincularPastaExistente();

    private async void ExcluirProjeto_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo?.Edicao is { } edicao)
            await PerguntarEExcluir(edicao.Id, edicao.Nome);
    }

    /// <summary>
    /// Excluir um projeto não apaga as tarefas dele — elas apenas ficam sem
    /// projeto. O aviso deixa isso claro antes de confirmar.
    /// </summary>
    private async Task PerguntarEExcluir(Guid id, string nome)
    {
        if (Modelo is null || Janela is null)
            return;

        var tarefas = Modelo.ContarTarefas(id);

        var mensagem = tarefas == 0
            ? "O projeto será removido. Esta ação não pode ser desfeita."
            : tarefas == 1
                ? "Há 1 tarefa neste projeto. Ela não será apagada, apenas ficará sem projeto."
                : $"Há {tarefas} tarefas neste projeto. Elas não serão apagadas, apenas ficarão sem projeto.";

        var confirmou = await AvisoDialog.Perguntar(Janela,
            $"Excluir o projeto “{nome}”?", mensagem, "Excluir");

        if (confirmou)
            Modelo.Excluir(id);
    }

    // ---------------------------------------------------- campos de texto

    private void Nome_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.Edicao?.ConfirmarNome();
    private void Codigo_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.Edicao?.ConfirmarCodigo();
    private void Cliente_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.Edicao?.ConfirmarCliente();
    private void Area_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.Edicao?.ConfirmarArea();

    private void Nome_KeyDown(object? sender, KeyEventArgs e) => AoTeclar(e, () => Modelo?.Edicao?.ConfirmarNome());
    private void Codigo_KeyDown(object? sender, KeyEventArgs e) => AoTeclar(e, () => Modelo?.Edicao?.ConfirmarCodigo());
    private void Cliente_KeyDown(object? sender, KeyEventArgs e) => AoTeclar(e, () => Modelo?.Edicao?.ConfirmarCliente());
    private void Area_KeyDown(object? sender, KeyEventArgs e) => AoTeclar(e, () => Modelo?.Edicao?.ConfirmarArea());

    private static void AoTeclar(KeyEventArgs e, Action confirmar)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;

        confirmar();
        e.Handled = true;
    }
}
