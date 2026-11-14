namespace Verao.Core.Modelos;

/// <summary>
/// Liga uma resposta do formulário público de Briefing (<see cref="BriefingResposta"/>,
/// gravada pelo visitante anônimo) a uma etapa do funil do Acompanhamento —
/// ver servidor/25_acompanhamento_crm.sql para o porquê de ser uma tabela
/// própria, e não um campo a mais em briefing_resposta.
/// </summary>
public sealed class LeadCrm
{
    public Guid Id { get; set; }
    public Guid BriefingRespostaId { get; set; }

    /// <summary>Nulo enquanto a coluna que continha este lead é apagada — o
    /// lead não some, só fica "sem etapa" até alguém arrastar de volta.</summary>
    public Guid? ColunaId { get; set; }

    public int Ordem { get; set; }

    /// <summary>1 a 5, ou nulo. Quando preenchida, vale por cima da
    /// temperatura calculada das respostas com flag — ver
    /// servidor/26_temperatura_manual_lead.sql.</summary>
    public int? TemperaturaManual { get; set; }

    /// <summary>O projeto criado a partir deste lead, quando houver — é por
    /// aqui que o Verão sabe em qual pasta do Drive colocar os arquivos que
    /// chegarem depois pelo Briefing. Ver
    /// servidor/29_briefing_upload_arquivo.sql.</summary>
    public Guid? ProjetoId { get; set; }

    /// <summary>Nome da pasta local (dentro da raiz que <see cref="ArquivosViewModel"/>
    /// sabe achar) criada sozinha assim que o primeiro arquivo deste lead
    /// chegou — nulo enquanto não chegou nenhum. Existe antes de qualquer
    /// projeto, porque nem todo lead vira um; quando um projeto nasce daqui,
    /// ele herda este nome em vez de criar pasta nova. Ver
    /// servidor/31_lead_pasta_local.sql.</summary>
    public string? PastaLocal { get; set; }
}
