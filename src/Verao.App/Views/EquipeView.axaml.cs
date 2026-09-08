using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Verao.App.ViewModels;

namespace Verao.App.Views;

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

        // O X fica dentro da linha, então o clique nele também chega aqui.
        // Sem esta guarda, excluir abriria a ficha antes de perguntar.
        if (e.Source is Visual origem && origem.FindAncestorOfType<Button>(includeSelf: true) is not null)
            return;

        if (sender is Border { DataContext: MembroViewModel membro })
            Modelo?.Abrir(membro);
    }

    private async void GerarConvite_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo is not null) await Modelo.GerarConviteAsync();
    }

    private async void EmailConvite_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Modelo is null) return;
        e.Handled = true;
        await Modelo.GerarConviteAsync();
    }

    private async void CopiarCodigo_Click(object? sender, RoutedEventArgs e)
    {
        var area = TopLevel.GetTopLevel(this)?.Clipboard;
        if (area is null || Modelo is null || !Modelo.TemCodigo) return;

        await area.SetTextAsync(Modelo.CodigoConvite);
        Modelo.RecadoConvite = "Código copiado.";
    }

    private async void ExcluirDaLista_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is MembroViewModel membro)
            await PerguntarEExcluir(membro);
    }

    private async void Excluir_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo?.Editando is { } membro)
            await PerguntarEExcluir(membro);
    }

    private async Task PerguntarEExcluir(MembroViewModel membro)
    {
        if (Modelo is null || Janela is null)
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
