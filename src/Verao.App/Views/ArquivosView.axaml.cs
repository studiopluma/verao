using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Verao.App.ViewModels;

namespace Verao.App.Views;

public partial class ArquivosView : UserControl
{
    public ArquivosView()
    {
        InitializeComponent();
    }

    private ArquivosViewModel? Modelo => DataContext as ArquivosViewModel;

    private async void EscolherPasta_Click(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null || Modelo is null) return;

        var pastas = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Escolher a pasta de projetos",
            AllowMultiple = false
        });

        if (pastas.FirstOrDefault()?.TryGetLocalPath() is { } caminho)
            Modelo.DefinirRaizLocal(caminho);
    }

    private void Trilha_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: TrilhaArquivoViewModel degrau })
            Modelo?.AbrirPasta(degrau.Caminho);
    }

    private void Item_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Border { Tag: ItemArquivoViewModel item })
            Modelo?.AbrirItem(item);
    }
}
