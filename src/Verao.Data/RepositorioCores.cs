using Verao.Core.Modelos;

namespace Verao.Data;

/// <summary>
/// A cor de cada tarefa e de cada projeto — a etiqueta do cartão, e a fatia da
/// pizza do Tempo. Fica à parte das leituras de tarefa e de projeto de
/// propósito: são muitas, cada uma com a sua lista de colunas, e a cor só
/// interessa a quem desenha a etiqueta.
///
/// O que se guarda é o número descrito em <see cref="CoresDoAplicativo"/>.
/// Zero quer dizer "ninguém escolheu": quem desenha usa a cor automática do
/// item, e não grava nada — desenhar a tela nunca grava.
/// </summary>
public sealed partial class Repositorio
{
    /// <summary>
    /// Escolhe, na hora de criar, a cor da lista (1 a 20) que MENOS itens da
    /// tabela usam, e a de menor número no empate. Com isso as primeiras vinte
    /// tarefas nascem todas diferentes, e depois a repetição é a menor possível.
    /// Sem isto, a cor viria do identificador, e duas tarefas vizinhas na
    /// pizza do Tempo cairiam na mesma cor por puro acaso.
    ///
    /// O texto é montado com o nome da tabela (que vem do código, nunca de
    /// quem digita) porque o SQLite não aceita nome de tabela como parâmetro.
    /// </summary>
    private static string CorMenosUsada(string tabela, int limite = CoresDoAplicativo.Quantidade) => $"""
        (SELECT n FROM (WITH RECURSIVE s(n) AS
                          (SELECT 1 UNION ALL SELECT n + 1 FROM s WHERE n < {limite})
                        SELECT n FROM s
                         ORDER BY (SELECT COUNT(*) FROM {tabela} WHERE cor = s.n), n LIMIT 1))
        """;

    public Dictionary<Guid, int> CoresDasTarefas() => LerCores("tarefa");

    public Dictionary<Guid, int> CoresDosProjetos() => LerCores("projeto");

    private Dictionary<Guid, int> LerCores(string tabela)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = $"SELECT id, cor FROM {tabela};";

        var mapa = new Dictionary<Guid, int>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            mapa[Guid.Parse(r.GetString(0))] = (int)r.GetInt64(1);
        return mapa;
    }

    /// <summary>A cor de cada integrante, pelo identificador dele. As pessoas usam as dez primeiras da lista.</summary>
    public Dictionary<Guid, int> CoresDosMembros() => LerCores("membro");

    /// <summary>A cor guardada de um integrante (0 se ninguém escolheu).</summary>
    public int ObterCorDoMembro(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT cor FROM membro WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        return cmd.ExecuteScalar() is long n ? (int)n : 0;
    }

    public void AlterarCorDoMembro(Guid id, int cor) => GravarCor("membro", id, cor, CoresDoAplicativo.ParaCategorias);

    public void AlterarCorDaTarefa(Guid id, int cor) => GravarCor("tarefa", id, cor);

    public void AlterarCorDoProjeto(Guid id, int cor) => GravarCor("projeto", id, cor);

    private void GravarCor(string tabela, Guid id, int cor, int limite = CoresDoAplicativo.Quantidade)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = $"UPDATE {tabela} SET cor = $cor WHERE id = $id;";
        cmd.Parameters.AddWithValue("$cor", CoresDoAplicativo.Normalizar(cor, limite));
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }
}
