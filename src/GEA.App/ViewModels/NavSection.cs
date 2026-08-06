namespace GEA.App.ViewModels;

/// <summary>
/// Um módulo do aplicativo, exibido na barra lateral.
/// Por enquanto só descreve o que o módulo vai fazer — nenhum deles foi construído ainda.
/// </summary>
public sealed class NavSection
{
    public required string Title { get; init; }
    public required string Subtitle { get; init; }
    public required string[] Planned { get; init; }
}
