using Microsoft.Data.Sqlite;

namespace GEA.Data;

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
        Caminho = caminho ?? CaminhoPadrao();
        Directory.CreateDirectory(Path.GetDirectoryName(Caminho)!);
    }

    public static string CaminhoPadrao()
    {
        var raiz = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(raiz, "GEA", "gea.db");
    }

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
