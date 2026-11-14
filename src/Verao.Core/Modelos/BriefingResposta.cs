namespace Verao.Core.Modelos;

/// <summary>
/// Uma resposta enviada pelo formulário público de Briefing — um lead. Quem
/// grava a linha de verdade é a função <c>enviar_resposta_briefing</c> no
/// servidor, direto pelo visitante anônimo (ver
/// claude/verao-publicacao-briefing.md); o Verão só lê, nunca escreve aqui.
///
/// <see cref="RespostasJson"/> guarda o objeto bruto que o site mandou —
/// chave = <see cref="BlocoFormulario.Id"/>, valor = o que a pessoa
/// respondeu naquele bloco. Ver <see cref="FormatadorRespostaBriefing"/>
/// para transformar isso em texto legível, e
/// <see cref="EstimadorPrecoBriefing"/> para o valor estimado do projeto.
/// </summary>
public sealed class BriefingResposta
{
    public Guid Id { get; set; }
    public string Nome { get; set; } = "";
    public string Email { get; set; } = "";
    public string Telefone { get; set; } = "";
    public string Endereco { get; set; } = "";
    public string RespostasJson { get; set; } = "{}";
    public DateTime CriadoEm { get; set; }
}
