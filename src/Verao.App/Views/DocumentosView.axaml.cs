using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Verao.App.ViewModels;

namespace Verao.App.Views;

public partial class DocumentosView : UserControl
{
    public DocumentosView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => LigarModelo();
    }

    private DocumentosViewModel? Modelo => DataContext as DocumentosViewModel;

    private TopLevel? Raiz => TopLevel.GetTopLevel(this);

    private Window? Janela => Raiz as Window;

    /// <summary>
    /// O modelo da tela não sabe abrir caixas de arquivo nem de pergunta; aqui se
    /// liga cada uma delas ao que o sistema oferece.
    /// </summary>
    private void LigarModelo()
    {
        if (Modelo is not { } m) return;

        m.EscolherDocx = EscolherDocxAsync;
        m.EscolherOndeSalvar = EscolherOndeSalvarAsync;
        m.CopiarTexto = CopiarTextoAsync;
        m.Confirmar = (titulo, mensagem, confirmar) =>
            Janela is { } j ? AvisoDialog.Perguntar(j, titulo, mensagem, confirmar) : Task.FromResult(true);
    }

    private async Task<ArquivoEscolhido?> EscolherDocxAsync()
    {
        if (Raiz is not { } raiz) return null;

        var arquivos = await raiz.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Escolher o modelo (.docx)",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Documento do Word (.docx)") { Patterns = ["*.docx"] }
            ]
        });

        if (arquivos.FirstOrDefault() is not { } arquivo) return null;

        await using var leitura = await arquivo.OpenReadAsync();
        using var memoria = new MemoryStream();
        await leitura.CopyToAsync(memoria);
        return new ArquivoEscolhido(arquivo.Name, memoria.ToArray());
    }

    private async Task<string?> EscolherOndeSalvarAsync(string nomeSugerido)
    {
        if (Raiz is not { } raiz) return null;

        var destino = await raiz.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Salvar documento",
            SuggestedFileName = nomeSugerido,
            DefaultExtension = "docx",
            FileTypeChoices =
            [
                new FilePickerFileType("Documento do Word (.docx)") { Patterns = ["*.docx"] }
            ]
        });

        return destino?.TryGetLocalPath();
    }

    private async Task CopiarTextoAsync(string texto)
    {
        if (Raiz?.Clipboard is { } area)
            await area.SetTextAsync(texto);
    }
}
