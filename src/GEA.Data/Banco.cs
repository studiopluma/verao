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
        Caminho = caminho ?? CaminhoAntigo();
        Directory.CreateDirectory(Path.GetDirectoryName(Caminho)!);
    }

    /// <summary>
    /// Arquivo do escritório aberto. Cada escritório tem o seu, para que
    /// trocar de conta na mesma máquina não misture dados.
    /// </summary>
    public static string CaminhoDoEspelho(Guid empresaId)
    {
        var raiz = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(raiz, "GEA", $"espelho-{empresaId:N}.db");
    }

    /// <summary>Banco antigo, de antes do servidor. Só serve para a importação.</summary>
    public static string CaminhoAntigo()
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
