namespace Verao.Core.Modelos;

/// <summary>Quanto o Verão avisa pelo Windows sobre conversas. É escolha da pessoa e vale só neste computador.</summary>
public enum NivelDeAviso
{
    /// <summary>Menções a mim, e as mensagens da conversa da equipe quando eu não as estou vendo.</summary>
    Todas,

    /// <summary>Só quando alguém me menciona.</summary>
    SoMencoes,

    /// <summary>Nenhum aviso do Windows (o selo e o som do próprio Verão continuam).</summary>
    Desligado,
}

/// <summary>Uma mensagem de outra pessoa que a pessoa ainda não leu, com o que um aviso precisa para falar dela.</summary>
public sealed record MensagemNaoLida(
    Guid Id, Conversa Conversa, string AutorNome, string Texto, bool MencionaEu, DateTimeOffset CriadaEm, string Contexto);

/// <summary>O que aparece no aviso do Windows: título, texto e uma linha de contexto (em que conversa foi).</summary>
public sealed record AvisoDeConversa(string Chave, string Titulo, string Texto, string Contexto, bool Mencao, int Quantidade);

/// <summary>
/// Decide QUAIS avisos do Windows saem, e o que dizem. Pura: quem mostra o aviso é outra peça, e é por isso que esta regra
/// se prova sem janela nenhuma.
///
/// A regra, que não se enxerga lendo uma linha por vez:
///  * Desligado não avisa nada. Nem menção: quem desligou quer silêncio.
///  * Menção a mim sempre avisa, em qualquer conversa — exceto se a conversa está NA MINHA FRENTE agora (janela ativa e a
///    conversa aberta): ali eu já estou lendo.
///  * Mensagem de outra pessoa sem menção só avisa se for da conversa da equipe, o nível é "Todas" e eu não estou vendo
///    essa conversa. Comentário de projeto ou de tarefa sem menção NÃO avisa (continua com o selo e o som): senão cada
///    comentário numa tarefa de um colega viraria um aviso.
///  * Uma conversa com várias mensagens novas vira UM aviso ("3 mensagens novas"), nunca uma rajada.
///  * Sem "mostrar o texto", o aviso diz que chegou mensagem, mas não o que ela diz (o texto pode aparecer na tela de
///    quem está ao lado).
/// </summary>
public static class AvisosDeConversa
{
    public const int LimiteDoTexto = 140;

    public static List<AvisoDeConversa> Decidir(
        IEnumerable<MensagemNaoLida> novas, NivelDeAviso nivel, bool mostrarTexto,
        bool janelaAtiva, Func<Conversa, bool> estaVista)
    {
        var avisos = new List<AvisoDeConversa>();
        if (nivel == NivelDeAviso.Desligado) return avisos;

        var cabem = novas
            .Where(m =>
            {
                if (janelaAtiva && estaVista(m.Conversa)) return false;
                if (m.MencionaEu) return true;
                return nivel == NivelDeAviso.Todas && m.Conversa.Escopo == EscopoDaConversa.Geral;
            })
            .OrderBy(m => m.CriadaEm)
            .ThenBy(m => m.Id)
            .GroupBy(m => m.Conversa.Chave);

        foreach (var grupo in cabem)
        {
            var mensagens = grupo.ToList();
            var ultima = mensagens[^1];
            var menciona = mensagens.Any(m => m.MencionaEu);

            string titulo, texto;
            if (mensagens.Count == 1)
            {
                titulo = menciona ? $"{ultima.AutorNome} mencionou você" : ultima.AutorNome;
                texto = mostrarTexto ? Aparar(ultima.Texto) : (menciona ? "Abra o Verão para ler." : "Nova mensagem. Abra o Verão para ler.");
            }
            else
            {
                titulo = $"{mensagens.Count} mensagens novas";
                if (menciona) titulo += ", uma menciona você";
                texto = mostrarTexto ? $"A última, de {ultima.AutorNome}: {Aparar(ultima.Texto)}" : "Abra o Verão para ler.";
            }

            avisos.Add(new AvisoDeConversa(grupo.Key, titulo, texto, ultima.Contexto, menciona, mensagens.Count));
        }

        // Quem foi mencionado vem primeiro.
        return avisos.OrderByDescending(a => a.Mencao).ToList();
    }

    /// <summary>Uma linha só, sem excesso: o aviso do Windows é pequeno.</summary>
    public static string Aparar(string texto)
    {
        var linha = string.Join(' ', (texto ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (linha.Length <= LimiteDoTexto) return linha;

        // Não corta no meio de um emoji (duas unidades UTF-16).
        var corte = LimiteDoTexto;
        if (char.IsHighSurrogate(linha[corte - 1])) corte--;
        return linha[..corte].TrimEnd() + "…";
    }
}
