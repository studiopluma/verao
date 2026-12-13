using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Verao.Core.Modelos;

namespace Verao.Core.Importacao;

/// <summary>Como cada linha da planilha foi recebida.</summary>
public enum SituacaoDaLinha
{
    /// <summary>Tudo certo: vem marcada para importar.</summary>
    Novo,

    /// <summary>Dá para importar, mas há algo a conferir depois (um CPF recusado, um endereço em texto livre).</summary>
    Atencao,

    /// <summary>Parece lixo ou dado cortado (nome que é uma frase de contrato): vem DESMARCADA.</summary>
    Revisar,

    /// <summary>Já existe um contato com o mesmo documento ou o mesmo nome: vem desmarcada.</summary>
    Duplicado
}

/// <summary>Uma linha da planilha, já convertida no contato que seria criado.</summary>
public sealed class LinhaImportada
{
    /// <summary>O número da linha na planilha, como o Excel mostra — é o que a pessoa procura no arquivo.</summary>
    public int LinhaNaPlanilha { get; init; }

    public required Contato Contato { get; init; }
    public SituacaoDaLinha Situacao { get; set; } = SituacaoDaLinha.Novo;
    public List<string> Avisos { get; } = [];

    /// <summary>Vai ser criada ao importar? A pessoa muda isto na conferência.</summary>
    public bool Marcada { get; set; } = true;

    /// <summary>Quando duplicado, o contato que já existe.</summary>
    public string? ExistenteComNome { get; set; }
}

public sealed class AnaliseDaPlanilha
{
    public List<LinhaImportada> Linhas { get; } = [];

    /// <summary>As colunas que foram reconhecidas, "nome", "cpf"..., para a pessoa conferir que o aplicativo entendeu a planilha.</summary>
    public List<string> ColunasReconhecidas { get; } = [];

    /// <summary>Avisos sobre a planilha toda (endereços cortados, por exemplo).</summary>
    public List<string> AvisosGerais { get; } = [];

    /// <summary>Preenchido quando a planilha não pôde ser lida: o motivo, em português.</summary>
    public string? Erro { get; set; }
}

