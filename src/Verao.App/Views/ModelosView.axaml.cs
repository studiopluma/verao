using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Verao.App.ViewModels;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.Views;

public partial class ModelosView : UserControl
{
    public ModelosView()
    {
        InitializeComponent();

        DataContextChanged += (_, _) =>
        {
            if (_ouvindo is not null) _ouvindo.PedirFoco -= LevarAte;
            _ouvindo = Modelo;
            if (_ouvindo is not null) _ouvindo.PedirFoco += LevarAte;
        };
    }

    /// <summary>De quem estamos ouvindo o pedido de foco, para poder largar.</summary>
    private ModelosViewModel? _ouvindo;

    private ModelosViewModel? Modelo => DataContext as ModelosViewModel;
    private Window? Janela => TopLevel.GetTopLevel(this) as Window;

    /// <summary>
    /// Rola até uma tarefa e põe o cursor no título dela, com o texto marcado —
    /// quem acabou de criar a tarefa quer digitar o nome por cima.
    ///
    /// Vai numa volta de mensagem porque a lista ainda está sendo refeita: no
    /// instante em que o pedido chega, a linha da tarefa nova ainda não existe
    /// na tela.
    /// </summary>
    private void LevarAte(Guid tarefaId) =>
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            UpdateLayout();

            var linha = this.GetVisualDescendants()
                            .OfType<Border>()
                            .FirstOrDefault(b => b.Tag is Guid g && g == tarefaId);

            if (linha is null) return;

            linha.BringIntoView();

            if (linha.GetVisualDescendants().OfType<TextBox>().FirstOrDefault() is not { } campo)
                return;

