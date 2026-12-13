using System.IO.Compression;
using System.Xml.Linq;

namespace Verao.Core.Importacao;

/// <summary>
/// Lê a primeira aba de uma planilha .xlsx — sem Excel e sem biblioteca. Um
/// .xlsx é um .zip de XML: os textos ficam numa tabela à parte
/// (<c>sharedStrings.xml</c>) e cada célula da aba aponta para um deles.
///
/// Só lê. Devolve cada linha como lista de textos, com as células vazias no
/// meio preenchidas por "" (uma célula pulada no XML não é uma coluna a menos).
/// Fórmulas valem pelo valor que o Excel guardou; datas chegam como o número
/// de série do Excel, e quem precisar de data converte.
/// </summary>
public static class Planilha
{
    private static readonly XNamespace Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace Pacote = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>As linhas da primeira aba. Lança <see cref="InvalidDataException"/> se não for um .xlsx.</summary>
    public static List<List<string>> LerPrimeiraAba(byte[] xlsx)
    {
        // Um arquivo que não é zip faz o .NET lançar uma mensagem em inglês técnico;
        // a pessoa precisa ler que o arquivo escolhido não serve.
        ZipArchive zip;
        try { zip = new ZipArchive(new MemoryStream(xlsx), ZipArchiveMode.Read); }
        catch (InvalidDataException) { throw new InvalidDataException("O arquivo não é uma planilha do Excel (.xlsx)."); }

        using var _ = zip;

        if (zip.GetEntry("xl/workbook.xml") is null)
            throw new InvalidDataException("O arquivo não é uma planilha do Excel (.xlsx).");

        var textos = LerTextosCompartilhados(zip);
        var caminhoDaAba = AcharPrimeiraAba(zip);

        var aba = zip.GetEntry(caminhoDaAba)
                  ?? throw new InvalidDataException("A planilha não tem nenhuma aba para ler.");
        using var s = aba.Open();
        var doc = XDocument.Load(s);

        var linhas = new List<List<string>>();
        foreach (var linha in doc.Descendants(Ns + "row"))
        {
            var celulas = new SortedDictionary<int, string>();

            foreach (var c in linha.Elements(Ns + "c"))
            {
                var coluna = IndiceDaColuna((string?)c.Attribute("r") ?? "A1");
                celulas[coluna] = ValorDaCelula(c, textos);
            }

            if (celulas.Count == 0) continue;

            var tamanho = celulas.Keys.Max() + 1;
            var valores = new List<string>(tamanho);
            for (var i = 0; i < tamanho; i++)
                valores.Add(celulas.TryGetValue(i, out var v) ? v : "");
            linhas.Add(valores);
        }
        return linhas;
    }

    private static List<string> LerTextosCompartilhados(ZipArchive zip)
    {
        var lista = new List<string>();
        if (zip.GetEntry("xl/sharedStrings.xml") is not { } e) return lista;

        using var s = e.Open();
        foreach (var si in XDocument.Load(s).Descendants(Ns + "si"))
            // Um texto pode vir partido em vários trechos (rich text): emenda tudo.
            lista.Add(string.Concat(si.Descendants(Ns + "t").Select(t => t.Value)));
        return lista;
    }

    /// <summary>A primeira aba da pasta de trabalho, na ordem em que o Excel a mostra.</summary>
    private static string AcharPrimeiraAba(ZipArchive zip)
    {
        using var wb = zip.GetEntry("xl/workbook.xml")!.Open();
        var primeira = XDocument.Load(wb).Descendants(Ns + "sheet").FirstOrDefault()
                       ?? throw new InvalidDataException("A planilha não tem nenhuma aba.");
        var id = (string?)primeira.Attribute(Rel + "id");

        if (zip.GetEntry("xl/_rels/workbook.xml.rels") is { } rels && id is not null)
        {
            using var rs = rels.Open();
            var alvo = XDocument.Load(rs).Descendants(Pacote + "Relationship")
                .FirstOrDefault(r => (string?)r.Attribute("Id") == id)?.Attribute("Target")?.Value;

            if (alvo is not null)
                return alvo.StartsWith('/') ? alvo.TrimStart('/') : "xl/" + alvo.Replace("xl/", "");
        }
        return "xl/worksheets/sheet1.xml";
    }

    private static string ValorDaCelula(XElement c, List<string> textos)
    {
        var tipo = (string?)c.Attribute("t");

        if (tipo == "inlineStr")
            return string.Concat(c.Descendants(Ns + "t").Select(t => t.Value));

        var v = c.Element(Ns + "v")?.Value ?? "";
        if (tipo == "s" && int.TryParse(v, out var i) && i >= 0 && i < textos.Count)
            return textos[i];

        return v;
    }

    /// <summary>"A" é 0, "B" é 1, "AA" é 26.</summary>
    private static int IndiceDaColuna(string referencia)
    {
        var n = 0;
        foreach (var ch in referencia)
        {
            if (!char.IsLetter(ch)) break;
            n = n * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
        }
        return n - 1;
    }
}
