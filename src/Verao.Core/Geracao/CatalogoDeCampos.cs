using System.Globalization;
using Verao.Core.Modelos;

namespace Verao.Core.Geracao;

/// <summary>
/// De onde vêm os dados de um documento: o escritório, o cliente (contato), o
/// projeto, quem está gerando e o dia de hoje. Tudo o que não está aqui o
/// modelo pede à pessoa na hora (campo manual).
/// </summary>
public sealed class ContextoDoDocumento
{
    /// <summary>Dados do escritório, como o servidor os guarda (nome, cnpj, email, telefone, cep, logradouro...).</summary>
    public IReadOnlyDictionary<string, string> Escritorio { get; init; } = new Dictionary<string, string>();

    public Contato? Contato { get; init; }
    public Projeto? Projeto { get; init; }

    /// <summary>
    /// A equipe do escritório. Qualquer pessoa dela pode ser citada num modelo por
    /// <c>{{equipe.NOME.campo}}</c>: o responsável técnico, a arquiteta que assina, quem for.
    /// </summary>
    public IReadOnlyList<Membro> Equipe { get; init; } = [];

    /// <summary>
    /// Os contatos do cadastro (clientes, fornecedores...). Qualquer um pode ser citado por
    /// <c>{{contatos.NOME.campo}}</c>, além do cliente do projeto (<c>{{contato.campo}}</c>).
    /// </summary>
    public IReadOnlyList<Contato> Contatos { get; init; } = [];

    /// <summary>Nome do tipo de projeto (Residencial, Comercial...), se o projeto tiver um.</summary>
    public string TipoDoProjeto { get; init; } = "";

    /// <summary>Quem está gerando o documento.</summary>
    public string GeradoPor { get; init; } = "";

    public DateTime Hoje { get; init; } = DateTime.Today;
}

/// <summary>Um campo que o modelo pode usar: <c>{{contato.nome}}</c>.</summary>
public sealed record CampoDoCatalogo(string Chave, string Grupo, string Descricao);

/// <summary>
/// A lista de campos que o aplicativo sabe preencher sozinho, e como cada um é
/// escrito. Quem edita um modelo no Word escreve <c>{{chave}}</c> onde o dado
/// deve entrar. Qualquer outra coisa entre chaves duplas vira um campo MANUAL,
/// que o aplicativo pergunta na hora de gerar — é o que faz um documento
/// personalizado funcionar sem ninguém programar nada.
///
/// As chaves são sempre minúsculas, com ponto separando o grupo do campo, e a
/// comparação ignora maiúscula e espaço nas pontas: <c>{{ Contato.Nome }}</c>
/// funciona igual.
/// </summary>
public static class CatalogoDeCampos
{
    public static readonly IReadOnlyList<CampoDoCatalogo> Todos =
    [
        new("hoje", "Data", "A data de hoje, 11/10/2026"),
        new("hoje.extenso", "Data", "A data de hoje por extenso, 11 de outubro de 2026"),
        new("hoje.ano", "Data", "O ano de hoje"),
        new("hoje.dia", "Data", "O dia do mês de hoje, 11"),
        new("hoje.mes", "Data", "O nome do mês de hoje, outubro"),

        new("escritorio.nome", "Escritório", "Nome do escritório"),
        new("escritorio.cnpj", "Escritório", "CNPJ do escritório"),
        new("escritorio.email", "Escritório", "E-mail do escritório"),
        new("escritorio.telefone", "Escritório", "Telefone do escritório"),
        new("escritorio.endereco", "Escritório", "Endereço completo do escritório"),
        new("escritorio.cidade", "Escritório", "Cidade do escritório"),

        new("contato.nome", "Cliente", "Nome do cliente (o contato do projeto)"),
        new("contato.documento", "Cliente", "CPF ou CNPJ do cliente, formatado"),
        new("contato.tipo_documento", "Cliente", "\"CPF\" ou \"CNPJ\""),
        new("contato.email", "Cliente", "E-mail do cliente"),
        new("contato.telefone", "Cliente", "Telefone do cliente"),
        new("contato.endereco", "Cliente", "Endereço completo do cliente"),
        new("contato.cidade", "Cliente", "Cidade do cliente"),
        new("contato.uf", "Cliente", "Estado do cliente"),
        new("contato.cep", "Cliente", "CEP do cliente"),

        new("projeto.nome", "Projeto", "Nome do projeto"),
        new("projeto.codigo", "Projeto", "Código curto do projeto"),
        new("projeto.cliente", "Projeto", "Cliente, como escrito no projeto"),
        new("projeto.tipo", "Projeto", "Tipo do projeto (Residencial, Comercial...)"),
        new("projeto.area", "Projeto", "Área construída, em m²"),
        new("projeto.area_numero", "Projeto", "Área construída, só o número (para textos que já escrevem m²)"),
        new("projeto.inicio", "Projeto", "Data de início do projeto"),
        new("projeto.entrega", "Projeto", "Data de entrega do projeto"),
        new("projeto.situacao", "Projeto", "Situação do projeto (Ativo, Pausado...)"),

        new("responsavel.nome", "Quem gera", "Nome de quem está gerando o documento"),
    ];

