namespace Verao.Core.Modelos;

/// <summary>Subitem marcável dentro de uma tarefa.</summary>
public sealed class ItemChecklist
{
    public Guid Id { get; set; }
    public Guid TarefaId { get; set; }
    public string Texto { get; set; } = "";
    public bool Feito { get; set; }
    public int Ordem { get; set; }
}
