namespace GEA.Core.Modelos;

/// <summary>Um trabalho do escritório. Toda tarefa pertence a um projeto.</summary>
public sealed class Projeto
{
    public int Id { get; set; }
    public string Nome { get; set; } = "";

    /// <summary>Código curto que aparece no cartão, ex. "CS-24".</summary>
    public string Codigo { get; set; } = "";

    public string Cliente { get; set; } = "";
    public bool Ativo { get; set; } = true;
    public DateTime CriadoEm { get; set; } = DateTime.Now;
}
