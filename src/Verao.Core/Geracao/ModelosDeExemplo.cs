using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace Verao.Core.Geracao;

/// <summary>Um modelo de partida: o nome, a categoria, para que serve, e o .docx.</summary>
public sealed record ModeloDeExemplo(string Nome, string Categoria, string Descricao, byte[] Docx);

/// <summary>
/// Quatro modelos de partida (contrato, proposta, recibo, memorial), gerados
/// por código. Existem para o escritório não começar do papel em branco: o
/// administrador cria os exemplos, baixa um, ajusta o texto no Word com o
/// jurídico dele e importa de volta. Os textos são genéricos de propósito e
/// **não substituem a revisão de um advogado**.
///
/// O .docx é montado à mão, com o mínimo que o Word exige para abrir: os
/// quatro arquivos obrigatórios e um estilo normal. Sem imagem, sem
/// numeração automática — o que o Word cria por conta própria quando a pessoa
/// editar e salvar.
/// </summary>
public static class ModelosDeExemplo
{
    public static IReadOnlyList<ModeloDeExemplo> Todos() =>
    [
        new("Contrato de prestação de serviços", "Contrato",
            "Contrato de projeto de arquitetura, com partes, objeto, valor, prazos e foro. Modelo de partida: revise com seu advogado.",
            Contrato()),
        new("Proposta comercial", "Proposta",
            "Proposta de serviços com escopo, valor, condições de pagamento e validade.",
            Proposta()),
        new("Recibo", "Recibo",
            "Recibo de pagamento, com o valor por extenso.",
            Recibo()),
        new("Memorial descritivo", "Memorial",
            "Esqueleto de memorial descritivo do projeto, para completar com a descrição técnica.",
            Memorial()),
    ];

    // ------------------------------------------------------------------ textos

    private static byte[] Contrato() => Montar(
    [
        Titulo("CONTRATO DE PRESTAÇÃO DE SERVIÇOS DE ARQUITETURA"),
        Par("**CONTRATADA:** {{escritorio.nome}}, inscrita no CNPJ sob o nº {{escritorio.cnpj}}, com sede em {{escritorio.endereco}}."),
        Par("**CONTRATANTE:** {{contato.nome}}, inscrito(a) no {{contato.tipo_documento}} sob o nº {{contato.documento}}, residente e domiciliado(a) em {{contato.endereco}}."),
        Par("As partes acima identificadas firmam o presente contrato, que se regerá pelas cláusulas seguintes."),
        Clausula("CLÁUSULA 1ª — DO OBJETO"),
        Par("A CONTRATADA prestará à CONTRATANTE os serviços técnicos de arquitetura do projeto \"{{projeto.nome}}\" ({{projeto.tipo}}), com área construída estimada de {{projeto.area}}."),
        Clausula("CLÁUSULA 2ª — DO VALOR E DA FORMA DE PAGAMENTO"),
        Par("Pelos serviços, a CONTRATANTE pagará à CONTRATADA o valor total de {{Valor total}} ({{Valor total.extenso}}), da seguinte forma: {{Forma de pagamento}}."),
        Clausula("CLÁUSULA 3ª — DO PRAZO"),
        Par("O projeto será entregue até {{projeto.entrega}}, condicionado à entrega pela CONTRATANTE, em tempo hábil, das informações, aprovações e documentos necessários."),
        Clausula("CLÁUSULA 4ª — DAS OBRIGAÇÕES DA CONTRATADA"),
        Par("Executar os serviços com zelo técnico, observando a legislação e as normas aplicáveis, e manter a CONTRATANTE informada do andamento dos trabalhos."),
        Clausula("CLÁUSULA 5ª — DAS OBRIGAÇÕES DA CONTRATANTE"),
        Par("Efetuar os pagamentos nas datas combinadas, fornecer as informações necessárias e responder às solicitações da CONTRATADA em prazo razoável."),
        Clausula("CLÁUSULA 6ª — DA RESCISÃO"),
        Par("O contrato poderá ser rescindido por qualquer das partes, mediante aviso por escrito, ficando devidos os valores correspondentes aos serviços já executados até a data da rescisão."),
        Clausula("CLÁUSULA 7ª — DO FORO"),
        Par("As partes elegem o foro da comarca de {{Cidade do foro}} para dirimir quaisquer dúvidas oriundas deste contrato."),
        Par("E, por estarem de acordo, firmam o presente em duas vias de igual teor."),
        Par("{{hoje.extenso}}.", alinhamento: "right"),
        Par(""),
        Par("______________________________________", alinhamento: "center", depois: 0),
        Par("{{escritorio.nome}} — CONTRATADA", alinhamento: "center"),
        Par(""),
        Par("______________________________________", alinhamento: "center", depois: 0),
        Par("{{contato.nome}} — CONTRATANTE", alinhamento: "center"),
    ]);

