using Microsoft.Data.Sqlite;

namespace Verao.Data;

/// <summary>
/// Ponto único de acesso ao arquivo do banco. O SQLite guarda tudo em um
/// arquivo só, que fica na pasta de dados do usuário — não dentro do projeto,
/// para que atualizar o aplicativo nunca apague o trabalho.
/// </summary>
public sealed class Banco
{
    public string Caminho { get; }

    public Banco(string? caminho = null)
    {
        Caminho = caminho ?? CaminhoAntigo();
        Directory.CreateDirectory(Path.GetDirectoryName(Caminho)!);
    }

    /// <summary>
    /// Arquivo do escritório aberto. Cada escritório tem o seu, para que
    /// trocar de conta na mesma máquina não misture dados.
    /// </summary>
    public static string CaminhoDoEspelho(Guid empresaId)
        => Path.Combine(PastaDoAplicativo.Raiz(), $"espelho-{empresaId:N}.db");

    /// <summary>
    /// Banco antigo, de antes do servidor. Só serve para a importação.
    /// O arquivo continua se chamando gea.db: é o banco daquela época, e
    /// renomeá-lo pediria uma segunda migração para não ganhar nada.
    /// </summary>
    public static string CaminhoAntigo()
        => Path.Combine(PastaDoAplicativo.Raiz(), "gea.db");

    public SqliteConnection Abrir()
    {
        var con = new SqliteConnection($"Data Source={Caminho}");
        con.Open();

        using var cmd = con.CreateCommand();
        // Chaves estrangeiras não são checadas por padrão no SQLite.
        cmd.CommandText = "PRAGMA foreign_keys = ON;";
        cmd.ExecuteNonQuery();

        return con;
    }
}
