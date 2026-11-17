using System.Globalization;
using System.Text;

namespace Verao.Core;

/// <summary>
/// Liga o nome escrito num lançamento ("Thiago", "Maria Eduarda Barbosa Oliveira") a um integrante da equipe.
///
/// Um pagamento de salário vira uma saída em Entradas/Saídas com o NOME de quem recebeu (não o identificador), e esse nome
/// não é sempre igual ao do cadastro: pagamentos feitos à mão trazem só o primeiro nome, ou o nome do cadastro de antes de
/// alguém trocá-lo. Exigir igualdade esconderia pagamento de verdade; aceitar "começa igual" sem cuidado atribuiria o
/// pagamento da Maria Eduarda à outra Maria. A regra:
///  * igual (sem contar acento, maiúscula e espaço sobrando) é sempre certo;
///  * senão vale se as palavras de um nome são o COMEÇO das do outro ("Thiago" e "Thiago Barbosa"), e só se isso apontar para
///    UMA pessoa da equipe. Se o nome serviria para duas, não se atribui a nenhuma: o dinheiro de uma pessoa nunca é contado
///    na conta de outra.
/// </summary>
public static class NomesDePessoa
{
    public static string Normalizar(string? nome)
    {
        if (string.IsNullOrWhiteSpace(nome)) return "";

        var decomposto = nome.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposto.Length);
        foreach (var c in decomposto)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(char.ToLowerInvariant(c));

        return string.Join(' ', sb.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Os dois nomes são o mesmo, ou as palavras de um são o começo das palavras do outro.</summary>
    public static bool Compativel(string? a, string? b)
    {
        var x = Normalizar(a).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var y = Normalizar(b).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (x.Length == 0 || y.Length == 0) return false;

        var curto = x.Length <= y.Length ? x : y;
        var longo = x.Length <= y.Length ? y : x;
        for (var i = 0; i < curto.Length; i++)
            if (curto[i] != longo[i]) return false;
        return true;
    }

    /// <summary>
    /// O nome do lançamento é desta pessoa? Igual ao nome dela, ou compatível com o nome dela e com NENHUM outro integrante
    /// (ver a explicação da classe). <paramref name="todosOsMembros"/> inclui a própria pessoa.
    /// </summary>
    public static bool EhDa(string? nomeDoLancamento, string nomeDoMembro, IEnumerable<string> todosOsMembros)
    {
        var alvo = Normalizar(nomeDoLancamento);
        if (alvo.Length == 0) return false;

        var meu = Normalizar(nomeDoMembro);
        var outros = todosOsMembros.Select(Normalizar).Where(n => n.Length > 0).ToList();

        // Igual a alguém: é dessa pessoa, e só dela.
        if (outros.Contains(alvo)) return alvo == meu;

        if (!Compativel(alvo, meu)) return false;
        return !outros.Any(o => o != meu && Compativel(alvo, o));
    }
}