            campo.Focus();
            campo.SelectAll();
        }, Avalonia.Threading.DispatcherPriority.Background);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Modelo?.EstaAberto == true)
        {
            Modelo.FecharCommand.Execute(null);
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    // ------------------------------------------------------------------ lista

    private void Linha_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        // O X de excluir vive dentro da linha; sem esta guarda, apagar abriria
        // o modelo antes de perguntar.
        if (e.Source is Visual origem
            && origem.FindAncestorOfType<Button>(includeSelf: true) is not null)
            return;

        if (sender is Border { DataContext: ModelosViewModel.ModeloNaLista m })
            Modelo?.Abrir(m.Id);
    }

    private async void ExcluirModelo_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not ModelosViewModel.ModeloNaLista m
            || Modelo is null || Janela is null)
            return;

        var confirmou = await AvisoDialog.Perguntar(Janela,
            $"Excluir “{m.Nome}”?",
            "O modelo e as tarefas dele serão removidos. Os projetos que já usaram "
            + "este modelo não são afetados: as tarefas deles são do projeto, não do modelo.",
            "Excluir");

        if (confirmou) Modelo.Excluir(m.Id);
    }

    // ------------------------------------------------------------ modelo aberto

    private void VerLista_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo is not null) Modelo.Visao = VisaoModelo.Lista;
    }

    private void VerCronograma_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo is not null) Modelo.Visao = VisaoModelo.Cronograma;
    }

    private void Nome_LostFocus(object? sender, RoutedEventArgs e) => Modelo?.GravarNome();

    private void Nome_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        Modelo?.GravarNome();
        e.Handled = true;
    }

    // ------------------------------------------------------------------ fase

    private void NomeFase_LostFocus(object? sender, RoutedEventArgs e) =>
        ((sender as Control)?.DataContext as FaseDoTemplateViewModel)?.ConfirmarNome();

    private void NomeFase_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        ((sender as Control)?.DataContext as FaseDoTemplateViewModel)?.ConfirmarNome();
        e.Handled = true;
    }

    // ------------------------------------------------------------------ etapa

    private static EtapaDoModeloViewModel? Etapa(object? sender) =>
        (sender as Control)?.DataContext as EtapaDoModeloViewModel;

    private void Etapa_LostFocus(object? sender, RoutedEventArgs e) => Etapa(sender)?.Confirmar();

    private void Etapa_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        Etapa(sender)?.Confirmar();
        e.Handled = true;
    }

    // ----------------------------------------------------------- linha da tarefa

    private static ModeloTarefaViewModel? Tarefa(object? sender) =>
        (sender as Control)?.DataContext as ModeloTarefaViewModel;

    private void Campo_LostFocus(object? sender, RoutedEventArgs e) => Tarefa(sender)?.Confirmar();

    private void Campo_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        Tarefa(sender)?.Confirmar();
        e.Handled = true;
    }

    private void Baixa_Click(object? sender, RoutedEventArgs e) =>
        Tarefa(sender)?.DefinirPrioridade(Prioridade.Baixa);

    private void Media_Click(object? sender, RoutedEventArgs e) =>
        Tarefa(sender)?.DefinirPrioridade(Prioridade.Media);

    private void Alta_Click(object? sender, RoutedEventArgs e) =>
        Tarefa(sender)?.DefinirPrioridade(Prioridade.Alta);

    private async void ExcluirTarefa_Click(object? sender, RoutedEventArgs e)
    {
        if (Tarefa(sender) is not { } t || Janela is null) return;

        var confirmou = await AvisoDialog.Perguntar(Janela,
            $"Excluir “{t.Titulo}”?",
            "A tarefa e o checklist dela saem do modelo. Quem dependia dela fica "
            + "sem tarefa anterior, em vez de sair junto.",
            "Excluir");

        if (confirmou) t.Excluir();
    }

    // ------------------------------------------------------------------ itens

    private static ItemDoModeloViewModel? Item(object? sender) =>
        (sender as Control)?.DataContext as ItemDoModeloViewModel;

    private void Item_LostFocus(object? sender, RoutedEventArgs e) => Item(sender)?.Confirmar();

    private void Item_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        Item(sender)?.Confirmar();
        e.Handled = true;
    }

    private void ExcluirItem_Click(object? sender, RoutedEventArgs e) => Item(sender)?.Excluir();

    private void NovoItem_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not TextBox caixa) return;

        Tarefa(sender)?.AdicionarItem(caixa.Text ?? "");
        caixa.Text = "";
        e.Handled = true;
    }

    // ------------------------------------------------------- importar e exportar

    private async void Importar_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo is null || Janela is null) return;

        var escolhidos = await Janela.StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "Importar modelo",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new("Modelos") { Patterns = ["*.csv", "*.json"] },
                new("Todos os arquivos") { Patterns = ["*"] }
            ]
        });

        if (escolhidos.Count == 0) return;

        var trazidos = 0;
        var problemas = new List<string>();

        foreach (var arquivo in escolhidos)
        {
            var caminho = arquivo.TryGetLocalPath();
            if (caminho is null) continue;

            try
            {
                if (Path.GetExtension(caminho).Equals(".json", StringComparison.OrdinalIgnoreCase))
                    ModelosEmArquivo.ImportarJson(Modelo.Repositorio, caminho);
                else
                    ModelosEmArquivo.ImportarCsv(Modelo.Repositorio, caminho);

                trazidos++;
            }
            catch (Exception erro)
            {
                problemas.Add($"{Path.GetFileName(caminho)}: {erro.Message}");
            }
        }

        Modelo.Carregar();

        // Um arquivo com problema não pode fazer os outros passarem despercebidos.
        if (problemas.Count > 0)
            await AvisoDialog.Informar(Janela,
                trazidos == 0 ? "Não consegui importar" : "Importado em parte",
                string.Join("\n\n", problemas));
    }

    private async void Exportar_Click(object? sender, RoutedEventArgs e)
    {
        if (Modelo?.Aberto is not { } aberto || Janela is null) return;

        Modelo.GravarNome();

        var destino = await Janela.StorageProvider.SaveFilePickerAsync(new()
        {
            Title = "Exportar modelo",
            SuggestedFileName = $"{aberto.Nome}.json",
            DefaultExtension = "json",
            FileTypeChoices = [new("Modelo do Verão") { Patterns = ["*.json"] }]
        });

        if (destino?.TryGetLocalPath() is not { } caminho) return;

        try
        {
            ModelosEmArquivo.ExportarJson(Modelo.Repositorio, aberto.Id, caminho);
        }
        catch (Exception erro)
        {
            await AvisoDialog.Informar(Janela, "Não consegui exportar", erro.Message);
        }
    }
}
