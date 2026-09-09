namespace Verao.App.ViewModels;

/// <summary>Um item da barra lateral e o módulo que ele abre.</summary>
public sealed class NavSection
{
    public required string Title { get; init; }

    /// <summary>Conteúdo mostrado ao selecionar. O ViewLocator escolhe a tela.</summary>
    public required ViewModelBase Conteudo { get; init; }
}
