namespace Verao.Core.Modelos;

public sealed class Tarefa
{
    public Guid Id { get; set; }
    public string Titulo { get; set; } = "";
    public string Descricao { get; set; } = "";

    public Guid? ProjetoId { get; set; }
    public Guid? MembroId { get; set; }
    public Guid ColunaId { get; set; }

    public Prioridade Prioridade { get; set; } = Prioridade.Media;

    /// <summary>
    /// Fase do trabalho a que a tarefa pertence: "Levantamento", "Anteprojeto",
    /// "Aprovação". Vem dos modelos e agrupa o quadro e o cronograma.
    ///
    /// Não confundir com a coluna: a etapa é do trabalho e não muda, a coluna é
    /// do andamento e muda o tempo todo. Uma tarefa de anteprojeto vai de "a
    /// fazer" a "concluído" continuando de anteprojeto.
    /// </summary>
    public string Etapa { get; set; } = "";

    /// <summary>
    /// Data limite acordada. É um compromisso, não a barra do cronograma:
    /// a barra vem de Inicio mais Duracao.
    /// </summary>
    public DateOnly? Prazo { get; set; }

    /// <summary>Início planejado. Ignorado quando a tarefa depende de outra.</summary>
    public DateOnly? Inicio { get; set; }

    /// <summary>Quantos dias a execução deve levar. Mínimo de um.</summary>
    public int DuracaoDias { get; set; } = 1;

    /// <summary>
    /// Tarefa que precisa terminar antes desta começar. Só pode ser do mesmo
    /// projeto, e a corrente não pode voltar sobre si mesma.
    /// </summary>
    public Guid? DependeDe { get; set; }

    /// <summary>
    /// Dias úteis de espera entre o fim da tarefa anterior e o começo desta.
    /// Zero significa emendar. É o que permite empurrar só o começo de uma
    /// tarefa, abrindo um vão, sem mexer em quem vem depois.
    /// </summary>
    public int FolgaDias { get; set; }

    /// <summary>Posição dentro da coluna. Menor number aparece em cima.</summary>
    public int Ordem { get; set; }

    public DateTime CriadaEm { get; set; } = DateTime.Now;
    public DateTime? ConcluidaEm { get; set; }

    /// <summary>De qual template esta tarefa veio, quando veio de um —
    /// ver servidor/27_modelo_origem_tarefa.sql. Gravado só na criação
    /// (RepositorioModelos.AplicarModelo); editar a tarefa depois não muda
    /// isto, e por isso não faz parte de SalvarTarefa.</summary>
    public Guid? ModeloOrigemId { get; set; }

    /// <summary>Vencida e ainda não concluída.</summary>
    public bool EstaAtrasada(DateOnly hoje) =>
        ConcluidaEm is null && Prazo is { } p && p < hoje;
}
