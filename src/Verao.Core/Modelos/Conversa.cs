using System.Text.RegularExpressions;

namespace Verao.Core.Modelos;

/// <summary>De onde é uma conversa: o chat geral do escritório, ou presa a um projeto ou a uma tarefa.</summary>
public enum EscopoDaConversa { Geral, Projeto, Tarefa }

/// <summary>
/// Uma conversa. O chat da equipe, os comentários de um projeto e os de uma tarefa são a MESMA coisa
/// (uma tabela, um componente): o que muda é a que item ela está presa.
/// </summary>
public readonly record struct Conversa(EscopoDaConversa Escopo, Guid? AlvoId)
{
    public static Conversa Geral => new(EscopoDaConversa.Geral, null);
    public static Conversa DoProjeto(Guid id) => new(EscopoDaConversa.Projeto, id);
    public static Conversa DaTarefa(Guid id) => new(EscopoDaConversa.Tarefa, id);

    /// <summary>
    /// O nome da conversa no marcador de leitura (servidor/58: 'geral', 'projeto:&lt;id&gt;', 'tarefa:&lt;id&gt;').
    /// Minúsculo e sem chaves: dois computadores têm de chegar ao MESMO texto, senão cada um grava um marcador.
    /// </summary>
    public string Chave => Escopo switch
    {
        EscopoDaConversa.Projeto => $"projeto:{AlvoId:D}",
        EscopoDaConversa.Tarefa => $"tarefa:{AlvoId:D}",
        _ => "geral",
    };
}

/// <summary>Uma mensagem, já com quem a escreveu (nome, iniciais e cor vêm do integrante da equipe).</summary>
public sealed class Mensagem
{
    public Guid Id { get; init; }
    public Conversa Conversa { get; init; }
    public Guid? AutorId { get; init; }
    public string AutorNome { get; init; } = "";
    public string AutorIniciais { get; init; } = "";
    public int AutorCor { get; init; }
    public string Texto { get; init; } = "";
    public IReadOnlyList<Guid> Mencoes { get; init; } = [];
    public bool Apagada { get; init; }
    public DateTimeOffset CriadaEm { get; init; }
    public DateTimeOffset? EditadaEm { get; init; }

    public bool Editada => !Apagada && EditadaEm is not null;

    public bool MencionaA(Guid usuarioId) => Mencoes.Contains(usuarioId);
}

/// <summary>Uma pessoa que se pode mencionar (a conta dela, e o nome com que aparece na equipe).</summary>
public sealed record PessoaMencionavel(Guid UsuarioId, string Nome);

/// <summary>Quantas mensagens a pessoa ainda não leu numa conversa, e quantas delas a mencionam.</summary>
public readonly record struct NaoLidas(int Total, int Mencoes);

/// <summary>
/// As menções (<c>@Nome</c>) de um texto. Pura: o aplicativo guarda os identificadores na própria mensagem, e quem foi
/// mencionado recebe o aviso mesmo sem estar com a conversa aberta.
///
/// Regras (cada uma nasceu de um erro fácil de cometer):
///  * vale o nome inteiro ("@Ana Silva") e, se for único na equipe, o primeiro nome ("@Ana");
///  * se duas pessoas começam com o mesmo primeiro nome, "@Ana" sozinho NÃO escolhe ninguém (adivinhar mencionaria
///    a pessoa errada); só o nome inteiro vale;
///  * o nome mais comprido ganha: em "@Ana Silva" não se menciona também a outra "Ana";
///  * não vale no meio de uma palavra: "ana@x.com" não menciona ninguém, nem "@Anabela" a "Ana".
/// </summary>
public static class Mencoes
{
    public static IReadOnlyList<Guid> Extrair(string texto, IEnumerable<PessoaMencionavel> pessoas)
    {
        if (string.IsNullOrEmpty(texto) || !texto.Contains('@')) return [];

        var lista = pessoas.Where(p => !string.IsNullOrWhiteSpace(p.Nome)).ToList();
        var nomes = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);

        foreach (var p in lista)
            nomes[p.Nome.Trim()] = p.UsuarioId;

        // O primeiro nome só serve se for único na equipe e não for o nome inteiro de outra pessoa.
        var primeiros = lista
            .Select(p => (p.UsuarioId, Primeiro: p.Nome.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)[0]))
            .GroupBy(x => x.Primeiro, StringComparer.OrdinalIgnoreCase);
        foreach (var grupo in primeiros)
        {
            if (grupo.Count() != 1 || nomes.ContainsKey(grupo.Key)) continue;
            nomes[grupo.Key] = grupo.First().UsuarioId;
        }

        if (nomes.Count == 0) return [];

        var alternativas = string.Join("|", nomes.Keys.OrderByDescending(n => n.Length).Select(Regex.Escape));
        var padrao = new Regex($@"(?<![\p{{L}}\p{{N}}])@(?<nome>{alternativas})(?![\p{{L}}\p{{N}}])",
                               RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        var achados = new List<Guid>();
        foreach (Match m in padrao.Matches(texto))
            if (nomes.TryGetValue(m.Groups["nome"].Value, out var id) && !achados.Contains(id))
                achados.Add(id);
        return achados;
    }

    /// <summary>
    /// O jeito mais curto de mencionar esta pessoa: o primeiro nome se for único na equipe (e não for o nome inteiro de
    /// outra), senão o nome inteiro. É o que o botão "@" escreve, e <see cref="Extrair"/> reconhece o mesmo.
    /// </summary>
    public static string Apelido(PessoaMencionavel pessoa, IEnumerable<PessoaMencionavel> todas)
    {
        var nome = pessoa.Nome.Trim();
        var primeiro = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        if (primeiro.Length == nome.Length) return nome;

        var outras = todas.Where(p => p.UsuarioId != pessoa.UsuarioId && !string.IsNullOrWhiteSpace(p.Nome)).ToList();
        var repetido = outras.Any(p => p.Nome.Trim().Equals(primeiro, StringComparison.OrdinalIgnoreCase)
            || p.Nome.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)[0].Equals(primeiro, StringComparison.OrdinalIgnoreCase));
        return repetido ? nome : primeiro;
    }

    /// <summary>Como se guarda na mensagem: identificadores separados por vírgula.</summary>
    public static string Juntar(IEnumerable<Guid> ids) => string.Join(",", ids.Select(i => i.ToString("D")));

    public static IReadOnlyList<Guid> Separar(string? texto) =>
        string.IsNullOrWhiteSpace(texto)
            ? []
            : texto.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                   .Select(t => Guid.TryParse(t, out var g) ? g : Guid.Empty)
                   .Where(g => g != Guid.Empty)
                   .ToList();
}
