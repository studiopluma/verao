namespace Verao.Core.Modelos;

/// <summary>
/// Uma FASE: um grupo de templates ("Estudo", "Anteprojeto", "Executivo"). O projeto contrata
/// fases; quem contratou só a Fase 1 não recebe as tarefas da Fase 3 (M4, pedido do dono).
/// </summary>
public sealed class ModeloGrupo
{
    public Guid Id { get; set; }
    public string Nome { get; set; } = "";
    public int Ordem { get; set; }
}

/// <summary>
/// Em que ponto está uma fase NUM projeto. Sempre calculado a partir das tarefas, nunca
/// gravado ("valor derivado não se guarda"): quem conclui a última tarefa muda o estado sem
/// ninguém precisar lembrar de atualizar nada.
/// </summary>
public enum EstadoDaFase
{
    /// <summary>A fase não foi contratada neste projeto.</summary>
    NaoContratada,

    /// <summary>Contratada, mas nenhuma tarefa dela foi criada ainda.</summary>
    Falta,

    /// <summary>Tem tarefas e alguma ainda está aberta.</summary>
    EmAndamento,

    /// <summary>Tem tarefas e todas estão concluídas.</summary>
    Executada,
}

public static class Fases
{
    /// <summary>
    /// A regra do estado, pura. <paramref name="contratada"/>: o projeto marcou a fase.
    /// <paramref name="tarefas"/>: quantas tarefas do projeto vieram de templates desta fase.
    /// <paramref name="concluidas"/>: quantas dessas já estão concluídas.
    ///
    /// Uma fase com tarefas aparece como andamento ou executada MESMO sem estar contratada:
    /// o trabalho existe (foi criado antes de a fase ser desmarcada) e esconder isso mentiria.
    /// </summary>
    public static EstadoDaFase Estado(bool contratada, int tarefas, int concluidas)
    {
        if (tarefas > 0)
            return concluidas >= tarefas ? EstadoDaFase.Executada : EstadoDaFase.EmAndamento;

        return contratada ? EstadoDaFase.Falta : EstadoDaFase.NaoContratada;
    }

    public static string Texto(EstadoDaFase estado) => estado switch
    {
        EstadoDaFase.NaoContratada => "não contratada",
        EstadoDaFase.Falta => "falta",
        EstadoDaFase.EmAndamento => "em andamento",
        EstadoDaFase.Executada => "executada",
        _ => "",
    };
}
