namespace GEA.Core.Modelos;

/// <summary>
/// Quem executa as tarefas. Hoje existe só você, mas o campo já fica pronto
/// para quando o escritório crescer — evita ter que remexer no banco depois.
/// </summary>
public sealed class Membro
{
    public int Id { get; set; }
    public string Nome { get; set; } = "";

    /// <summary>Duas letras mostradas no cartão.</summary>
    public string Iniciais { get; set; } = "";

    public string Email { get; set; } = "";
    public bool Ativo { get; set; } = true;
}
