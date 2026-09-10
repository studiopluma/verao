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

    /// <summary>
    /// Chave do arquivo. Nula quer dizer banco aberto, sem cifra — é o caso
    /// dos bancos descartáveis dos testes e do pré-visualizador do editor,
    /// que não guardam dado de ninguém.
    /// </summary>
    private readonly string? _chave;

    public Banco(string? caminho = null, string? chave = null)
    {
        Caminho = caminho ?? CaminhoAntigo();
        _chave = chave;
        Directory.CreateDirectory(Path.GetDirectoryName(Caminho)!);
    }

    /// <summary>
    /// O espelho de um escritório, cifrado com a chave desta máquina.
    ///
    /// Se o arquivo existir aberto — de uma versão anterior à cifra — ele é
    /// convertido aqui, uma vez, sem perder nada. Isso importa: o espelho
    /// carrega a fila de alterações que ainda não subiram, e apagá-lo perderia
    /// o trabalho de quem editou sem internet.
    /// </summary>
    public static Banco DoEscritorio(Guid empresaId)
    {
        var caminho = CaminhoDoEspelho(empresaId);
        var chave = ChaveDoEspelho.Obter(empresaId);

        if (chave is not null)
            Cifra.ConverterSePreciso(caminho, chave);

        return new Banco(caminho, chave);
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
        var con = new SqliteConnection(Cifra.TextoDeConexao(Caminho, _chave));
        con.Open();

        using var cmd = con.CreateCommand();
        // Chaves estrangeiras não são checadas por padrão no SQLite.
        cmd.CommandText = "PRAGMA foreign_keys = ON;";
        cmd.ExecuteNonQuery();

        return con;
    }
}
