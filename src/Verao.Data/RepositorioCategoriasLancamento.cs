using Verao.Core.Modelos;

namespace Verao.Data;

/// <summary>
/// As categorias de Entradas/Saídas do escritório. Lançamento sem categoria é
/// um caso normal (é o que o robô de WhatsApp sempre grava): apagar uma
/// categoria só deixa os lançamentos dela sem nenhuma.
/// </summary>
public sealed partial class Repositorio
{
    public List<CategoriaLancamento> ListarCategoriasDeLancamento()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT id, nome, cor FROM categoria_lancamento ORDER BY criado_em, nome COLLATE NOCASE;";

        var lista = new List<CategoriaLancamento>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(new CategoriaLancamento
            {
                Id = Guid.Parse(r.GetString(0)),
                Nome = r.GetString(1),
                Cor = (int)r.GetInt64(2)
            });
        return lista;
    }

    /// <summary>
    /// A cor é a primeira da paleta que nenhuma categoria usa ainda — assim as
    /// primeiras dez categorias ficam todas distinguíveis no gráfico. Só a
    /// décima primeira em diante repete cor.
    /// </summary>
    public Guid CriarCategoriaDeLancamento(string nome)
    {
        var usadas = ListarCategoriasDeLancamento().Select(c => c.Cor).ToHashSet();
        var cor = Enumerable.Range(1, CategoriaLancamento.CoresNaPaleta).FirstOrDefault(c => !usadas.Contains(c));
        if (cor == 0) cor = usadas.Count % CategoriaLancamento.CoresNaPaleta + 1;

        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO categoria_lancamento (id, nome, cor, criado_em)
            VALUES ($id, $nome, $cor, $criado);
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$nome", nome);
        cmd.Parameters.AddWithValue("$cor", cor);
        cmd.Parameters.AddWithValue("$criado", DateTime.Now.ToString("o"));
        cmd.ExecuteNonQuery();
        return id;
    }

    public void AlterarCorDaCategoriaDeLancamento(Guid id, int cor)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE categoria_lancamento SET cor = $cor WHERE id = $id;";
        cmd.Parameters.AddWithValue("$cor", cor);
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    public void RenomearCategoriaDeLancamento(Guid id, string nome)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE categoria_lancamento SET nome = $nome WHERE id = $id;";
        cmd.Parameters.AddWithValue("$nome", nome);
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Os lançamentos da categoria são soltos antes, um a um, e não só pelo
    /// "on delete set null" do servidor: aqui no espelho local não há esse
    /// efeito, e uma linha apontando para uma categoria que não existe mais
    /// ficaria invisível em qualquer filtro.
    /// </summary>
    public void ExcluirCategoriaDeLancamento(Guid id)
    {
        using var con = _banco.Abrir();
        using var soltar = con.CreateCommand();
        soltar.CommandText = "UPDATE entradas_saidas SET categoria_id = NULL WHERE categoria_id = $id;";
        soltar.Parameters.AddWithValue("$id", id.ToString());
        soltar.ExecuteNonQuery();

        using var cmd = con.CreateCommand();
        cmd.CommandText = "DELETE FROM categoria_lancamento WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }
}
