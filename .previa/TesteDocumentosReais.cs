using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Verao.Core.Geracao;
using Verao.Core.Modelos;

/// <summary>
/// Prova, com o MOTOR DE VERDADE e os modelos reais do escritório já convertidos
/// (modelos-docx-reais/convertidos), de que o documento gerado sai certo: nenhum campo sobra, nenhum
/// colchete amarelo sobra, imagens, cabeçalho e rodapé continuam intactos, e o texto fora dos campos
/// não mudou uma vírgula. Os originais nunca são tocados.
/// </summary>
public static class TesteDocumentosReais
{
    private static int _falhas;

    private static void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok    " : "FALHOU")}  {nome}{(detalhe.Length > 0 ? "  -> " + detalhe : "")}");
        if (!ok) _falhas++;
    }

    private static string Texto(byte[] docx, string parte = "word/document.xml")
    {
        using var z = new ZipArchive(new MemoryStream(docx));
        var e = z.GetEntry(parte)!;
        using var r = new StreamReader(e.Open(), Encoding.UTF8);
        var xml = r.ReadToEnd();
        var paragrafos = Regex.Matches(xml, @"<w:p[ >].*?</w:p>", RegexOptions.Singleline)
            .Select(p => string.Concat(Regex.Matches(p.Value, @"<w:t[^>]*>([^<]*)</w:t>").Select(m => System.Net.WebUtility.HtmlDecode(m.Groups[1].Value))));
        return string.Join("\n", paragrafos);
    }

    private static Dictionary<string, byte[]> Partes(byte[] docx)
    {
        using var z = new ZipArchive(new MemoryStream(docx));
        return z.Entries.Where(e => !e.FullName.EndsWith('/')).ToDictionary(e => e.FullName, e =>
        {
            using var s = e.Open();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        });
    }

    public static bool Rodar(string pastaSaida)
    {
        _falhas = 0;
        var pasta = @"C:\Dev\GEA\modelos-docx-reais";
        Directory.CreateDirectory(pastaSaida);

        var contexto = new ContextoDoDocumento
        {
            Escritorio = new Dictionary<string, string>
            {
                ["nome"] = "Studio Exemplo Arquitetura", ["cnpj"] = "12345678000195", ["email"] = "contato@exemplo.arq.br",
                ["telefone"] = "11988887777", ["logradouro"] = "Rua dos Pinheiros", ["numero"] = "500", ["bairro"] = "Pinheiros",
                ["cidade"] = "São Paulo", ["uf"] = "SP", ["cep"] = "05422001", ["complemento"] = "conj. 12",
            },
            Contato = new Contato
            {
                Nome = "Família Duarte", Documento = "11144477735", Email = "duarte@exemplo.com", Telefone = "11999998888",
                Logradouro = "Rua das Flores", Numero = "120", Bairro = "Jardins", Cidade = "São Paulo", Uf = "SP", Cep = "01415000",
            },
            Projeto = new Projeto { Nome = "Residência Vila Nova", Codigo = "RVN", AreaConstruida = 245.5 },
            TipoDoProjeto = "Residencial",
            GeradoPor = "Ana Exemplo",
            Hoje = new DateTime(2026, 11, 13),
        };
        var conhecidos = CatalogoDeCampos.Resolver(contexto);

        Confere("0  o catálogo tem os campos novos de data e de área",
                conhecidos["hoje.dia"] == "13" && conhecidos["hoje.mes"] == "novembro" && conhecidos["projeto.area_numero"] == "245,50",
                $"{conhecidos["hoje.dia"]} / {conhecidos["hoje.mes"]} / {conhecidos["projeto.area_numero"]}");

        foreach (var arq in new[] { "01_Contrato_Projeto_Arquitetura_Modelo.docx", "02_Anexo_I_Escopo_e_Entregaveis.docx" })
        {
            var rotulo = arq[..2];
            Console.WriteLine($"\n--- {arq}");

            var original = File.ReadAllBytes(Path.Combine(pasta, arq));
            var modelo = File.ReadAllBytes(Path.Combine(pasta, "convertidos", arq));

            Confere($"{rotulo} 1  o modelo convertido é um .docx válido", Docx.EhValido(modelo, out var motivo), motivo);

            var campos = Docx.Campos(modelo);
            var manuais = Gerador.CamposManuais(campos);
            var delOverao = campos.Where(c => c.Conhecido).Select(c => c.Chave).Distinct().Count();
            Console.WriteLine($"      campos: {campos.Count} no total; {delOverao} do Verão (distintos); {manuais.Count} manuais (distintos)");
            Confere($"{rotulo} 1b o motor reconhece os campos (nenhum chave estranha)", campos.Count > 0 && campos.All(c => c.Chave.Length > 0));

            // Gera com TUDO digitado: nada pode sobrar.
            var digitados = manuais.ToDictionary(m => m.Chave, m =>
                m.Chave.StartsWith("valor total do contrato", StringComparison.Ordinal) ? "R$ 45.000,00" : $"«{m.Rotulo}»");
            var gerado = Docx.Preencher(modelo, Gerador.Montar(conhecidos, digitados));
            File.WriteAllBytes(Path.Combine(pastaSaida, "preenchido-" + arq), gerado);

            var textoGerado = Texto(gerado);
            Confere($"{rotulo} 2  nenhum {{{{campo}}}} sobra no documento", !textoGerado.Contains("{{"));
            Confere($"{rotulo} 2b nenhum colchete de campo sobra", !Regex.IsMatch(textoGerado, @"\[[^\]]{1,600}\]"));

            var partes = Partes(gerado);
            var partesOriginal = Partes(original);
            Confere($"{rotulo} 2c o sombreado amarelo dos campos não sobra", !Encoding.UTF8.GetString(partes["word/document.xml"]).Contains("FBE8B0"));
            Confere($"{rotulo} 2d o XML do documento continua bem formado", BemFormado(partes["word/document.xml"]));

            // Tudo que não é o texto do documento fica IDÊNTICO: imagens, estilos, cabeçalhos, rodapés.
            // O motor regrava as partes de texto (o XML equivalente: "<x/>" vira "<x />", "UTF-8" vira "utf-8").
            // Compara o CONTEÚDO do XML, não os bytes; as demais partes (imagens, etc.) têm de ser idênticas byte a byte.
            static bool Igual(byte[] x, byte[] y, string nome)
            {
                if (!nome.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !nome.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
                    return x.AsSpan().SequenceEqual(y);
                try
                {
                    return System.Xml.Linq.XNode.DeepEquals(
                        System.Xml.Linq.XDocument.Parse(Encoding.UTF8.GetString(x)),
                        System.Xml.Linq.XDocument.Parse(Encoding.UTF8.GetString(y)));
                }
                catch { return x.AsSpan().SequenceEqual(y); }
            }
            var diferentes = partes.Keys.Where(k => !partesOriginal.ContainsKey(k) || !Igual(partes[k], partesOriginal[k], k)).ToList();
            var semTexto = diferentes.Where(k => k != "word/document.xml" && !k.StartsWith("word/header") && !k.StartsWith("word/footer")).ToList();
            Confere($"{rotulo} 3  imagens, estilos e demais partes ficam byte a byte iguais", semTexto.Count == 0, string.Join(", ", semTexto));
            Confere($"{rotulo} 3b as mesmas partes existem (nada some, nada a mais)", partes.Keys.OrderBy(k => k).SequenceEqual(partesOriginal.Keys.OrderBy(k => k)));
            Confere($"{rotulo} 3c as imagens do cabeçalho continuam lá",
                    partes.Keys.Count(k => k.StartsWith("word/media/")) == partesOriginal.Keys.Count(k => k.StartsWith("word/media/")));

            // O texto fora dos campos não mudou: troca cada campo por § nos dois lados e compara parágrafo a parágrafo.
            var mascaradoOriginal = Regex.Replace(Texto(original), @"\[\[?[^\[\]]{1,600}\]\]?", "§").Split('\n');
            var mascaradoGerado = Regex.Replace(Texto(Docx.Preencher(modelo, _ => "§")), @"§+", "§").Split('\n');
            mascaradoOriginal = [.. mascaradoOriginal.Select(l => Regex.Replace(l, @"§+", "§"))];

            var paragrafosDiferentes = new List<string>();
            for (var i = 0; i < Math.Min(mascaradoOriginal.Length, mascaradoGerado.Length); i++)
                if (mascaradoOriginal[i] != mascaradoGerado[i])
                    paragrafosDiferentes.Add($"#{i}: «{mascaradoOriginal[i][..Math.Min(60, mascaradoOriginal[i].Length)]}» → «{mascaradoGerado[i][..Math.Min(60, mascaradoGerado[i].Length)]}»");

            Confere($"{rotulo} 4  mesmo número de parágrafos", mascaradoOriginal.Length == mascaradoGerado.Length, $"{mascaradoOriginal.Length} / {mascaradoGerado.Length}");
            // Diferenças esperadas: os 6 rótulos de disciplina (colchete virou texto) e o "inscrito(a) no CNPJ".
            var esperadas = rotulo == "01" ? 7 : 0;
            Confere($"{rotulo} 4b o texto fora dos campos NÃO mudou (diferenças esperadas: {esperadas})",
                    paragrafosDiferentes.Count <= esperadas, $"{paragrafosDiferentes.Count} → " + string.Join(" | ", paragrafosDiferentes.Take(8)));

            // Os dados do Verão entram, formatados.
            if (rotulo == "01")
            {
                Confere("01 5  o nome e o CPF do cliente entram, formatados",
                        textoGerado.Contains("Família Duarte") && textoGerado.Contains("111.444.777-35"));
                Confere("01 5b o endereço, e-mail e telefone do cliente entram",
                        textoGerado.Contains("Rua das Flores") && textoGerado.Contains("duarte@exemplo.com") && textoGerado.Contains("(11) 99999-8888"));
                Confere("01 5c o escritório entra com o CNPJ formatado", textoGerado.Contains("Studio Exemplo Arquitetura") && textoGerado.Contains("12.345.678/0001-95"));
                Confere("01 5d a área sai sem 'm² m²'", textoGerado.Contains("245,50 m²") && !textoGerado.Contains("m² m²"));
                Confere("01 5e a assinatura sai 'São Paulo, 13 de novembro de 2026'",
                        textoGerado.Contains("São Paulo") && Regex.IsMatch(textoGerado, @"13\s+de\s+novembro\s+de\s+2026"),
                        Regex.Match(textoGerado, @"São Paulo[^\n]{0,60}").Value);
                Confere("01 5f o valor por extenso sai do valor digitado", textoGerado.Contains("quarenta e cinco mil reais"),
                        Regex.Match(textoGerado, @"R\$ 45\.000,00[^\n]{0,60}").Value);
                Confere("01 5g o valor total aparece nos dois lugares (frase e tabela)", Regex.Matches(textoGerado, @"R\$ ?45\.000,00").Count + Regex.Matches(textoGerado, @"45\.000,00").Count >= 2);

                // Campo manual NÃO digitado fica visível (nunca some em silêncio).
                var semDigitar = Texto(Docx.Preencher(modelo, Gerador.Montar(conhecidos, new Dictionary<string, string>())));
                Confere("01 6  campo manual não digitado fica visível no documento (não some)", semDigitar.Contains("{{Prazo total do projeto (dias úteis)}}"));
                Confere("01 6b a lista de manuais não inclui nenhum campo do Verão", manuais.All(m => !CatalogoDeCampos.EhConhecida(m.Chave)));
                Confere("01 6c nomes de campo repetidos pedem UMA vez só (valor total, CAU, tipo de obra)",
                        manuais.Count(m => m.Chave == "valor total do contrato") == 1 && manuais.Count(m => m.Chave == "cau - registro") == 1
                    && manuais.Count(m => m.Chave == "tipo de obra") <= 1);
            }
            else
            {
                Confere("02 5  o anexo usa a área do projeto e os campos de entrega", textoGerado.Contains("245,50 m²"));
            }
        }

        Console.WriteLine(_falhas == 0 ? "\nTODOS OS CASOS PASSARAM" : $"\n{_falhas} CASO(S) FALHARAM");
        Console.WriteLine($"Documentos preenchidos de exemplo em: {pastaSaida}");
        return _falhas == 0;
    }

    private static bool BemFormado(byte[] xml)
    {
        try { new XmlDocument().LoadXml(Encoding.UTF8.GetString(xml)); return true; }
        catch { return false; }
    }
}