/// <summary>
/// Transforma as linhas de uma planilha de clientes em contatos prontos para
/// conferir. Não grava nada: devolve a análise, e a pessoa decide o que importar.
///
/// A regra que guia tudo: **dado duvidoso não entra como se fosse certo.** Um CPF
/// que não fecha a conta não é gravado como CPF (o contrato sairia com um número
/// errado); vai para as observações do contato, onde não faz mal e não se perde.
/// Um nome que é meia frase de contrato vem desmarcado. Um endereço escrito
/// à mão entra como texto, sem tentar adivinhar rua, bairro e cidade.
/// </summary>
public static class ImportacaoDeContatos
{
    private static readonly Regex EmpresaNoNome = new(
        @"\b(LTDA|EIRELI|EPP|S/?A|SPE|COOPERATIVA|EMPREENDIMENTOS?|IMOBILI[ÁA]RI[AO]S?|CONSTRUTORA|INCORPORADORA)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Pedaços de contrato que foram parar na coluna do nome ("e contratad a",
    // "regime de comunhão parcial de bens").
    private static readonly Regex PareceTextoDeContrato = new(
        @"\b(contratad[ao]|contratante|regime de|comunh[ãa]o|casad[ao]|solteir[ao]|brasileir[ao]|portador[a]?|inscrit[ao]|residente)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex CepNoTexto = new(@"\b(\d{2}\.?\d{3}-?\d{3})\b", RegexOptions.Compiled);

    private static readonly HashSet<string> Particulas = new(StringComparer.OrdinalIgnoreCase)
        { "de", "da", "do", "das", "dos", "e", "di", "du", "van", "von", "y" };

    private static readonly HashSet<string> SiglasDeEmpresa = new(StringComparer.OrdinalIgnoreCase)
        { "LTDA", "EIRELI", "EPP", "SPE", "ME", "SA", "S/A", "CIA", "MEI" };

    // ----------------------------------------------------------------- análise

    public static AnaliseDaPlanilha Analisar(IReadOnlyList<IReadOnlyList<string>> planilha, IEnumerable<Contato> existentes)
    {
        var analise = new AnaliseDaPlanilha();

        var (cabecalho, colunas) = AcharCabecalho(planilha);
        if (colunas is null || !colunas.ContainsKey("nome"))
        {
            analise.Erro = "Não encontrei a coluna \"nome\". A primeira linha da planilha precisa ter os títulos das colunas (nome, cpf, telefone, email, endereco, cep).";
            return analise;
        }

        analise.ColunasReconhecidas.AddRange(colunas.Keys);

        // Quem já existe (e quem já apareceu antes na própria planilha), por documento
        // e por nome. Dois contatos com o mesmo NOME mas documentos diferentes são
        // homônimos, e não o mesmo cliente.
        var porDocumento = new Dictionary<string, string>();
        var porNome = new Dictionary<string, List<(string Nome, string Documento)>>();

        void Registrar(string nome, string documento)
        {
            if (documento.Length > 0) porDocumento[documento] = nome;
            var chaveNome = ChaveDoNome(nome);
            if (!porNome.TryGetValue(chaveNome, out var lista)) porNome[chaveNome] = lista = [];
            lista.Add((nome, documento));
        }

        string? JaExiste(string nome, string documento)
        {
            if (documento.Length > 0 && porDocumento.TryGetValue(documento, out var comMesmoDoc)) return comMesmoDoc;

            if (nome.Length > 0 && porNome.TryGetValue(ChaveDoNome(nome), out var homonimos))
                foreach (var h in homonimos)
                    if (h.Documento.Length == 0 || documento.Length == 0 || h.Documento == documento)
                        return h.Nome;
            return null;
        }

        foreach (var c in existentes)
            Registrar(c.Nome, Documentos.SoDigitos(c.Documento));

        var enderecosLongos = 0;
        var enderecos = 0;

        for (var i = cabecalho + 1; i < planilha.Count; i++)
        {
            var linha = planilha[i];
            string Valor(string campo) =>
                colunas.TryGetValue(campo, out var idx) && idx < linha.Count ? linha[idx].Trim() : "";

            if (linha.All(string.IsNullOrWhiteSpace)) continue;

            var nomeBruto = Valor("nome");
            var contato = new Contato { Nome = ArrumarNome(nomeBruto), Papel = PapelContato.Cliente };
            var item = new LinhaImportada { LinhaNaPlanilha = i + 1, Contato = contato };
            var notas = new List<string>();

            // ---- documento
            var documento = Documentos.SoDigitos(Valor("documento"));
            if (documento.Length > 0)
            {
                if (Documentos.CpfValido(documento) || Documentos.CnpjValido(documento))
                {
                    contato.Documento = documento;
                    contato.Tipo = documento.Length > 11 ? TipoPessoa.Juridica : TipoPessoa.Fisica;
                }
                else
                {
                    // Não grava um documento que não fecha: o contrato sairia com um número errado.
                    item.Avisos.Add($"O CPF/CNPJ {Valor("documento")} não é válido; foi guardado só nas observações.");
                    notas.Add($"CPF/CNPJ na planilha (inválido, conferir): {Valor("documento")}");
                    item.Situacao = SituacaoDaLinha.Atencao;
                }
            }

            if (EmpresaNoNome.IsMatch(nomeBruto) && contato.Tipo == TipoPessoa.Fisica && contato.Documento.Length == 11)
                item.Avisos.Add("O nome parece de empresa, mas o documento é um CPF: ficou como pessoa física.");

            // ---- telefone
            var telefone = Documentos.SoDigitos(Valor("telefone"));
            if (telefone.Length is 12 or 13 && telefone.StartsWith("55")) telefone = telefone[2..];
            contato.Telefone = telefone;
            if (telefone.Length > 0 && telefone.Length is not (10 or 11))
                item.Avisos.Add($"Telefone com {telefone.Length} dígitos: confira.");

            // ---- e-mail
            var email = Valor("email").ToLowerInvariant();
            if (email.Length > 0)
            {
                if (Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) contato.Email = email;
                else
                {
                    item.Avisos.Add($"E-mail inválido ({Valor("email")}): foi guardado só nas observações.");
                    notas.Add($"E-mail na planilha (inválido): {Valor("email")}");
                    item.Situacao = SituacaoDaLinha.Atencao;
                }
            }

            // ---- endereço
            var estruturado = colunas.ContainsKey("cidade") || colunas.ContainsKey("bairro") || colunas.ContainsKey("numero") || colunas.ContainsKey("uf");
            var enderecoLivre = Valor("endereco");
            contato.Logradouro = enderecoLivre;
            contato.Numero = Valor("numero");
            contato.Complemento = Valor("complemento");
            contato.Bairro = Valor("bairro");
            contato.Cidade = Valor("cidade");
            contato.Uf = Valor("uf").ToUpperInvariant();

            var cep = Documentos.SoDigitos(Valor("cep"));
            if (cep.Length != 8)
            {
                cep = "";
                // O CEP às vezes está escrito dentro do endereço ("Rua Cardeal, CEP 11.682-582").
                if (CepNoTexto.Match(enderecoLivre) is { Success: true } m) cep = Documentos.SoDigitos(m.Value);
            }
            contato.Cep = cep;

            if (enderecoLivre.Length > 0)
            {
                enderecos++;
                if (enderecoLivre.Length >= 40) enderecosLongos++;
            }

            if (!estruturado && enderecoLivre.Length > 0)
            {
                notas.Add("Endereço importado como texto livre da planilha (rua, número, bairro e cidade juntos): confira e complete.");
                item.Avisos.Add("Endereço entrou como texto livre; sem cidade/estado separados.");
                if (item.Situacao == SituacaoDaLinha.Novo) item.Situacao = SituacaoDaLinha.Atencao;
            }
            else if (enderecoLivre.Length == 0 && cep.Length == 0)
                item.Avisos.Add("Sem endereço.");

            if (notas.Count > 0) contato.Observacoes = string.Join("\n", notas);

            // ---- o que está estranho no nome
            var motivoRevisar = NomeSuspeito(nomeBruto, contato.Nome);
            if (motivoRevisar is not null)
            {
                item.Situacao = SituacaoDaLinha.Revisar;
                item.Avisos.Insert(0, motivoRevisar);
            }
            else if (Regex.IsMatch(contato.Nome, @"\s(e|E)\s") && !EmpresaNoNome.IsMatch(contato.Nome))
            {
                item.Avisos.Add("Parece haver duas pessoas no mesmo nome; cadastre cada uma separadamente se quiser.");
                if (item.Situacao == SituacaoDaLinha.Novo) item.Situacao = SituacaoDaLinha.Atencao;
            }

            // ---- já existe? (no cadastro, ou numa linha anterior da própria planilha)
            var existente = JaExiste(contato.Nome, contato.Documento);
            var igual = existente is not null && !ReferenceEquals(existente, "")
                ? (existentes.Any(c => c.Nome == existente) ? existente : "outra linha desta planilha")
                : null;
            if (igual is null) Registrar(contato.Nome, contato.Documento);

            if (igual is not null)
            {
                item.Situacao = SituacaoDaLinha.Duplicado;
                item.ExistenteComNome = igual;
                item.Avisos.Insert(0, $"Já existe: {igual}.");
            }

            item.Marcada = item.Situacao is SituacaoDaLinha.Novo or SituacaoDaLinha.Atencao;
            analise.Linhas.Add(item);
        }

        if (enderecos >= 10 && enderecosLongos * 100 / enderecos >= 40)
            analise.AvisosGerais.Add(
                "Muitos endereços da planilha parecem cortados no meio (param perto de 50 caracteres, como \"Cachoeiro de\"). " +
                "Eles foram importados como estão: confira nos contatos.");

        return analise;
    }

    // ------------------------------------------------------------- cabeçalho

    private static readonly Dictionary<string, string> TitulosConhecidos = new()
    {
        ["nome"] = "nome", ["cliente"] = "nome", ["nome completo"] = "nome", ["razao social"] = "nome",
        ["cpf"] = "documento", ["cnpj"] = "documento", ["cpf/cnpj"] = "documento", ["cpf cnpj"] = "documento", ["documento"] = "documento",
        ["telefone"] = "telefone", ["celular"] = "telefone", ["fone"] = "telefone", ["whatsapp"] = "telefone", ["tel"] = "telefone",
        ["email"] = "email", ["e-mail"] = "email", ["e mail"] = "email",
        ["endereco"] = "endereco", ["logradouro"] = "endereco",
        ["numero"] = "numero", ["complemento"] = "complemento", ["bairro"] = "bairro",
        ["cidade"] = "cidade", ["uf"] = "uf", ["estado"] = "uf",
        ["cep"] = "cep"
    };

    /// <summary>
    /// Procura, nas primeiras linhas, a que tem os títulos das colunas. Há
    /// planilhas com uma linha de lixo em cima ("Column1, Column2...", como as que
    /// o Power Query gera), e o cabeçalho de verdade é a seguinte.
    /// </summary>
    private static (int Linha, Dictionary<string, int>? Colunas) AcharCabecalho(IReadOnlyList<IReadOnlyList<string>> planilha)
    {
        for (var i = 0; i < Math.Min(planilha.Count, 10); i++)
        {
            var colunas = new Dictionary<string, int>();
            for (var j = 0; j < planilha[i].Count; j++)
            {
                var titulo = SemAcento(planilha[i][j]).Trim().ToLowerInvariant();
                if (TitulosConhecidos.TryGetValue(titulo, out var campo) && !colunas.ContainsKey(campo))
                    colunas[campo] = j;
            }

            if (colunas.ContainsKey("nome") && colunas.Count >= 2) return (i, colunas);
        }
        return (0, null);
    }

    // ------------------------------------------------------------------ nomes

    /// <summary>
    /// "AWDRY ELLE ABREU" vira "Awdry Elle Abreu"; "Wilson da silva" vira "Wilson da
    /// Silva". Partículas (de, da, e) ficam minúsculas, siglas de empresa (LTDA, EPP)
    /// ficam maiúsculas, e uma palavra sem vogais (MVS) é tratada como sigla.
    /// </summary>
    public static string ArrumarNome(string nome)
    {
        var limpo = Regex.Replace(nome ?? "", @"\s+", " ").Trim().TrimEnd('.', ',', ';', '-', ' ');
        if (limpo.Length == 0) return "";

        var tudoMaiusculo = limpo.Any(char.IsLetter) && limpo == limpo.ToUpperInvariant();
        var palavras = limpo.Split(' ');

        for (var i = 0; i < palavras.Length; i++)
        {
            var p = palavras[i];
            var letras = p.Where(char.IsLetter).ToArray();
            if (letras.Length == 0) continue;

            if (SiglasDeEmpresa.Contains(p.TrimEnd('.', ',')) || (letras.Length is >= 2 and <= 4 && !letras.Any(c => "AEIOUÁÉÍÓÚÂÊÔÃÕaeiouáéíóúâêôãõ".Contains(c)) && p == p.ToUpperInvariant()))
            {
                palavras[i] = p.ToUpperInvariant();
                continue;
            }

            var minuscula = p.ToLowerInvariant();
            if (i > 0 && Particulas.Contains(minuscula)) { palavras[i] = minuscula; continue; }

            // Palavra já em maiúsculas/minúsculas misturadas (McDonald, iFood) fica como está,
            // a menos que o nome inteiro esteja em caixa alta.
            if (tudoMaiusculo || p == minuscula)
                palavras[i] = Capitalizar(minuscula);
        }
        return string.Join(' ', palavras);
    }

    private static string Capitalizar(string p)
    {
        // Em "d'avila" ou "sant'ana" a segunda parte também começa maiúscula.
        var sb = new StringBuilder(p.Length);
        var inicio = true;
        foreach (var c in p)
        {
            sb.Append(inicio ? char.ToUpperInvariant(c) : c);
            inicio = c is '\'' or '-' or '(' or '/';
        }
        return sb.ToString();
    }

    /// <summary>Por que o nome não parece um nome, ou nulo se parece.</summary>
    private static string? NomeSuspeito(string bruto, string arrumado)
    {
        if (arrumado.Length == 0) return "Linha sem nome.";

        if (PareceTextoDeContrato.IsMatch(bruto))
            return "O nome parece um pedaço de contrato, e não o nome de uma pessoa.";

        // "e contratad a": um pedaço de frase, que começa por "e" minúsculo.
        if (Regex.IsMatch(bruto.TrimStart(), @"^e\s"))
            return "O nome começa por \"e\": parece um pedaço de frase, e não um nome.";

        // "Igor Rodrigues Bonet E": o nome do segundo cliente foi cortado.
        if (Regex.IsMatch(arrumado, @"\s[eE]$"))
            return "O nome termina em \"e\": parece cortado (era um casal ou sócios?).";

        var palavras = arrumado.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (palavras.Length < 2 && !EmpresaNoNome.IsMatch(arrumado))
            return "O nome tem uma palavra só: parece incompleto.";

        return null;
    }

    // -------------------------------------------------------------- comparação

    private static string SemAcento(string texto)
    {
        var d = (texto ?? "").Normalize(NormalizationForm.FormD);
        return new string(d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray())
            .Normalize(NormalizationForm.FormC);
    }

    /// <summary>Para saber se dois nomes são o mesmo: sem acento, sem diferença de caixa, sem espaço repetido.</summary>
    public static string ChaveDoNome(string nome) =>
        Regex.Replace(SemAcento(nome).ToLowerInvariant(), @"[^a-z0-9]+", " ").Trim();
}
