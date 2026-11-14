namespace Verao.Core.Geracao;

/// <summary>
/// A ponte entre o que o modelo pede (<see cref="CampoDoModelo"/>), o que o
/// aplicativo sabe (<see cref="CatalogoDeCampos"/>) e o que a pessoa digita
/// (campos manuais).
/// </summary>
public static class Gerador
{
    private const string SufixoExtenso = ".extenso";

    /// <summary>
    /// O que a pessoa precisa digitar: os campos que o aplicativo não conhece.
    /// Um campo "por extenso" de algo manual — <c>{{Valor total.extenso}}</c> ao
    /// lado de <c>{{Valor total}}</c> — não pede nada à parte: o extenso sai do
    /// próprio valor digitado. Se só o ".extenso" aparecer, pede-se o valor, que
    /// é o que a pessoa sabe.
    /// </summary>
    public static List<CampoDoModelo> CamposManuais(IEnumerable<CampoDoModelo> campos)
    {
        var manuais = new List<CampoDoModelo>();
        var vistos = new HashSet<string>();

        foreach (var c in campos.Where(c => !c.Conhecido))
        {
            var chave = c.Chave;
            var rotulo = c.Rotulo;

            if (chave.EndsWith(SufixoExtenso, StringComparison.Ordinal) && chave.Length > SufixoExtenso.Length)
            {
                chave = chave[..^SufixoExtenso.Length];
                rotulo = rotulo[..^SufixoExtenso.Length].TrimEnd();
            }

            if (vistos.Add(chave))
                manuais.Add(new CampoDoModelo(chave, rotulo, Conhecido: false));
        }
        return manuais;
    }

    /// <summary>
    /// Os campos conhecidos sem dado nenhum (o cliente sem e-mail, o projeto sem
    /// data de entrega). Gerar assim deixa um buraco no documento — a tela avisa
    /// e a pessoa decide.
    /// </summary>
    public static List<CampoDoModelo> ConhecidosSemDado(
        IEnumerable<CampoDoModelo> campos, IReadOnlyDictionary<string, string> conhecidos) =>
        [.. campos.Where(c => c.Conhecido && (!conhecidos.TryGetValue(c.Chave, out var v) || string.IsNullOrWhiteSpace(v)))];

    /// <summary>
    /// A função que o <see cref="Docx.Preencher"/> usa: dada a chave do marcador,
    /// o texto que entra. Conhecido vem do contexto; manual, do que foi digitado
    /// (campo manual não digitado fica como está, visível, em vez de sumir).
    /// </summary>
    public static Func<string, string?> Montar(
        IReadOnlyDictionary<string, string> conhecidos, IReadOnlyDictionary<string, string> manuais)
    {
        return chave =>
        {
            if (conhecidos.TryGetValue(chave, out var valor)) return valor;

            if (manuais.TryGetValue(chave, out var digitado)) return digitado;

            // "valor total.extenso": o extenso do que foi digitado em "valor total".
            if (chave.EndsWith(SufixoExtenso, StringComparison.Ordinal)
                && manuais.TryGetValue(chave[..^SufixoExtenso.Length], out var baseDigitada))
            {
                return Extenso.TentarLerMoeda(baseDigitada, out var dinheiro)
                    ? Extenso.Moeda(dinheiro)
                    : baseDigitada;   // não é dinheiro: o mais honesto é repetir o que a pessoa escreveu
            }

            return null;
        };
    }

    /// <summary>
    /// Nome do arquivo gerado: "Contrato - Maria Souza - 2026-10-11.docx". Só
    /// com o que o sistema de arquivos aceita; o nome do cliente é o que mais
    /// importa para achar o documento depois.
    /// </summary>
    public static string NomeDoArquivo(string modelo, string? cliente, DateTime quando)
    {
        static string Limpo(string t)
        {
            var invalidos = Path.GetInvalidFileNameChars();
            var s = new string(t.Where(c => !invalidos.Contains(c)).ToArray());
            return string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim().TrimEnd('.');
        }

        var partes = new List<string> { Limpo(modelo) };
        if (!string.IsNullOrWhiteSpace(cliente)) partes.Add(Limpo(cliente!));
        partes.Add(quando.ToString("yyyy-MM-dd"));

        var nome = string.Join(" - ", partes.Where(p => p.Length > 0));
        if (nome.Length > 120) nome = nome[..120].TrimEnd();
        return nome + ".docx";
    }
}
