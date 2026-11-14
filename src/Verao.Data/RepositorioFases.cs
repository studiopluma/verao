using Verao.Core.Modelos;

namespace Verao.Data;

/// <summary>
/// Fases: grupos de templates e as fases que cada projeto contratou
/// (servidor/53_fases_grupos_de_templates.sql). Leituras só leem.
/// </summary>
public sealed partial class Repositorio
{
    /// <summary>
    /// Id fixo da contratação de uma fase por um projeto: dois computadores que a marcam ao mesmo
    /// tempo criam a MESMA linha (o upsert os une) e o servidor não precisa recusar a segunda
    /// (projeto_fase_unica). Mesma ideia de <see cref="IdDaLinhaDoMembro"/>.
    /// </summary>
    public static Guid IdDaFaseContratada(Guid projetoId, Guid grupoId)
    {
        var bytes = System.Security.Cryptography.MD5.HashData(
            System.Text.Encoding.UTF8.GetBytes($"projeto_fase:{projetoId:N}:{grupoId:N}"));
        return new Guid(bytes);
    }

    // ------------------------------------------------------------------ fases

    public List<ModeloGrupo> ListarGruposDeModelo()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT id, nome, ordem FROM modelo_grupo ORDER BY ordem, nome COLLATE NOCASE;";

        var lista = new List<ModeloGrupo>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(new ModeloGrupo { Id = Guid.Parse(r.GetString(0)), Nome = r.GetString(1), Ordem = (int)r.GetInt64(2) });
        return lista;
    }

    public Guid CriarGrupoDeModelo(string nome)
    {
        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO modelo_grupo (id, nome, ordem)
            VALUES ($id, $nome, COALESCE((SELECT MAX(ordem) + 1 FROM modelo_grupo), 0));
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$nome", nome.Trim());
        cmd.ExecuteNonQuery();
        return id;
    }

    public void RenomearGrupoDeModelo(Guid id, string nome)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE modelo_grupo SET nome = $nome WHERE id = $id;";
        cmd.Parameters.AddWithValue("$nome", nome.Trim());
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Apaga a fase. Os templates NÃO são apagados: ficam sem fase. As contratações da fase saem
    /// junto. O banco local não cascateia, então a ordem aqui faz o papel disso.
    /// </summary>
    public void ExcluirGrupoDeModelo(Guid id)
    {
        using var con = _banco.Abrir();
        using var tx = con.BeginTransaction();
        using var cmd = con.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            DELETE FROM projeto_fase WHERE grupo_id = $id;
            UPDATE modelo SET grupo_id = NULL WHERE grupo_id = $id;
            DELETE FROM modelo_grupo WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
        tx.Commit();
    }

    /// <summary>A fase do template (nulo = sem fase).</summary>
    public Guid? ObterGrupoDoModelo(Guid modeloId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT grupo_id FROM modelo WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", modeloId.ToString());
        return cmd.ExecuteScalar() is string s && Guid.TryParse(s, out var g) ? g : null;
    }

    public void DefinirGrupoDoModelo(Guid modeloId, Guid? grupoId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE modelo SET grupo_id = $g WHERE id = $id;";
        cmd.Parameters.AddWithValue("$g", (object?)grupoId?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$id", modeloId.ToString());
        cmd.ExecuteNonQuery();
    }

    /// <summary>Os templates de cada fase, de uma vez (id da fase → ids dos templates).</summary>
    public Dictionary<Guid, List<Guid>> ModelosPorGrupo()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT grupo_id, id FROM modelo WHERE grupo_id IS NOT NULL ORDER BY nome COLLATE NOCASE;";

        var mapa = new Dictionary<Guid, List<Guid>>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            if (Guid.TryParse(r.GetString(0), out var g) && Guid.TryParse(r.GetString(1), out var m))
            {
                if (!mapa.TryGetValue(g, out var l)) mapa[g] = l = [];
                l.Add(m);
            }
        return mapa;
    }

    // ------------------------------------------------- fases contratadas por projeto

    public HashSet<Guid> FasesContratadas(Guid projetoId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT grupo_id FROM projeto_fase WHERE projeto_id = $p;";
        cmd.Parameters.AddWithValue("$p", projetoId.ToString());

        var conjunto = new HashSet<Guid>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            if (Guid.TryParse(r.GetString(0), out var g)) conjunto.Add(g);
        return conjunto;
    }

    /// <summary>
    /// Marca ou desmarca a fase como contratada no projeto. Desmarcar NÃO apaga as tarefas que já
    /// vieram dos templates dela: só impede de aplicar mais. Marcar de novo é um upsert por id fixo.
    /// </summary>
    public void DefinirFaseContratada(Guid projetoId, Guid grupoId, bool contratada)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();

        if (contratada)
        {
            cmd.CommandText = """
                INSERT INTO projeto_fase (id, projeto_id, grupo_id) VALUES ($id, $p, $g)
                ON CONFLICT (id) DO NOTHING;
                """;
            cmd.Parameters.AddWithValue("$id", IdDaFaseContratada(projetoId, grupoId).ToString());
            cmd.Parameters.AddWithValue("$p", projetoId.ToString());
            cmd.Parameters.AddWithValue("$g", grupoId.ToString());
        }
        else
        {
            cmd.CommandText = "DELETE FROM projeto_fase WHERE projeto_id = $p AND grupo_id = $g;";
            cmd.Parameters.AddWithValue("$p", projetoId.ToString());
            cmd.Parameters.AddWithValue("$g", grupoId.ToString());
        }

        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Pode aplicar este template neste projeto? Um template sem fase sempre pode. Um template de
    /// uma fase só pode se o projeto contratou aquela fase: é a regra do M4 (quem contratou só a
    /// Fase 1 não recebe a Fase 3).
    /// </summary>
    public bool PodeAplicarModelo(Guid projetoId, Guid modeloId) =>
        ObterGrupoDoModelo(modeloId) is not { } grupo || FasesContratadas(projetoId).Contains(grupo);

    /// <summary>
    /// Quantas tarefas do projeto vieram de templates de cada fase, e quantas já estão concluídas
    /// (id da fase → (tarefas, concluídas)). Uma consulta só para todas as fases.
    /// </summary>
    public Dictionary<Guid, (int Tarefas, int Concluidas)> ContarTarefasPorFase(Guid projetoId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT m.grupo_id, COUNT(*), SUM(CASE WHEN t.concluida_em IS NOT NULL THEN 1 ELSE 0 END)
              FROM tarefa t
              JOIN modelo m ON m.id = t.modelo_origem_id
             WHERE t.projeto_id = $p AND m.grupo_id IS NOT NULL
             GROUP BY m.grupo_id;
            """;
        cmd.Parameters.AddWithValue("$p", projetoId.ToString());

        var mapa = new Dictionary<Guid, (int, int)>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            if (Guid.TryParse(r.GetString(0), out var g))
                mapa[g] = ((int)r.GetInt64(1), r.IsDBNull(2) ? 0 : (int)r.GetInt64(2));
        return mapa;
    }
}
