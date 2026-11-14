namespace Verao.Core.Modelos;

/// <summary>
/// Um ambiente do catálogo de um tipo de projeto — "Quarto", "Sala",
/// "Cozinha" — com a área média usada por duas das três estratégias de
/// cálculo do formulário público: "composição de ambientes" soma
/// quantidade × área de cada um, e "slider de área média" usa a mesma lista
/// para descrever a área escolhida em uma frase.
///
/// Vive dentro de <see cref="TipoProjeto.Ambientes"/>, como uma lista
/// pequena editada inteira de uma vez — por isso é gravado como JSON junto
/// do tipo, não numa tabela própria.
/// </summary>
public sealed class AmbientePrecificacao
{
    public string Id { get; set; } = Guid.NewGuid().ToString("n");
    public string Nome { get; set; } = "";
    public double AreaMedia { get; set; }
}
