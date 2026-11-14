using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Verao.Core.Geracao;
using Verao.Core.Modelos;

/// <summary>
/// Campos "por pessoa" ({{equipe.NOME.campo}} e {{contatos.NOME.campo}}) e a limpeza do realce do campo:
/// qualquer pessoa da equipe, ou qualquer contato, pode ser citada num modelo; o realce amarelo que o
/// editor põe nos campos some do que foi preenchido, mas o realce que a pessoa pôs por conta própria fica.
/// </summary>
public static class TesteCamposPorPessoa
{
    private static int _falhas;

    private static void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok    " : "FALHOU")}  {nome}{(detalhe.Length > 0 ? "  -> " + detalhe : "")}");
        if (!ok) _falhas++;
    }

    /// <summary>Um .docx mínimo, só com o necessário para abrir: o parágrafo vem pronto.</summary>
    private static byte[] Docx(string paragrafosXml)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Parte(string nome, string conteudo)
            {
                var e = zip.CreateEntry(nome);
                using var w = new StreamWriter(e.Open(), new UTF8Encoding(false));
                w.Write(conteudo);
            }
            Parte("[Content_Types].xml", """<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>""");
            Parte("_rels/.rels", """<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>""");
            Parte("word/document.xml", $"""<?xml version="1.0" encoding="UTF-8"?><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>{paragrafosXml}<w:sectPr/></w:body></w:document>""");
        }
        return ms.ToArray();
    }

    private static string Run(string texto, string propriedades = "") =>
        $"<w:r><w:rPr><w:rFonts w:ascii=\"Trebuchet MS\" w:hAnsi=\"Trebuchet MS\"/><w:sz w:val=\"20\"/>{propriedades}</w:rPr><w:t xml:space=\"preserve\">{texto}</w:t></w:r>";

    private static string XmlDe(byte[] docx)
    {
        using var z = new ZipArchive(new MemoryStream(docx));
        using var r = new StreamReader(z.GetEntry("word/document.xml")!.Open(), Encoding.UTF8);
        return r.ReadToEnd();
    }

    public static bool Rodar()
    {
        _falhas = 0;

        var contexto = new ContextoDoDocumento
        {
            Equipe =
            [
                new Membro { Nome = "Ana Exemplo", Cargo = "Arquiteta e Urbanista", Email = "ana@exemplo.arq", Telefone = "11977776666", Documento = "11144477735" },
                new Membro { Nome = "Dr. João Silva", Cargo = "Engenheiro", Email = "joao@eng.com" },
                new Membro { Nome = "Ana Exemplo", Cargo = "OUTRA Ana (nome repetido)" },
            ],
            Contatos =
            [
                new Contato { Nome = "Família Duarte", Documento = "11144477735", Email = "duarte@exemplo.com", Cidade = "São Paulo", Uf = "SP" },
                new Contato { Nome = "Construtora Alfa", Documento = "12345678000195", Telefone = "1133334444" },
            ],
            Hoje = new DateTime(2026, 11, 13),
        };
        var d = CatalogoDeCampos.Resolver(contexto);

        // ---------------------------------------------------------- reconhecer o formato
        Confere("1  equipe.ana exemplo.nome é um campo conhecido", CatalogoDeCampos.EhConhecida("equipe.Ana Exemplo.nome"));
        Confere("1b maiúscula e espaço sobrando não importam", CatalogoDeCampos.EhConhecida("  Equipe.ANA   exemplo.NOME "));
        Confere("1c nome com ponto funciona (Dr. João)", CatalogoDeCampos.EhConhecida("equipe.dr. joão silva.email"));
        Confere("1d contatos.família duarte.documento é conhecido", CatalogoDeCampos.EhConhecida("contatos.Família Duarte.documento"));
        Confere("1e campo que não existe NÃO é conhecido (vira campo manual)", !CatalogoDeCampos.EhConhecida("equipe.ana exemplo.altura"));
        Confere("1f sem nome entre o grupo e o campo NÃO é conhecido", !CatalogoDeCampos.EhConhecida("equipe.nome") && !CatalogoDeCampos.EhConhecida("contatos.email"));
        Confere("1g o contato do projeto continua sendo contato.* (sem confundir com contatos.*)", CatalogoDeCampos.EhConhecida("contato.nome"));

        // ---------------------------------------------------------- os valores
        Confere("2  nome, cargo e e-mail da Ana", d[CatalogoDeCampos.ChaveDaEquipe("ANA EXEMPLO", "nome")] == "Ana Exemplo"
                && d["equipe.ana exemplo.cargo"] == "Arquiteta e Urbanista" && d["equipe.ana exemplo.email"] == "ana@exemplo.arq");
        Confere("2b telefone e CPF saem formatados", d["equipe.ana exemplo.telefone"] == "(11) 97777-6666" && d["equipe.ana exemplo.documento"] == "111.444.777-35");
        Confere("2c nome repetido: vale a primeira da lista", d["equipe.ana exemplo.cargo"] != "OUTRA Ana (nome repetido)");
        Confere("2d o Dr. João entra pelo nome com ponto", d["equipe.dr. joão silva.email"] == "joao@eng.com");
        Confere("2e contato do cadastro: CPF, cidade e tipo", d["contatos.família duarte.documento"] == "111.444.777-35"
                && d["contatos.família duarte.tipo_documento"] == "CPF" && d["contatos.família duarte.cidade"] == "São Paulo");
        Confere("2f contato com CNPJ: formatado e tipo CNPJ", d["contatos.construtora alfa.documento"] == "12.345.678/0001-95"
                && d["contatos.construtora alfa.tipo_documento"] == "CNPJ");
        Confere("2g os campos de antes seguem iguais (hoje.dia, hoje.mes)", d["hoje.dia"] == "13" && d["hoje.mes"] == "novembro");

        // ---------------------------------------------------------- preencher e o realce
        var realce = "<w:highlight w:val=\"yellow\"/>";
        var docx = Docx(
            "<w:p>" + Run("Responsável: ") + Run("{{equipe.Ana Exemplo.nome}}", realce) + Run(", ") + Run("{{equipe.Ana Exemplo.cargo}}", realce) + "</w:p>" +
            "<w:p>" + Run("ATENÇÃO: este trecho foi realçado pela pessoa, não é campo.", realce) + "</w:p>" +
            // um campo PARTIDO em três pedaços de formatação (o Word faz isso sem avisar)
            "<w:p>" + Run("{{contatos.Famí", realce) + Run("lia Duarte.em") + Run("ail}}", realce) + "</w:p>" +
            "<w:p>" + Run("Quem é: ") + Run("{{equipe.Fulano de Tal.nome}}", realce) + "</w:p>" +
            "<w:p>" + Run("Antigo: ") + Run("{{contato.nome}}", "<w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"FBE8B0\"/>") + "</w:p>");

        var campos = Docx_Campos(docx);
        Confere("3  o motor acha os 5 campos do documento", campos.Count == 5, string.Join(" | ", campos.Select(c => c.Chave)));
        Confere("3b os de pessoa contam como conhecidos; o manual não existe aqui", campos.All(c => c.Conhecido));
        Confere("3c o campo partido em 3 pedaços é achado inteiro", campos.Any(c => c.Chave == "contatos.família duarte.email"));

        var semDado = Gerador.ConhecidosSemDado(campos, d).Select(c => c.Chave).ToList();
        Confere("4  pessoa que não existe vira 'sem dado' (o documento avisa, não some em silêncio)",
                semDado.Contains("equipe.fulano de tal.nome") && !semDado.Contains("equipe.ana exemplo.nome"), string.Join(",", semDado));

        var pronto = Verao.Core.Geracao.Docx.Preencher(docx, Gerador.Montar(d, new Dictionary<string, string>()));
        var xml = XmlDe(pronto);
        var texto = Regex.Replace(Regex.Replace(xml, "</w:p>", "\n"), "<[^>]+>", "");

        Confere("5  os campos preenchidos entram", texto.Contains("Responsável: Ana Exemplo, Arquiteta e Urbanista"), Regex.Match(texto, "Responsável[^\n]*").Value);
        Confere("5b o campo partido em 3 pedaços é trocado inteiro", texto.Contains("duarte@exemplo.com") && !texto.Contains("{{contatos"));
        Confere("5c a pessoa que não existe fica VISÍVEL como {{...}}", texto.Contains("{{equipe.Fulano de Tal.nome}}") || texto.Contains("{{equipe.fulano de tal.nome}}"));

        // O realce amarelo: some do que foi preenchido, FICA no que a pessoa realçou e no campo que não foi preenchido.
        var paragrafos = Regex.Matches(xml, "<w:p>.*?</w:p>", RegexOptions.Singleline).Select(m => m.Value).ToList();
        Confere("6  nenhum realce sobra no parágrafo preenchido (Ana)", !paragrafos[0].Contains("w:highlight"));
        Confere("6b o realce que a pessoa pôs por conta própria FICA", paragrafos[1].Contains("w:highlight"));
        Confere("6c o campo partido preenchido também perde o realce", !paragrafos[2].Contains("w:highlight"));
        Confere("6d o campo NÃO preenchido continua realçado (para ninguém deixar passar)", paragrafos[3].Contains("w:highlight"));
        Confere("6e o sombreado antigo dos modelos (FBE8B0) também sai do preenchido", !paragrafos[4].Contains("FBE8B0"));
        Confere("6f a fonte e o tamanho continuam nos trechos preenchidos", paragrafos[0].Contains("Trebuchet MS") && paragrafos[0].Contains("w:sz w:val=\"20\""));

        Console.WriteLine(_falhas == 0 ? "TODOS OS CASOS PASSARAM" : $"{_falhas} CASO(S) FALHARAM");
        return _falhas == 0;
    }

    private static List<CampoDoModelo> Docx_Campos(byte[] b) => Verao.Core.Geracao.Docx.Campos(b);
}