    private static readonly HashSet<string> Conhecidas =
        new(Todos.Select(c => c.Chave), StringComparer.Ordinal);

    /// <summary>Chave como o modelo a escreveu, normalizada para comparar: sem espaços nas pontas nem repetidos, minúscula.</summary>
    public static string Normalizar(string chave) =>
        string.Join(' ', chave.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    /// <summary>O que se pode pedir de uma pessoa da equipe.</summary>
    public static readonly IReadOnlyList<(string Campo, string Descricao)> CamposDaEquipe =
    [
        ("nome", "Nome"), ("cargo", "Cargo ou função"), ("email", "E-mail"),
        ("telefone", "Telefone"), ("documento", "CPF"),
    ];

    /// <summary>O que se pode pedir de um contato do cadastro.</summary>
    public static readonly IReadOnlyList<(string Campo, string Descricao)> CamposDeContato =
    [
        ("nome", "Nome"), ("documento", "CPF ou CNPJ"), ("tipo_documento", "CPF ou CNPJ (qual)"),
        ("email", "E-mail"), ("telefone", "Telefone"), ("endereco", "Endereço completo"),
        ("cidade", "Cidade"), ("uf", "Estado"), ("cep", "CEP"),
    ];

    /// <summary>A chave de um campo de pessoa da equipe: <c>equipe.ana exemplo.nome</c> (nome em minúsculas, sem espaço sobrando).</summary>
    public static string ChaveDaEquipe(string nome, string campo) => $"equipe.{Normalizar(nome)}.{campo}";

    /// <summary>A chave de um campo de contato do cadastro: <c>contatos.família duarte.email</c>.</summary>
    public static string ChaveDeContato(string nome, string campo) => $"contatos.{Normalizar(nome)}.{campo}";

    /// <summary>
    /// Campos que dependem de QUEM: <c>equipe.NOME.campo</c> e <c>contatos.NOME.campo</c>. O NOME é tudo
    /// entre o grupo e o último ponto (então "Dr. João" funciona), e o campo tem de ser um dos que existem.
    /// Reconhecer o formato NÃO garante que a pessoa exista: se não existir, o campo conta como "sem dado"
    /// e o documento avisa, em vez de sair com um buraco calado.
    /// </summary>
    private static bool EhPorPessoa(string chave)
    {
        foreach (var (grupo, campos) in new[] { ("equipe.", CamposDaEquipe), ("contatos.", CamposDeContato) })
        {
            if (!chave.StartsWith(grupo, StringComparison.Ordinal)) continue;
            var ultimoPonto = chave.LastIndexOf('.');
            if (ultimoPonto <= grupo.Length) return false;   // sem nome entre o grupo e o campo
            var campo = chave[(ultimoPonto + 1)..];
            return campos.Any(c => c.Campo == campo);
        }
        return false;
    }

    public static bool EhConhecida(string chave)
    {
        var normal = Normalizar(chave);
        return Conhecidas.Contains(normal) || EhPorPessoa(normal);
    }

    /// <summary>
    /// O valor de todos os campos conhecidos para este contexto. Campo sem dado
    /// (projeto sem data de entrega, contato sem e-mail) vem como texto vazio —
    /// quem gera o documento precisa SABER, e a tela avisa.
    /// </summary>
    public static Dictionary<string, string> Resolver(ContextoDoDocumento c)
    {
        var br = CultureInfo.GetCultureInfo("pt-BR");
        var d = new Dictionary<string, string>(StringComparer.Ordinal);

        d["hoje"] = c.Hoje.ToString("dd/MM/yyyy", br);
        d["hoje.extenso"] = Extenso.Data(c.Hoje);
        d["hoje.ano"] = c.Hoje.Year.ToString(CultureInfo.InvariantCulture);
        d["hoje.dia"] = c.Hoje.Day.ToString(CultureInfo.InvariantCulture);
        d["hoje.mes"] = br.DateTimeFormat.GetMonthName(c.Hoje.Month);

        string E(string chave) => c.Escritorio.TryGetValue(chave, out var v) ? v?.Trim() ?? "" : "";

        d["escritorio.nome"] = E("nome");
        d["escritorio.cnpj"] = Documentos.FormatarDocumento(E("cnpj"));
        d["escritorio.email"] = E("email");
        d["escritorio.telefone"] = Documentos.FormatarTelefone(E("telefone"));
        d["escritorio.endereco"] = Endereco(E("logradouro"), E("numero"), E("complemento"), E("bairro"), E("cidade"), E("uf"), E("cep"));
        d["escritorio.cidade"] = E("cidade");

        var ct = c.Contato;
        d["contato.nome"] = ct?.Nome ?? "";
        d["contato.documento"] = Documentos.FormatarDocumento(ct?.Documento);
        d["contato.tipo_documento"] = ct is null || ct.Documento.Length == 0 ? ""
            : Documentos.SoDigitos(ct.Documento).Length > 11 ? "CNPJ" : "CPF";
        d["contato.email"] = ct?.Email ?? "";
        d["contato.telefone"] = Documentos.FormatarTelefone(ct?.Telefone);
        d["contato.endereco"] = ct is null ? "" : Endereco(ct.Logradouro, ct.Numero, ct.Complemento, ct.Bairro, ct.Cidade, ct.Uf, ct.Cep);
        d["contato.cidade"] = ct?.Cidade ?? "";
        d["contato.uf"] = ct?.Uf ?? "";
        d["contato.cep"] = Documentos.FormatarCep(ct?.Cep);

        var p = c.Projeto;
        d["projeto.nome"] = p?.Nome ?? "";
        d["projeto.codigo"] = p?.Codigo ?? "";
        d["projeto.cliente"] = p?.Cliente ?? "";
        d["projeto.tipo"] = c.TipoDoProjeto;
        d["projeto.area"] = p?.AreaConstruida is { } area && area > 0
            ? area.ToString("N2", br) + " m²" : "";
        d["projeto.area_numero"] = p?.AreaConstruida is { } areaNumero && areaNumero > 0
            ? areaNumero.ToString("N2", br) : "";
        d["projeto.inicio"] = p?.Inicio?.ToString("dd/MM/yyyy", br) ?? "";
        d["projeto.entrega"] = p?.Entrega?.ToString("dd/MM/yyyy", br) ?? "";
        d["projeto.situacao"] = p is null ? "" : p.Situacao switch
        {
            SituacaoProjeto.Ativo => "Ativo",
            SituacaoProjeto.Pausado => "Pausado",
            SituacaoProjeto.Concluido => "Concluído",
            _ => "Arquivado"
        };

        d["responsavel.nome"] = c.GeradoPor;

        // Qualquer pessoa da equipe e qualquer contato, por nome. Nome repetido: vale o primeiro da lista.
        foreach (var m in c.Equipe)
        {
            if (string.IsNullOrWhiteSpace(m.Nome)) continue;
            d.TryAdd(ChaveDaEquipe(m.Nome, "nome"), m.Nome.Trim());
            d.TryAdd(ChaveDaEquipe(m.Nome, "cargo"), m.Cargo);
            d.TryAdd(ChaveDaEquipe(m.Nome, "email"), m.Email);
            d.TryAdd(ChaveDaEquipe(m.Nome, "telefone"), Documentos.FormatarTelefone(m.Telefone));
            d.TryAdd(ChaveDaEquipe(m.Nome, "documento"), Documentos.FormatarDocumento(m.Documento));
        }

        foreach (var outro in c.Contatos)
        {
            if (string.IsNullOrWhiteSpace(outro.Nome)) continue;
            d.TryAdd(ChaveDeContato(outro.Nome, "nome"), outro.Nome.Trim());
            d.TryAdd(ChaveDeContato(outro.Nome, "documento"), Documentos.FormatarDocumento(outro.Documento));
            d.TryAdd(ChaveDeContato(outro.Nome, "tipo_documento"), outro.Documento.Length == 0 ? ""
                : Documentos.SoDigitos(outro.Documento).Length > 11 ? "CNPJ" : "CPF");
            d.TryAdd(ChaveDeContato(outro.Nome, "email"), outro.Email);
            d.TryAdd(ChaveDeContato(outro.Nome, "telefone"), Documentos.FormatarTelefone(outro.Telefone));
            d.TryAdd(ChaveDeContato(outro.Nome, "endereco"), Endereco(outro.Logradouro, outro.Numero, outro.Complemento, outro.Bairro, outro.Cidade, outro.Uf, outro.Cep));
            d.TryAdd(ChaveDeContato(outro.Nome, "cidade"), outro.Cidade);
            d.TryAdd(ChaveDeContato(outro.Nome, "uf"), outro.Uf);
            d.TryAdd(ChaveDeContato(outro.Nome, "cep"), Documentos.FormatarCep(outro.Cep));
        }

        return d;
    }

    /// <summary>"Rua das Flores, 123, apto 4, Centro, Niterói/RJ, CEP 24000-000" — sem as vírgulas dos campos vazios.</summary>
    public static string Endereco(string logradouro, string numero, string complemento,
                                  string bairro, string cidade, string uf, string cep)
    {
        var partes = new List<string>();
        foreach (var p in new[] { logradouro, numero, complemento, bairro })
            if (!string.IsNullOrWhiteSpace(p)) partes.Add(p.Trim());

        var local = string.Join('/', new[] { cidade, uf }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()));
        if (local.Length > 0) partes.Add(local);

        var cepFormatado = Documentos.FormatarCep(cep);
        if (cepFormatado.Length > 0) partes.Add("CEP " + cepFormatado);

        return string.Join(", ", partes);
    }
}
