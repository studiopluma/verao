namespace Verao.Core.Modelos;

/// <summary>As categorias com que o escritório agrupa os modelos. "Outro" é o caso dos personalizados.</summary>
public static class CategoriasDeDocumento
{
    public static readonly IReadOnlyList<string> Todas =
        ["Contrato", "Proposta", "Recibo", "Memorial", "Outro"];

    public const string Padrao = "Outro";

    public static string Normalizar(string? categoria) =>
        Todas.FirstOrDefault(c => string.Equals(c, categoria?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Padrao;
}

/// <summary>
/// Um modelo de documento do escritório. O arquivo .docx em si não vem junto
/// nas listas (são centenas de KB): quem precisa dele pede por
/// <c>ObterConteudoDoModelo</c>.
/// </summary>
public sealed class DocumentoModelo
{
    /// <summary>O maior .docx aceito: o arquivo viaja em base64 (um terço maior) no mesmo pedido de todo o resto.</summary>
    public const int TamanhoMaximoEmBytes = 3 * 1024 * 1024;

    public Guid Id { get; set; }
    public string Nome { get; set; } = "";
    public string Categoria { get; set; } = CategoriasDeDocumento.Padrao;
    public string Descricao { get; set; } = "";
    public string NomeArquivo { get; set; } = "modelo.docx";
    public DateTime CriadoEm { get; set; } = DateTime.Now;

    /// <summary>Tamanho do arquivo, só para mostrar ("48 KB").</summary>
    public int TamanhoEmBytes { get; set; }
}

/// <summary>Uma linha do histórico: o que foi gerado, de qual modelo, para quem e quando.</summary>
public sealed class DocumentoGerado
{
    public Guid Id { get; set; }
    public Guid? ModeloId { get; set; }
    public string ModeloNome { get; set; } = "";
    public Guid? ProjetoId { get; set; }
    public Guid? ContatoId { get; set; }
    public string NomeArquivo { get; set; } = "";
    public Guid? GeradoPor { get; set; }
    public DateTime GeradoEm { get; set; } = DateTime.Now;
}
