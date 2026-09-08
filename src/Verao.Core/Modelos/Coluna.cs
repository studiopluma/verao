namespace Verao.Core.Modelos;

/// <summary>Uma raia do quadro. O nome e a quantidade são livres.</summary>
public sealed class Coluna
{
    public Guid Id { get; set; }
    public string Nome { get; set; } = "";
    public int Ordem { get; set; }

    /// <summary>
    /// Marca a coluna que representa trabalho encerrado. Tarefas que chegam
    /// aqui recebem data de conclusão e param de contar como atrasadas.
    /// </summary>
    public bool Conclui { get; set; }
}
