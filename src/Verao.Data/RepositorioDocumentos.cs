using Verao.Core.Modelos;

namespace Verao.Data;

/// <summary>
/// Os modelos de documento do escritório e o histórico do que foi gerado a
/// partir deles. O .docx fica no banco como base64 (texto): ver
/// servidor/43_documentos.sql para o porquê.
/// </summary>
public sealed partial class Repositorio
{
    // ------------------------------------------------------------------ modelos

    /// <summary>
    /// Os modelos, SEM o arquivo: a lista mostra nome, categoria e tamanho, e
    /// carregar cada .docx só para desenhar uma linha seria pagar centenas de KB
    /// por nada. O tamanho vem do comprimento do texto (base64 = 4/3 do arquivo).
    /// </summary>
    public List<DocumentoModelo> ListarModelosDeDocumento()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT id, nome, categoria, descricao, nome_arquivo, criado_em, (LENGTH(conteudo_base64) * 3) / 4
              FROM documento_modelo
             ORDER BY categoria, nome COLLATE NOCASE;
            """;

        var lista = new List<DocumentoModelo>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(new DocumentoModelo
            {
                Id = Guid.Parse(r.GetString(0)),
                Nome = r.GetString(1),
                Categoria = r.GetString(2),
                Descricao = r.GetString(3),
                NomeArquivo = r.GetString(4),
                CriadoEm = LerDataHora(r, 5),
                TamanhoEmBytes = (int)r.GetInt64(6)
            });
        return lista;
    }

    /// <summary>O .docx do modelo, ou nulo se o modelo não existe (ou veio vazio).</summary>
    public byte[]? ObterConteudoDoModelo(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT conteudo_base64 FROM documento_modelo WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());

        if (cmd.ExecuteScalar() is not string texto || texto.Length == 0) return null;

        try { return Convert.FromBase64String(texto); }
        catch (FormatException ex)
        {
            Registro.Erro("modelo de documento com conteúdo ilegível", ex);
            return null;
        }
    }

    public Guid CriarModeloDeDocumento(string nome, string categoria, string descricao,
                                       string nomeArquivo, byte[] conteudo)
    {
        if (conteudo.Length > DocumentoModelo.TamanhoMaximoEmBytes)
            throw new InvalidOperationException("O arquivo é grande demais para ser um modelo.");

        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO documento_modelo (id, nome, categoria, descricao, nome_arquivo, conteudo_base64, criado_em)
            VALUES ($id, $nome, $categoria, $descricao, $arquivo, $conteudo, $criado);
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$nome", nome.Trim());
        cmd.Parameters.AddWithValue("$categoria", CategoriasDeDocumento.Normalizar(categoria));
        cmd.Parameters.AddWithValue("$descricao", descricao.Trim());
        cmd.Parameters.AddWithValue("$arquivo", nomeArquivo);
        cmd.Parameters.AddWithValue("$conteudo", Convert.ToBase64String(conteudo));
        cmd.Parameters.AddWithValue("$criado", DateTime.Now.ToString("o"));
        cmd.ExecuteNonQuery();
        return id;
    }

    /// <summary>Troca só o arquivo: nome, categoria e descrição continuam.</summary>
    public void SubstituirArquivoDoModelo(Guid id, string nomeArquivo, byte[] conteudo)
    {
        if (conteudo.Length > DocumentoModelo.TamanhoMaximoEmBytes)
            throw new InvalidOperationException("O arquivo é grande demais para ser um modelo.");

        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE documento_modelo SET nome_arquivo = $arquivo, conteudo_base64 = $conteudo WHERE id = $id;";
        cmd.Parameters.AddWithValue("$arquivo", nomeArquivo);
        cmd.Parameters.AddWithValue("$conteudo", Convert.ToBase64String(conteudo));
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    /// <summary>Troca nome, categoria e descrição; o arquivo não é tocado.</summary>
    public void SalvarDadosDoModelo(Guid id, string nome, string categoria, string descricao)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE documento_modelo SET nome = $nome, categoria = $categoria, descricao = $descricao WHERE id = $id;";
        cmd.Parameters.AddWithValue("$nome", nome.Trim());
        cmd.Parameters.AddWithValue("$categoria", CategoriasDeDocumento.Normalizar(categoria));
        cmd.Parameters.AddWithValue("$descricao", descricao.Trim());
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    public void ExcluirModeloDeDocumento(Guid id)
    {
        using var con = _banco.Abrir();

        // O histórico guarda o nome do modelo por conta própria: apagar o modelo
        // não pode apagar a prova de que um documento foi gerado a partir dele.
        using (var solta = con.CreateCommand())
        {
            solta.CommandText = "UPDATE documento_gerado SET modelo_id = NULL WHERE modelo_id = $id;";
            solta.Parameters.AddWithValue("$id", id.ToString());
            solta.ExecuteNonQuery();
        }

        using var cmd = con.CreateCommand();
        cmd.CommandText = "DELETE FROM documento_modelo WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    // ---------------------------------------------------------------- histórico

    public Guid RegistrarDocumentoGerado(DocumentoGerado d)
    {
        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO documento_gerado (id, modelo_id, modelo_nome, projeto_id, contato_id, nome_arquivo, gerado_por, gerado_em)
            VALUES ($id, $modelo, $modeloNome, $projeto, $contato, $arquivo, $por, $em);
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$modelo", (object?)d.ModeloId?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$modeloNome", d.ModeloNome);
        cmd.Parameters.AddWithValue("$projeto", (object?)d.ProjetoId?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$contato", (object?)d.ContatoId?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$arquivo", d.NomeArquivo);
        cmd.Parameters.AddWithValue("$por", (object?)d.GeradoPor?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$em", d.GeradoEm.ToString("o"));
        cmd.ExecuteNonQuery();
        return id;
    }

    /// <summary>Os mais recentes primeiro. Com <paramref name="projetoId"/>, só os daquele projeto.</summary>
    public List<DocumentoGerado> ListarDocumentosGerados(Guid? projetoId = null, int limite = 200)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT id, modelo_id, modelo_nome, projeto_id, contato_id, nome_arquivo, gerado_por, gerado_em
              FROM documento_gerado
             WHERE ($projeto IS NULL OR projeto_id = $projeto)
             ORDER BY gerado_em DESC
             LIMIT $limite;
            """;
        cmd.Parameters.AddWithValue("$projeto", (object?)projetoId?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$limite", limite);

        static Guid? Id(Microsoft.Data.Sqlite.SqliteDataReader r, int i) =>
            r.IsDBNull(i) || r.GetString(i).Length == 0 ? null : Guid.Parse(r.GetString(i));

        var lista = new List<DocumentoGerado>();
        using var rd = cmd.ExecuteReader();
        while (rd.Read())
            lista.Add(new DocumentoGerado
            {
                Id = Guid.Parse(rd.GetString(0)),
                ModeloId = Id(rd, 1),
                ModeloNome = rd.GetString(2),
                ProjetoId = Id(rd, 3),
                ContatoId = Id(rd, 4),
                NomeArquivo = rd.GetString(5),
                GeradoPor = Id(rd, 6),
                GeradoEm = LerDataHora(rd, 7)
            });
        return lista;
    }

    public void ExcluirDocumentoGerado(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "DELETE FROM documento_gerado WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }
}
