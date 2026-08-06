namespace GEA.Core.Modelos;

/// <summary>Subitem marcável dentro de uma tarefa.</summary>
public sealed class ItemChecklist
{
    public int Id { get; set; }
    public int TarefaId { get; set; }
    public string Texto { get; set; } = "";
    public bool Feito { get; set; }
    public int Ordem { get; set; }
}
