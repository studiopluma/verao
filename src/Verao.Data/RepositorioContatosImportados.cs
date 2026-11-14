using Verao.Core.Modelos;

namespace Verao.Data;

public sealed partial class Repositorio
{
    /// <summary>
    /// Cria vários contatos de uma vez (a importação de uma planilha), numa única
    /// transação: ou entram todos, ou nenhum. Uma importação que parasse no meio
    /// deixaria metade da planilha cadastrada, e ninguém saberia qual metade.
    /// Cada contato entra com UMA gravação (e, portanto, uma entrada só na fila
    /// de sincronismo) — criar e depois editar duplicaria o trabalho para nada.
    /// </summary>
    public List<Guid> ImportarContatos(IEnumerable<Contato> contatos)
    {
        var ids = new List<Guid>();

        using var con = _banco.Abrir();
        using var tx = con.BeginTransaction();

        foreach (var c in contatos)
        {
            var id = Guid.NewGuid();

            using var cmd = con.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO contato (id, nome, tipo, papel, documento, email, telefone, cep,
                                     logradouro, numero, complemento, bairro, cidade, uf, observacoes, criado_em)
                VALUES ($id, $nome, $tipo, $papel, $documento, $email, $telefone, $cep,
                        $logradouro, $numero, $complemento, $bairro, $cidade, $uf, $observacoes, $criado);
                """;
            cmd.Parameters.AddWithValue("$id", id.ToString());
            cmd.Parameters.AddWithValue("$nome", c.Nome);
            cmd.Parameters.AddWithValue("$tipo", (int)c.Tipo);
            cmd.Parameters.AddWithValue("$papel", (int)c.Papel);
            cmd.Parameters.AddWithValue("$documento", c.Documento);
            cmd.Parameters.AddWithValue("$email", c.Email);
            cmd.Parameters.AddWithValue("$telefone", c.Telefone);
            cmd.Parameters.AddWithValue("$cep", c.Cep);
            cmd.Parameters.AddWithValue("$logradouro", c.Logradouro);
            cmd.Parameters.AddWithValue("$numero", c.Numero);
            cmd.Parameters.AddWithValue("$complemento", c.Complemento);
            cmd.Parameters.AddWithValue("$bairro", c.Bairro);
            cmd.Parameters.AddWithValue("$cidade", c.Cidade);
            cmd.Parameters.AddWithValue("$uf", c.Uf);
            cmd.Parameters.AddWithValue("$observacoes", c.Observacoes);
            cmd.Parameters.AddWithValue("$criado", DateTime.Now.ToString("o"));
            cmd.ExecuteNonQuery();

            ids.Add(id);
        }

        tx.Commit();
        return ids;
    }
}