    private static byte[] Proposta() => Montar(
    [
        Titulo("PROPOSTA DE SERVIÇOS"),
        Par("{{escritorio.nome}} — {{escritorio.telefone}} — {{escritorio.email}}", alinhamento: "center"),
        Par("{{hoje.extenso}}.", alinhamento: "right"),
        Par("**Para:** {{contato.nome}}"),
        Par("**Projeto:** {{projeto.nome}} ({{projeto.tipo}}) — {{projeto.area}}"),
        Clausula("1. ESCOPO DOS SERVIÇOS"),
        Par("{{Escopo dos serviços}}"),
        Clausula("2. INVESTIMENTO"),
        Par("O valor total dos serviços é de {{Valor total}} ({{Valor total.extenso}})."),
        Clausula("3. CONDIÇÕES DE PAGAMENTO"),
        Par("{{Condições de pagamento}}"),
        Clausula("4. PRAZO"),
        Par("Prazo de execução: {{Prazo de execução}}."),
        Clausula("5. VALIDADE"),
        Par("Esta proposta é válida por {{Validade da proposta}}, a contar da data acima."),
        Par("Atenciosamente,"),
        Par("{{responsavel.nome}}", depois: 0),
        Par("{{escritorio.nome}}"),
    ]);

    private static byte[] Recibo() => Montar(
    [
        Titulo("RECIBO"),
        Par("**Valor:** {{Valor recebido}}", alinhamento: "right"),
        Par("Recebi de {{contato.nome}}, {{contato.tipo_documento}} nº {{contato.documento}}, a quantia de {{Valor recebido}} ({{Valor recebido.extenso}}), referente a {{Referente a}}."),
        Par("Para maior clareza, firmo o presente."),
        Par("{{hoje.extenso}}.", alinhamento: "right"),
        Par(""),
        Par("______________________________________", alinhamento: "center", depois: 0),
        Par("{{escritorio.nome}}", alinhamento: "center", depois: 0),
        Par("CNPJ {{escritorio.cnpj}}", alinhamento: "center"),
    ]);

    private static byte[] Memorial() => Montar(
    [
        Titulo("MEMORIAL DESCRITIVO"),
        Par("**Projeto:** {{projeto.nome}}"),
        Par("**Cliente:** {{contato.nome}}"),
        Par("**Endereço da obra:** {{Endereço da obra}}"),
        Par("**Área construída:** {{projeto.area}}"),
        Par("**Data:** {{hoje}}"),
        Clausula("1. APRESENTAÇÃO"),
        Par("Este memorial descreve os critérios, materiais e soluções adotados no projeto \"{{projeto.nome}}\"."),
        Clausula("2. DESCRIÇÃO DO PROJETO"),
        Par("{{Descrição do projeto}}"),
        Clausula("3. MATERIAIS E ACABAMENTOS"),
        Par("{{Materiais e acabamentos}}"),
        Clausula("4. OBSERVAÇÕES"),
        Par("{{Observações}}"),
        Par(""),
        Par("______________________________________", alinhamento: "center", depois: 0),
        Par("{{responsavel.nome}}", alinhamento: "center", depois: 0),
        Par("{{escritorio.nome}}", alinhamento: "center"),
    ]);

    // ------------------------------------------------------------ montagem do .docx

    private sealed record Paragrafo(string Texto, string Alinhamento, int Tamanho, int Depois, bool Titulo);

