namespace Verao.Core.Modelos;

/// <summary>Um trabalho do escritório. Toda tarefa pertence a um projeto.</summary>
public sealed class Projeto
{
    public Guid Id { get; set; }
    public string Nome { get; set; } = "";

    /// <summary>Código curto que aparece no cartão, ex. "RVN".</summary>
    public string Codigo { get; set; } = "";

    /// <summary>
    /// Nome do cliente. Quando há vínculo com um contato, guarda o nome dele
    /// para que a lista continue legível sem consultar outra tabela; sem
    /// vínculo, é texto livre.
    /// </summary>
    public string Cliente { get; set; } = "";

    /// <summary>Contato ligado a este projeto, quando houver.</summary>
    public Guid? ContatoId { get; set; }

    public bool ClienteCadastrado => ContatoId is not null;

    public SituacaoProjeto Situacao { get; set; } = SituacaoProjeto.Ativo;

    public DateOnly? Inicio { get; set; }
    public DateOnly? Entrega { get; set; }

    public DateTime CriadoEm { get; set; } = DateTime.Now;

    /// <summary>
    /// Tipo do projeto para fins de precificação — liga ao fator m²/hora que
    /// converte o Valor da Hora Técnica em valor por metro quadrado. Sem
    /// tipo, o projeto não entra na conta do financeiro nem na recalibração
    /// do fator.
    /// </summary>
    public Guid? TipoProjetoId { get; set; }

    /// <summary>
    /// Área construída em m². Começa com a estimativa usada para orçar e
    /// pode ser corrigida a qualquer momento — o uso esperado é corrigir
    /// para a área real quando o projeto é dado como concluído, para que a
    /// recalibração do fator meça produtividade de verdade, não a estimativa
    /// inicial.
    /// </summary>
    public double? AreaConstruida { get; set; }

    /// <summary>Id da pasta deste projeto no Google Drive, quando já criada
    /// — ver servidor/28_pasta_drive_projeto.sql.</summary>
    public string? PastaDriveId { get; set; }

    /// <summary>Aparece nas listas de escolha e no quadro.</summary>
    public bool Visivel => Situacao != SituacaoProjeto.Arquivado;

    public bool EstaAtrasado(DateOnly hoje) =>
        Situacao is SituacaoProjeto.Ativo or SituacaoProjeto.Pausado
        && Entrega is { } e && e < hoje;
}
