namespace Verao.Data.Servidor;

/// <summary>
/// Que tabelas o ciclo de sincronismo precisa buscar. Fica separado do
/// <see cref="Espelho"/> porque é a decisão que, se errada, faz uma tela ficar
/// desatualizada sem erro nenhum — e uma regra pura, sem rede e sem banco, dá
/// para provar com todos os casos (ver .previa, modo "plano").
///
/// A ideia: em vez de perguntar tabela por tabela se algo mudou (25 pedidos mais
/// o das remoções, quase sempre vazios), o aplicativo faz UMA pergunta ao
/// servidor (servidor/37_sincronismo_tabelas_com_mudanca.sql) e só busca o que
/// a resposta apontar.
///
/// **Toda dúvida vira "buscar tudo".** Sem resposta, resposta vazia, tabela que
/// a função não conhece: nenhum destes casos pode pular uma tabela. O pior
/// resultado possível de uma dúvida é gastar pedidos a mais, nunca perder
/// alteração.
/// </summary>
public sealed record PlanoDeBusca(IReadOnlySet<string> Tabelas, bool Removidos, bool Completa)
{
    /// <summary>
    /// De quanto em quanto tempo se faz a passada completa de qualquer jeito,
    /// mesmo com a pergunta respondendo "nada mudou". É o seguro: se a pergunta
    /// um dia errar para menos (uma regra mal escrita, uma tabela esquecida),
    /// o erro se corrige sozinho em no máximo esta hora.
    /// </summary>
    public static readonly TimeSpan PassadaCompletaACada = TimeSpan.FromHours(1);

    /// <summary>Nome com que a função do servidor fala das remoções.</summary>
    public const string NomeDasRemocoes = "removido";

    /// <param name="ordem">As tabelas do espelho.</param>
    /// <param name="resposta">
    /// O que o servidor respondeu (tabela → mudou), ou nulo se a pergunta não
    /// pôde ser feita (função ausente, erro, resposta estranha).
    /// </param>
    /// <param name="passadaCompleta">Venceu a hora do seguro, ou é a primeira volta.</param>
    public static PlanoDeBusca Decidir(
        IEnumerable<string> ordem,
        IReadOnlyDictionary<string, bool>? resposta,
        bool passadaCompleta)
    {
        var todas = ordem.ToHashSet();

        // Resposta vazia nunca é verdadeira: a função devolve uma linha por
        // tabela, sempre. Vazio quer dizer que algo deu errado no caminho, e
        // aceitar como "nada mudou" esconderia o erro.
        if (passadaCompleta || resposta is null || resposta.Count == 0)
            return new PlanoDeBusca(todas, Removidos: true, Completa: true);

        // Tabela que a função não conhece (alguém criou uma e esqueceu de
        // acrescentá-la ao SQL) é buscada sempre.
        var buscar = todas
            .Where(t => !resposta.TryGetValue(t, out var mudou) || mudou)
            .ToHashSet();

        var removidos = !resposta.TryGetValue(NomeDasRemocoes, out var houveRemocao) || houveRemocao;

        return new PlanoDeBusca(buscar, removidos, Completa: false);
    }
}
