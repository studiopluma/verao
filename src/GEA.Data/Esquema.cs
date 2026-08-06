using Microsoft.Data.Sqlite;

namespace GEA.Data;

/// <summary>
/// Cria e atualiza a estrutura do banco. Cada mudança futura entra como uma
/// nova versão aqui embaixo; assim bancos antigos se atualizam sozinhos em vez
/// de quebrar quando o aplicativo muda.
/// </summary>
public static class Esquema
{
    private const int VersaoAtual = 1;

    public static void Garantir(Banco banco)
    {
        using var con = banco.Abrir();

        var versao = LerVersao(con);
        if (versao >= VersaoAtual)
            return;

        using var tx = con.BeginTransaction();

        if (versao < 1)
            Versao1(con, tx);

        GravarVersao(con, tx, VersaoAtual);
        tx.Commit();
    }

    private static void Versao1(SqliteConnection con, SqliteTransaction tx)
    {
        Executar(con, tx, """
            CREATE TABLE projeto (
                id        INTEGER PRIMARY KEY AUTOINCREMENT,
                nome      TEXT    NOT NULL,
                codigo    TEXT    NOT NULL DEFAULT '',
                cliente   TEXT    NOT NULL DEFAULT '',
                ativo     INTEGER NOT NULL DEFAULT 1,
                criado_em TEXT    NOT NULL
            );

            CREATE TABLE membro (
                id       INTEGER PRIMARY KEY AUTOINCREMENT,
                nome     TEXT    NOT NULL,
                iniciais TEXT    NOT NULL DEFAULT '',
                email    TEXT    NOT NULL DEFAULT '',
                ativo    INTEGER NOT NULL DEFAULT 1
            );

            CREATE TABLE coluna (
                id      INTEGER PRIMARY KEY AUTOINCREMENT,
                nome    TEXT    NOT NULL,
                ordem   INTEGER NOT NULL,
                conclui INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE tarefa (
                id           INTEGER PRIMARY KEY AUTOINCREMENT,
                titulo       TEXT    NOT NULL,
                descricao    TEXT    NOT NULL DEFAULT '',
                projeto_id   INTEGER REFERENCES projeto(id) ON DELETE SET NULL,
                membro_id    INTEGER REFERENCES membro(id)  ON DELETE SET NULL,
                coluna_id    INTEGER NOT NULL REFERENCES coluna(id),
                prioridade   INTEGER NOT NULL DEFAULT 1,
                prazo        TEXT,
                ordem        INTEGER NOT NULL DEFAULT 0,
                criada_em    TEXT    NOT NULL,
                concluida_em TEXT
            );

            CREATE INDEX ix_tarefa_coluna  ON tarefa(coluna_id, ordem);
            CREATE INDEX ix_tarefa_projeto ON tarefa(projeto_id);

            CREATE TABLE checklist_item (
                id        INTEGER PRIMARY KEY AUTOINCREMENT,
                tarefa_id INTEGER NOT NULL REFERENCES tarefa(id) ON DELETE CASCADE,
                texto     TEXT    NOT NULL,
                feito     INTEGER NOT NULL DEFAULT 0,
                ordem     INTEGER NOT NULL DEFAULT 0
            );

            CREATE INDEX ix_checklist_tarefa ON checklist_item(tarefa_id, ordem);
            """);

        // Colunas iniciais do quadro.
        Executar(con, tx, """
            INSERT INTO coluna (nome, ordem, conclui) VALUES
                ('A fazer',      0, 0),
                ('Em andamento', 1, 0),
                ('Em atraso',    2, 0),
                ('Concluído',    3, 1);
            """);
    }

    private static int LerVersao(SqliteConnection con)
    {
        using var cmd = con.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static void GravarVersao(SqliteConnection con, SqliteTransaction tx, int versao)
    {
        using var cmd = con.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"PRAGMA user_version = {versao};";
        cmd.ExecuteNonQuery();
    }

    private static void Executar(SqliteConnection con, SqliteTransaction tx, string sql)
    {
        using var cmd = con.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}
