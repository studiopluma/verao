using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Verao.Core.Geracao;

/// <summary>Um campo encontrado num modelo: <c>{{contato.nome}}</c> ou <c>{{Prazo de entrega}}</c>.</summary>
/// <param name="Chave">A chave normalizada (minúscula, sem espaços nas pontas), para comparar.</param>
/// <param name="Rotulo">Como o modelo escreveu — é o que se mostra à pessoa nos campos manuais.</param>
/// <param name="Conhecido">O aplicativo sabe preencher sozinho (está no catálogo).</param>
public sealed record CampoDoModelo(string Chave, string Rotulo, bool Conhecido);

/// <summary>
/// Lê e preenche modelos .docx — sem Word, sem biblioteca: um .docx é um .zip
/// de arquivos XML, e o texto mora em <c>word/document.xml</c> (e nos
/// cabeçalhos e rodapés).
///
/// O problema que justifica a existência desta classe é que o Word PARTE o
/// texto em pedaços (runs) sem avisar: quem digita <c>{{contato.nome}}</c>
/// muitas vezes acaba com "{{", "contato", ".nome" e "}}" em quatro pedaços
/// diferentes, por causa de uma correção ortográfica, de uma edição no meio ou
/// de um negrito aplicado e desfeito. Trocar texto pedaço por pedaço não acha o
/// marcador. Aqui o parágrafo é lido INTEIRO, o marcador é procurado no texto
/// corrido, e o valor entra no pedaço onde o marcador COMEÇA — herdando a
/// formatação (fonte, negrito) dali; os pedaços seguintes que o marcador
/// ocupava são esvaziados.
///
/// Limite: um marcador não pode atravessar dois parágrafos. Se isso acontecer,
/// ele não é encontrado e fica visível no documento gerado.
/// </summary>
public static class Docx
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace Xml = "http://www.w3.org/XML/1998/namespace";

    private static readonly Regex Marcador = new(@"\{\{\s*([^{}]+?)\s*\}\}", RegexOptions.Compiled);

    /// <summary>Os arquivos do .docx que carregam texto do documento.</summary>
    private static bool CarregaTexto(string nome) =>
        nome == "word/document.xml"
        || nome == "word/footnotes.xml"
        || nome == "word/endnotes.xml"
        || (nome.StartsWith("word/header", StringComparison.Ordinal) && nome.EndsWith(".xml", StringComparison.Ordinal))
        || (nome.StartsWith("word/footer", StringComparison.Ordinal) && nome.EndsWith(".xml", StringComparison.Ordinal));

    // ------------------------------------------------------------------ validar

    /// <summary>
    /// Confere que o arquivo é mesmo um .docx — o que a pessoa escolheu pode ser
    /// um .doc antigo, um PDF renomeado, ou um arquivo corrompido, e descobrir
    /// isso na hora de importar é melhor que na hora de gerar.
    /// </summary>
    public static bool EhValido(byte[] bytes, out string motivo)
    {
        motivo = "";
        try
        {
            using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);

            if (zip.GetEntry("[Content_Types].xml") is null || zip.GetEntry("word/document.xml") is null)
            {
                motivo = "O arquivo não é um documento do Word (.docx). Se for um .doc antigo, abra no Word e salve como .docx.";
                return false;
            }

            using var s = zip.GetEntry("word/document.xml")!.Open();
            XDocument.Load(s);
            return true;
        }
        catch (InvalidDataException)
        {
            motivo = "O arquivo não é um documento do Word (.docx) ou está corrompido.";
            return false;
        }
        catch (XmlException)
        {
            motivo = "O conteúdo do documento está corrompido.";
            return false;
        }
    }

    // ------------------------------------------------------------------ campos

    /// <summary>Todos os campos do modelo, sem repetir, na ordem em que aparecem.</summary>
    public static List<CampoDoModelo> Campos(byte[] docx)
    {
        var vistos = new Dictionary<string, CampoDoModelo>();

        foreach (var (_, doc) in LerPartes(docx))
            foreach (var p in doc.Descendants(W + "p"))
            {
                var texto = TextoDoParagrafo(p, out _);
                if (!texto.Contains("{{", StringComparison.Ordinal)) continue;

                foreach (Match m in Marcador.Matches(texto))
                {
                    var rotulo = string.Join(' ', m.Groups[1].Value.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries));
                    var chave = CatalogoDeCampos.Normalizar(rotulo);
                    if (!vistos.ContainsKey(chave))
                        vistos[chave] = new CampoDoModelo(chave, rotulo, CatalogoDeCampos.EhConhecida(chave));
                }
            }

        return [.. vistos.Values];
    }

    // ---------------------------------------------------------------- preencher

    /// <summary>
    /// Devolve uma cópia do modelo com os campos trocados pelos valores.
    /// <paramref name="valorDe"/> recebe a chave normalizada e devolve o texto;
    /// <c>null</c> deixa o marcador como está (visível no documento, para não
    /// passar despercebido).
    /// </summary>
    public static byte[] Preencher(byte[] docx, Func<string, string?> valorDe)
    {
        using var origem = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
        using var saida = new MemoryStream();

        using (var destino = new ZipArchive(saida, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entrada in origem.Entries)
            {
                var nova = destino.CreateEntry(entrada.FullName, CompressionLevel.Optimal);
                nova.LastWriteTime = entrada.LastWriteTime;

                using var le = entrada.Open();
                using var escreve = nova.Open();

                if (entrada.Length == 0 || !CarregaTexto(entrada.FullName))
                {
                    le.CopyTo(escreve);
                    continue;
                }

                var doc = XDocument.Load(le);
                foreach (var p in doc.Descendants(W + "p").ToList())
                    PreencherParagrafo(p, valorDe);

                using var w = XmlWriter.Create(escreve, new XmlWriterSettings
                {
                    Encoding = new UTF8Encoding(false),
                    OmitXmlDeclaration = false
                });
                doc.Save(w);
            }
        }

        return saida.ToArray();
    }

    // ------------------------------------------------------------------- miolo

    private static IEnumerable<(string Nome, XDocument Doc)> LerPartes(byte[] docx)
    {
        using var zip = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
        foreach (var e in zip.Entries.Where(e => CarregaTexto(e.FullName) && e.Length > 0))
        {
            using var s = e.Open();
            yield return (e.FullName, XDocument.Load(s));
        }
    }

    /// <summary>O texto corrido do parágrafo: todos os pedaços (w:t) emendados.</summary>
    private static string TextoDoParagrafo(XElement p, out List<XElement> pedacos)
    {
        pedacos = [.. p.Descendants(W + "t")];
        return string.Concat(pedacos.Select(t => t.Value));
    }

    private static void PreencherParagrafo(XElement p, Func<string, string?> valorDe)
    {
        var todo = TextoDoParagrafo(p, out var pedacos);
        if (pedacos.Count == 0 || !todo.Contains("{{", StringComparison.Ordinal)) return;

        // Só os marcadores que têm valor; os outros ficam como estão.
        var trocas = new List<(int Inicio, int Fim, string Valor)>();
        foreach (Match m in Marcador.Matches(todo))
        {
            var valor = valorDe(CatalogoDeCampos.Normalizar(m.Groups[1].Value));
            if (valor is not null) trocas.Add((m.Index, m.Index + m.Length, LimparParaXml(valor)));
        }
        if (trocas.Count == 0) return;

        // Cada pedaço é reconstruído a partir do texto ORIGINAL: o que sobra do
        // pedaço fora dos marcadores, mais o valor no pedaço onde o marcador
        // começa. Trocar de trás para frente dentro do mesmo pedaço desalinharia
        // as posições; reconstruir não tem esse problema.
        var inicios = new int[pedacos.Count];
        var fins = new int[pedacos.Count];
        var posicao = 0;
        for (var i = 0; i < pedacos.Count; i++)
        {
            inicios[i] = posicao;
            posicao += pedacos[i].Value.Length;
            fins[i] = posicao;
        }

        var novos = new string[pedacos.Count];
        for (var i = 0; i < pedacos.Count; i++)
        {
            var sb = new StringBuilder();
            var pos = inicios[i];

            foreach (var (ini, fim, valor) in trocas)
            {
                if (fim <= inicios[i] || ini >= fins[i]) continue;   // não toca este pedaço

                var comeco = Math.Max(ini, inicios[i]);
                sb.Append(todo, pos, comeco - pos);
                if (ini >= inicios[i]) sb.Append(valor);             // o valor entra onde o marcador começa
                pos = Math.Min(fim, fins[i]);
            }

            sb.Append(todo, pos, fins[i] - pos);
            novos[i] = sb.ToString();
        }

        for (var i = 0; i < pedacos.Count; i++)
            if (novos[i] != pedacos[i].Value)
            {
                DefinirTexto(pedacos[i], novos[i]);
                TirarDestaqueDoCampo(pedacos[i]);
            }
    }

    /// <summary>
    /// O editor destaca cada campo (realce amarelo, <c>w:highlight</c>; os modelos antigos do escritório usam
    /// o sombreado claro <c>FBE8B0</c>). Isso é para a pessoa ENXERGAR o campo ao editar: o documento já
    /// preenchido não pode sair com manchas amarelas. Tira só dos trechos que receberam valor.
    /// </summary>
    private static void TirarDestaqueDoCampo(XElement t)
    {
        var propriedades = t.Parent?.Element(W + "rPr");
        if (propriedades is null) return;

        propriedades.Elements(W + "highlight").Remove();
        propriedades.Elements(W + "shd")
            .Where(s => string.Equals((string?)s.Attribute(W + "fill"), "FBE8B0", StringComparison.OrdinalIgnoreCase))
            .Remove();
    }

    /// <summary>
    /// Grava o texto num w:t. Quebra de linha no valor vira <c>w:br</c> dentro
    /// do mesmo trecho — o jeito de o Word fazer uma linha nova sem abrir outro
    /// parágrafo, e sem perder a formatação.
    /// </summary>
    private static void DefinirTexto(XElement t, string texto)
    {
        var linhas = texto.Split('\n');

        t.Value = linhas[0];
        t.SetAttributeValue(Xml + "space", "preserve");

        var anterior = t;
        for (var i = 1; i < linhas.Length; i++)
        {
            var br = new XElement(W + "br");
            var seguinte = new XElement(W + "t", new XAttribute(Xml + "space", "preserve"), linhas[i]);
            anterior.AddAfterSelf(br);
            br.AddAfterSelf(seguinte);
            anterior = seguinte;
        }
    }

    /// <summary>Caracteres de controle quebram o XML (e o Word recusa abrir o arquivo): saem.</summary>
    private static string LimparParaXml(string texto)
    {
        var sb = new StringBuilder(texto.Length);
        foreach (var c in texto.Replace("\r\n", "\n").Replace('\r', '\n'))
            if (c == '\n') sb.Append(c);
            else if (c == '\t') sb.Append(' ');   // tabulação dentro de w:t não aparece no Word
            else if (c >= 0x20) sb.Append(c);
        return sb.ToString();
    }
}
