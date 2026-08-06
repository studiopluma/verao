namespace GEA.Core.Modelos;

/// <summary>Um trabalho do escritório. Toda tarefa pertence a um projeto.</summary>
public sealed class Projeto
{
    public int Id { get; set; }
    public string Nome { get; set; } = "";

    /// <summary>Código curto que aparece no cartão, ex. "RVN".</summary>
    public string Codigo { get; set; } = "";

    /// <summary>
    /// Nome do cliente em texto livre. Quando existir o módulo de Contatos,
    /// isto vira um vínculo com o cadastro.
    /// </summary>
    public string Cliente { get; set; } = "";

    public SituacaoProjeto Situacao { get; set; } = SituacaoProjeto.Ativo;

    public DateOnly? Inicio { get; set; }
    public DateOnly? Entrega { get; set; }

    public DateTime CriadoEm { get; set; } = DateTime.Now;

    /// <summary>Aparece nas listas de escolha e no quadro.</summary>
    public bool Visivel => Situacao != SituacaoProjeto.Arquivado;

    public bool EstaAtrasado(DateOnly hoje) =>
        Situacao is SituacaoProjeto.Ativo or SituacaoProjeto.Pausado
        && Entrega is { } e && e < hoje;
}
