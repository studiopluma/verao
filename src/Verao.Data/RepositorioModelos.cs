using Verao.Core.Modelos;
using Microsoft.Data.Sqlite;

namespace Verao.Data;

/// <summary>
/// Leitura e gravação dos modelos de projeto. Fica separado do resto do
/// repositório porque é um assunto inteiro: modelo, tarefas do modelo e itens
/// de conferência, com a corrente de dependências entre eles.
/// </summary>
public sealed partial class Repositorio
{
    // ---------------------------------------------------------------- modelos

    public List<ModeloProjeto> ListarModelos()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT id, nome, descricao, criado_em FROM modelo ORDER BY nome;";

        var lista = new List<ModeloProjeto>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(new ModeloProjeto
            {
                Id = Guid.Parse(r.GetString(0)),
                Nome = r.GetString(1),
                Descricao = r.GetString(2),
                CriadoEm = LerDataHora(r, 3)
            });
        return lista;
    }

    public ModeloProjeto? ObterModelo(Guid id) =>
        ListarModelos().FirstOrDefault(m => m.Id == id);

    public Guid CriarModelo(string nome, string descricao = "")
    {
        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO modelo (id, nome, descricao, criado_em)
            VALUES ($id, $nome, $desc, $criado);
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$nome", nome);
        cmd.Parameters.AddWithValue("$desc", descricao);
        cmd.Parameters.AddWithValue("$criado", DateTime.Now.ToString("o"));
        cmd.ExecuteNonQuery();
        return id;
    }

    public void SalvarModelo(ModeloProjeto m)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE modelo SET nome = $nome, descricao = $desc WHERE id = $id;";
        cmd.Parameters.AddWithValue("$nome", m.Nome);
        cmd.Parameters.AddWithValue("$desc", m.Descricao);
        cmd.Parameters.AddWithValue("$id", m.Id);
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Apaga o modelo e tudo dentro dele. As tarefas do projeto que já foram
    /// criadas a partir dele não são tocadas: uma vez aplicadas, elas são do
    /// projeto e não do modelo.
    /// </summary>
    public void ExcluirModelo(Guid id)
    {
        using var con = _banco.Abrir();
        using var tx = con.BeginTransaction();

        // O banco local não cascateia; a ordem aqui faz o papel disso.
        Executar(con, tx, """
            DELETE FROM modelo_item
             WHERE modelo_tarefa_id IN (SELECT id FROM modelo_tarefa WHERE modelo_id = $id);
            """, id);
        Executar(con, tx, "DELETE FROM modelo_tarefa WHERE modelo_id = $id;", id);
        Executar(con, tx, "DELETE FROM modelo WHERE id = $id;", id);

        tx.Commit();

        static void Executar(SqliteConnection con, SqliteTransaction tx, string sql, Guid id)
        {
            using var cmd = con.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = sql;
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
    }

    // -------------------------------------------------------- tarefas do modelo

    public List<ModeloTarefa> ListarTarefasDoModelo(Guid modeloId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT id, modelo_id, etapa, titulo, descricao, prioridade,
                   duracao_dias, folga_dias, depende_de, ordem
              FROM modelo_tarefa WHERE modelo_id = $m ORDER BY ordem, id;
            """;
        cmd.Parameters.AddWithValue("$m", modeloId);

        var lista = new List<ModeloTarefa>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(new ModeloTarefa
            {
                Id = Guid.Parse(r.GetString(0)),
                ModeloId = Guid.Parse(r.GetString(1)),
                Etapa = r.GetString(2),
                Titulo = r.GetString(3),
                Descricao = r.GetString(4),
                Prioridade = (Prioridade)r.GetInt32(5),
                DuracaoDias = r.GetInt32(6),
                FolgaDias = r.GetInt32(7),
                DependeDe = r.IsDBNull(8) ? null : Guid.Parse(r.GetString(8)),
                Ordem = r.GetInt32(9)
            });
        return lista;
    }

    public Guid CriarTarefaDoModelo(Guid modeloId, string titulo, string etapa = "")
    {
        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO modelo_tarefa (id, modelo_id, etapa, titulo, ordem)
            VALUES ($id, $m, $etapa, $titulo,
                    COALESCE((SELECT MAX(ordem) + 1 FROM modelo_tarefa WHERE modelo_id = $m), 0));
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$m", modeloId);
        cmd.Parameters.AddWithValue("$etapa", etapa);
        cmd.Parameters.AddWithValue("$titulo", titulo);
        cmd.ExecuteNonQuery();
        return id;
    }

    public void SalvarTarefaDoModelo(ModeloTarefa t)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            UPDATE modelo_tarefa
               SET etapa = $etapa, titulo = $titulo, descricao = $desc,
                   prioridade = $prio, duracao_dias = $dur, folga_dias = $folga,
                   depende_de = $dep, ordem = $ordem
             WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$etapa", t.Etapa);
        cmd.Parameters.AddWithValue("$titulo", t.Titulo);
        cmd.Parameters.AddWithValue("$desc", t.Descricao);
        cmd.Parameters.AddWithValue("$prio", (int)t.Prioridade);
        cmd.Parameters.AddWithValue("$dur", Math.Max(1, t.DuracaoDias));
        cmd.Parameters.AddWithValue("$folga", Math.Max(0, t.FolgaDias));
        cmd.Parameters.AddWithValue("$dep", (object?)t.DependeDe ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$ordem", t.Ordem);
        cmd.Parameters.AddWithValue("$id", t.Id);
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Remove a tarefa do modelo. Quem dependia dela fica sem anterior, em vez
    /// de sumir junto: apagar uma tarefa do meio de uma corrente não pode
    /// apagar metade do modelo.
    /// </summary>
    public void ExcluirTarefaDoModelo(Guid id)
    {
        using var con = _banco.Abrir();
        using var tx = con.BeginTransaction();

        Executar("UPDATE modelo_tarefa SET depende_de = NULL WHERE depende_de = $id;");
        Executar("DELETE FROM modelo_item WHERE modelo_tarefa_id = $id;");
        Executar("DELETE FROM modelo_tarefa WHERE id = $id;");

        tx.Commit();

        void Executar(string sql)
        {
            using var cmd = con.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = sql;
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
    }

    public void ReordenarTarefasDoModelo(IEnumerable<Guid> idsNaOrdem)
    {
        using var con = _banco.Abrir();
        using var tx = con.BeginTransaction();

        var ordem = 0;
        foreach (var id in idsNaOrdem)
        {
            using var cmd = con.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE modelo_tarefa SET ordem = $o WHERE id = $id;";
            cmd.Parameters.AddWithValue("$o", ordem++);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        tx.Commit();
    }

    // --------------------------------------------------------- itens do modelo

    public List<ModeloItem> ListarItensDoModelo(Guid modeloTarefaId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT id, modelo_tarefa_id, texto, ordem
              FROM modelo_item WHERE modelo_tarefa_id = $t ORDER BY ordem, id;
            """;
        cmd.Parameters.AddWithValue("$t", modeloTarefaId);

        var lista = new List<ModeloItem>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(new ModeloItem
            {
                Id = Guid.Parse(r.GetString(0)),
                ModeloTarefaId = Guid.Parse(r.GetString(1)),
                Texto = r.GetString(2),
                Ordem = r.GetInt32(3)
            });
        return lista;
    }

    public Guid AdicionarItemDoModelo(Guid modeloTarefaId, string texto)
    {
        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO modelo_item (id, modelo_tarefa_id, texto, ordem)
            VALUES ($id, $t, $texto,
                    COALESCE((SELECT MAX(ordem) + 1 FROM modelo_item WHERE modelo_tarefa_id = $t), 0));
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$t", modeloTarefaId);
        cmd.Parameters.AddWithValue("$texto", texto);
        cmd.ExecuteNonQuery();
        return id;
    }

    public void SalvarItemDoModelo(Guid id, string texto)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE modelo_item SET texto = $texto WHERE id = $id;";
        cmd.Parameters.AddWithValue("$texto", texto);
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public void ExcluirItemDoModelo(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "DELETE FROM modelo_item WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    // ------------------------------------------------------------- duplicar

    /// <summary>
    /// Cria uma cópia inteira do modelo, com outro nome. A corrente de
    /// dependências é traduzida para os identificadores novos — sem isso, a
    /// cópia apontaria para as tarefas do original e as duas se misturariam.
    /// </summary>
    public Guid DuplicarModelo(Guid modeloId, string nomeNovo)
    {
        var original = ObterModelo(modeloId)
            ?? throw new InvalidOperationException("Modelo não encontrado.");

        var novoId = CriarModelo(nomeNovo, original.Descricao);
        var tarefas = ListarTarefasDoModelo(modeloId);

        var equivalente = new Dictionary<Guid, Guid>();

        foreach (var t in tarefas)
        {
            var id = CriarTarefaDoModelo(novoId, t.Titulo, t.Etapa);
            equivalente[t.Id] = id;

            foreach (var i in ListarItensDoModelo(t.Id))
                AdicionarItemDoModelo(id, i.Texto);
        }

        // Segunda volta: só agora todos os equivalentes existem.
        foreach (var t in tarefas)
            SalvarTarefaDoModelo(new ModeloTarefa
            {
                Id = equivalente[t.Id],
                ModeloId = novoId,
                Etapa = t.Etapa,
                Titulo = t.Titulo,
                Descricao = t.Descricao,
                Prioridade = t.Prioridade,
                DuracaoDias = t.DuracaoDias,
                FolgaDias = t.FolgaDias,
                DependeDe = t.DependeDe is { } d && equivalente.TryGetValue(d, out var novo)
                    ? novo
                    : null,
                Ordem = t.Ordem
            });

        return novoId;
    }

    // -------------------------------------------------------------- aplicar

    /// <summary>Quantas tarefas e itens entraram no projeto.</summary>
    public readonly record struct ResumoAplicacao(int Tarefas, int Itens);

    /// <summary>
    /// Cria no projeto as tarefas do modelo, com o checklist de cada uma.
    ///
    /// As tarefas nascem na primeira coluna do quadro e mantêm a corrente de
    /// dependências entre si. A data de início vale para as tarefas que não
    /// dependem de nenhuma outra; o resto o cronograma calcula.
    /// </summary>
    public ResumoAplicacao AplicarModelo(Guid modeloId, Guid projetoId, DateOnly inicio)
    {
        // A regra do M4 vale aqui, e não só na tela: quem contratou só a Fase 1 não recebe os
        // templates da Fase 3, venha o pedido de onde vier.
        if (!PodeAplicarModelo(projetoId, modeloId))
            throw new InvalidOperationException("Este template é de uma fase que o projeto não contratou.");

        var tarefas = ListarTarefasDoModelo(modeloId);
        if (tarefas.Count == 0) return new ResumoAplicacao(0, 0);

        var primeiraColuna = ListarColunas().FirstOrDefault()
            ?? throw new InvalidOperationException("O quadro não tem colunas.");

        var equivalente = new Dictionary<Guid, Guid>();
        var itens = 0;

        foreach (var t in tarefas)
        {
            var id = CriarTarefa(t.Titulo, primeiraColuna.Id, projetoId);
            equivalente[t.Id] = id;

            foreach (var i in ListarItensDoModelo(t.Id))
            {
                AdicionarItemChecklist(id, i.Texto);
                itens++;
            }
        }

        foreach (var t in tarefas)
        {
            var tarefa = ObterTarefa(equivalente[t.Id])!;
            tarefa.Etapa = t.Etapa;
            tarefa.Descricao = t.Descricao;
            tarefa.Prioridade = t.Prioridade;
            tarefa.DuracaoDias = t.DuracaoDias;
            tarefa.FolgaDias = t.FolgaDias;
            tarefa.DependeDe = t.DependeDe is { } d && equivalente.TryGetValue(d, out var novo)
                ? novo
                : null;

            // Quem não depende de ninguém começa na data escolhida. Quem
            // depende tem o início calculado pela corrente, e uma data aqui
            // seria ignorada — ou pior, confundiria quem for ler depois.
            tarefa.Inicio = tarefa.DependeDe is null ? inicio : null;

            SalvarTarefa(tarefa);
        }

        // Fora de SalvarTarefa de propósito: aquele método é o caminho da
        // edição normal, e não deve ter como gravar uma origem — só a
        // aplicação do template marca isto, uma vez, na criação.
        MarcarOrigemDoModelo(equivalente.Values, modeloId);

        return new ResumoAplicacao(tarefas.Count, itens);
    }

    private void MarcarOrigemDoModelo(IEnumerable<Guid> tarefaIds, Guid modeloId)
    {
        using var con = _banco.Abrir();
        using var tx = con.BeginTransaction();

        foreach (var id in tarefaIds)
        {
            using var cmd = con.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE tarefa SET modelo_origem_id = $modelo WHERE id = $id;";
            cmd.Parameters.AddWithValue("$modelo", modeloId.ToString());
            cmd.Parameters.AddWithValue("$id", id.ToString());
            cmd.ExecuteNonQuery();
        }

        tx.Commit();
    }

    // ---------------------------------------------------- vários no mesmo projeto

    /// <summary>Quais templates já têm ao menos uma tarefa neste projeto —
    /// para a ficha do projeto saber quais caixas marcar.</summary>
    public HashSet<Guid> ModelosAplicados(Guid projetoId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT DISTINCT modelo_origem_id FROM tarefa
             WHERE projeto_id = $projeto AND modelo_origem_id IS NOT NULL;
            """;
        cmd.Parameters.AddWithValue("$projeto", projetoId.ToString());

        var conjunto = new HashSet<Guid>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            conjunto.Add(Guid.Parse(r.GetString(0)));
        return conjunto;
    }

    /// <summary>
    /// Só é seguro tirar um template do projeto enquanto nenhuma das tarefas
    /// dele tem tempo registrado — "iniciada" aqui quer dizer isso, e não
    /// "editada": título, checklist e coluna podem ter mudado à vontade.
    /// </summary>
    public bool PodeRemoverModelo(Guid projetoId, Guid modeloId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*) FROM registro_tempo r
              JOIN tarefa t ON t.id = r.tarefa_id
             WHERE t.projeto_id = $projeto AND t.modelo_origem_id = $modelo;
            """;
        cmd.Parameters.AddWithValue("$projeto", projetoId.ToString());
        cmd.Parameters.AddWithValue("$modelo", modeloId.ToString());
        return Convert.ToInt32(cmd.ExecuteScalar()) == 0;
    }

    /// <summary>
    /// Apaga do projeto todas as tarefas que vieram deste template — o
    /// chamador já confirmou com <see cref="PodeRemoverModelo"/> antes.
    /// Devolve quantas tarefas saíram, para a mensagem da tela.
    /// </summary>
    public int RemoverModelo(Guid projetoId, Guid modeloId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            DELETE FROM tarefa WHERE projeto_id = $projeto AND modelo_origem_id = $modelo;
            """;
        cmd.Parameters.AddWithValue("$projeto", projetoId.ToString());
        cmd.Parameters.AddWithValue("$modelo", modeloId.ToString());
        return cmd.ExecuteNonQuery();
    }
}
