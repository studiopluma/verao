namespace Verao.Core.Modelos;

/// <summary>
/// Uma lista de tarefas pronta, para não começar todo projeto do zero.
///
/// O modelo guarda a receita — as tarefas, em que etapa cada uma entra, quanto
/// tempo leva, o que precisa vir antes e o checklist de conferência. Não guarda
/// datas nem responsáveis: essas são do projeto, e nascem quando o modelo é
/// aplicado.
/// </summary>
public sealed class ModeloProjeto
{
    public Guid Id { get; set; }
    public string Nome { get; set; } = "";
    public string Descricao { get; set; } = "";
    public DateTime CriadoEm { get; set; } = DateTime.Now;
}

/// <summary>Uma tarefa dentro de um modelo.</summary>
public sealed class ModeloTarefa
{
    public Guid Id { get; set; }
    public Guid ModeloId { get; set; }

    public string Etapa { get; set; } = "";
    public string Titulo { get; set; } = "";
    public string Descricao { get; set; } = "";

    public Prioridade Prioridade { get; set; } = Prioridade.Media;
    public int DuracaoDias { get; set; } = 1;
    public int FolgaDias { get; set; }

    /// <summary>Outra tarefa do mesmo modelo que precisa terminar antes.</summary>
    public Guid? DependeDe { get; set; }

    public int Ordem { get; set; }
}

/// <summary>Um item de conferência de uma tarefa do modelo.</summary>
public sealed class ModeloItem
{
    public Guid Id { get; set; }
    public Guid ModeloTarefaId { get; set; }
    public string Texto { get; set; } = "";
    public int Ordem { get; set; }
}