    private static Paragrafo Titulo(string texto) => new("**" + texto + "**", "center", 28, 240, true);

    private static Paragrafo Clausula(string texto) => new("**" + texto + "**", "left", 22, 100, false);

    private static Paragrafo Par(string texto, string alinhamento = "both", int depois = 160) =>
        new(texto, alinhamento, 22, depois, false);

    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>"texto **negrito** texto": cada trecho vira um run, e o que está entre ** vai em negrito.</summary>
    private static IEnumerable<XElement> Runs(string texto, int tamanho)
    {
        var partes = texto.Split("**");
        for (var i = 0; i < partes.Length; i++)
        {
            if (partes[i].Length == 0) continue;

            var props = new XElement(W + "rPr");
            if (i % 2 == 1) props.Add(new XElement(W + "b"));
            props.Add(new XElement(W + "sz", new XAttribute(W + "val", tamanho)));

            yield return new XElement(W + "r", props,
                new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), partes[i]));
        }
    }

    private static byte[] Montar(IReadOnlyList<Paragrafo> paragrafos)
    {
        var corpo = new XElement(W + "body");

        foreach (var p in paragrafos)
        {
            var props = new XElement(W + "pPr",
                new XElement(W + "spacing", new XAttribute(W + "after", p.Depois), new XAttribute(W + "line", 276), new XAttribute(W + "lineRule", "auto")),
                new XElement(W + "jc", new XAttribute(W + "val", p.Alinhamento)));
            corpo.Add(new XElement(W + "p", props, Runs(p.Texto, p.Tamanho)));
        }

        // A4, margens de 2,5 cm em cima e embaixo e 3 cm dos lados.
        corpo.Add(new XElement(W + "sectPr",
            new XElement(W + "pgSz", new XAttribute(W + "w", 11906), new XAttribute(W + "h", 16838)),
            new XElement(W + "pgMar",
                new XAttribute(W + "top", 1418), new XAttribute(W + "right", 1701),
                new XAttribute(W + "bottom", 1418), new XAttribute(W + "left", 1701),
                new XAttribute(W + "header", 709), new XAttribute(W + "footer", 709), new XAttribute(W + "gutter", 0))));

        var documento = new XDocument(new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(W + "document", new XAttribute(XNamespace.Xmlns + "w", W.NamespaceName), corpo));

        const string contentTypes =
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
              <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
              <Default Extension="xml" ContentType="application/xml"/>
              <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
              <Override PartName="/word/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml"/>
            </Types>
            """;

        const string relsRaiz =
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
            </Relationships>
            """;

        const string relsDocumento =
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
            </Relationships>
            """;

        const string estilos =
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:docDefaults>
                <w:rPrDefault><w:rPr>
                  <w:rFonts w:ascii="Calibri" w:hAnsi="Calibri" w:eastAsia="Calibri" w:cs="Calibri"/>
                  <w:sz w:val="22"/><w:szCs w:val="22"/><w:lang w:val="pt-BR"/>
                </w:rPr></w:rPrDefault>
                <w:pPrDefault><w:pPr><w:spacing w:after="160" w:line="276" w:lineRule="auto"/></w:pPr></w:pPrDefault>
              </w:docDefaults>
              <w:style w:type="paragraph" w:default="1" w:styleId="Normal"><w:name w:val="Normal"/><w:qFormat/></w:style>
            </w:styles>
            """;

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            // [Content_Types].xml sempre primeiro: é a convenção do formato.
            Escrever(zip, "[Content_Types].xml", contentTypes);
            Escrever(zip, "_rels/.rels", relsRaiz);
            Escrever(zip, "word/document.xml", documento.Declaration + Environment.NewLine + documento.Root);
            Escrever(zip, "word/_rels/document.xml.rels", relsDocumento);
            Escrever(zip, "word/styles.xml", estilos);
        }
        return ms.ToArray();
    }

    private static void Escrever(ZipArchive zip, string nome, string conteudo)
    {
        var e = zip.CreateEntry(nome, CompressionLevel.Optimal);
        using var s = e.Open();
        var bytes = new UTF8Encoding(false).GetBytes(conteudo);
        s.Write(bytes, 0, bytes.Length);
    }
}
