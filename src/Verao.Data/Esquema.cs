using Microsoft.Data.Sqlite;

namespace Verao.Data;

/// <summary>
/// Cria e atualiza a estrutura do banco. Cada mudança futura entra como uma
/// nova versão aqui embaixo; assim bancos antigos se atualizam sozinhos em vez
/// de quebrar quando o aplicativo muda.
/// </summary>
public static class Esquema
{
    private const int VersaoAtual = 10;

    public static void Garantir(Banco banco)
    {
        using var con = banco.Abrir();

        var versao = LerVersao(con);
        if (versao >= VersaoAtual)
            return;

        using var tx = con.BeginTransaction();

        if (versao < 1)
            Versao1(con, tx);

        if (versao < 2)
            Versao2(con, tx);

        if (versao < 3)
            Versao3(con, tx);

        if (versao < 4)
            Versao4(con, tx);

        if (versao < 5)
            Versao5(con, tx);

        if (versao < 6)
            Versao6(con, tx);

        if (versao < 7)
            Versao7(con, tx);

        if (versao < 8)
            Versao8(con, tx);

        if (versao < 9)
            Versao9(con, tx);

        if (versao < 10)
            Versao10(con, tx);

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

    /// <summary>
    /// Remove a coluna "Em atraso". Atraso é consequência do prazo, não um
    /// estado que se escolhe — o cartão vencido passa a ser destacado em
    /// qualquer coluna. As tarefas que estavam ali vão para "Em andamento",
    /// ou para a primeira coluna que não encerra o trabalho.
    ///
    /// A versão 1 acima não é reescrita de propósito: ela registra o que os
    /// bancos antigos realmente receberam. Cada mudança entra como um passo
    /// novo, e é isso que permite atualizar sem perder nada.
    /// </summary>
    private static void Versao2(SqliteConnection con, SqliteTransaction tx)
    {
        var atrasoId = EscalarInt(con, tx,
            "SELECT id FROM coluna WHERE nome = 'Em atraso' LIMIT 1;");

        if (atrasoId is null)
            return;

        var destinoId = EscalarInt(con, tx,
            "SELECT id FROM coluna WHERE nome = 'Em andamento' LIMIT 1;")
            ?? EscalarInt(con, tx,
                $"SELECT id FROM coluna WHERE conclui = 0 AND id <> {atrasoId} ORDER BY ordem LIMIT 1;");

        if (destinoId is null)
            return;

        Executar(con, tx, $"""
            UPDATE tarefa
               SET coluna_id = {destinoId},
                   ordem     = ordem + COALESCE((SELECT MAX(ordem) + 1 FROM tarefa WHERE coluna_id = {destinoId}), 0)
             WHERE coluna_id = {atrasoId};

            DELETE FROM coluna WHERE id = {atrasoId};
            """);

        // Fecha o buraco deixado na sequência das colunas.
        Executar(con, tx, """
            UPDATE coluna
               SET ordem = (SELECT COUNT(*) FROM coluna c2 WHERE c2.ordem < coluna.ordem);
            """);
    }

    /// <summary>
    /// Guarda preferências soltas do aplicativo: nome do escritório, do
    /// usuário, textos editáveis da interface. Uma tabela de chave e valor
    /// evita ter que alterar o esquema a cada texto novo que virar editável.
    /// </summary>
    private static void Versao3(SqliteConnection con, SqliteTransaction tx)
    {
        Executar(con, tx, """
            CREATE TABLE config (
                chave TEXT PRIMARY KEY,
                valor TEXT NOT NULL
            );

            INSERT INTO config (chave, valor) VALUES
                ('escritorio.nome',   'Escritório de Exemplo'),
                ('usuario.nome',      'Mayckon Vares'),
                ('tarefas.subtitulo', 'Quadro Kanban das atividades do escritório.');
            """);
    }

    /// <summary>
    /// O projeto ganha situação, início e entrega. O campo booleano "ativo"
    /// vira a situação: quem estava desligado passa a Arquivado. Depois ele é
    /// removido, para não existirem duas formas de dizer a mesma coisa.
    /// </summary>
    private static void Versao4(SqliteConnection con, SqliteTransaction tx)
    {
        Executar(con, tx, """
            ALTER TABLE projeto ADD COLUMN situacao INTEGER NOT NULL DEFAULT 0;
            ALTER TABLE projeto ADD COLUMN inicio  TEXT;
            ALTER TABLE projeto ADD COLUMN entrega TEXT;

            UPDATE projeto SET situacao = CASE WHEN ativo = 1 THEN 0 ELSE 3 END;

            ALTER TABLE projeto DROP COLUMN ativo;
            """);
    }

    /// <summary>
    /// Cadastro de contatos: clientes, fornecedores e colaboradores.
    /// O documento é guardado só com dígitos, para que a busca funcione com ou
    /// sem pontuação; a formatação acontece na hora de mostrar.
    /// </summary>
    private static void Versao5(SqliteConnection con, SqliteTransaction tx)
    {
        Executar(con, tx, """
            CREATE TABLE contato (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                nome        TEXT    NOT NULL,
                tipo        INTEGER NOT NULL DEFAULT 0,
                papel       INTEGER NOT NULL DEFAULT 0,
                documento   TEXT    NOT NULL DEFAULT '',
                email       TEXT    NOT NULL DEFAULT '',
                telefone    TEXT    NOT NULL DEFAULT '',
                cep         TEXT    NOT NULL DEFAULT '',
                logradouro  TEXT    NOT NULL DEFAULT '',
                numero      TEXT    NOT NULL DEFAULT '',
                complemento TEXT    NOT NULL DEFAULT '',
                bairro      TEXT    NOT NULL DEFAULT '',
                cidade      TEXT    NOT NULL DEFAULT '',
                uf          TEXT    NOT NULL DEFAULT '',
                observacoes TEXT    NOT NULL DEFAULT '',
                criado_em   TEXT    NOT NULL
            );

            CREATE INDEX ix_contato_nome ON contato(nome);
            CREATE INDEX ix_contato_doc  ON contato(documento);
            """);
    }

    /// <summary>
    /// O cliente do projeto passa a poder apontar para o cadastro de contatos.
    /// O texto livre continua existindo: projetos antigos, ou clientes que
    /// ninguém quis cadastrar, seguem funcionando sem vínculo.
    ///
    /// Projetos cujo texto bate exatamente com o nome de um contato já saem
    /// amarrados — o resto fica para o usuário escolher quando abrir o projeto.
    /// </summary>
    private static void Versao6(SqliteConnection con, SqliteTransaction tx)
    {
        Executar(con, tx, """
            ALTER TABLE projeto ADD COLUMN contato_id INTEGER
                REFERENCES contato(id) ON DELETE SET NULL;

            UPDATE projeto
               SET contato_id = (SELECT c.id FROM contato c
                                  WHERE c.nome = projeto.cliente LIMIT 1)
             WHERE cliente <> '';
            """);
    }

    /// <summary>
    /// O membro deixa de ser só um nome e vira uma ficha: cargo, contato,
    /// documento e endereço. A tabela é a mesma, então o responsável já
    /// gravado nas tarefas continua apontando para o mesmo registro.
    /// </summary>
    private static void Versao7(SqliteConnection con, SqliteTransaction tx)
    {
        Executar(con, tx, """
            ALTER TABLE membro ADD COLUMN cargo       TEXT NOT NULL DEFAULT '';
            ALTER TABLE membro ADD COLUMN telefone    TEXT NOT NULL DEFAULT '';
            ALTER TABLE membro ADD COLUMN documento   TEXT NOT NULL DEFAULT '';
            ALTER TABLE membro ADD COLUMN cep         TEXT NOT NULL DEFAULT '';
            ALTER TABLE membro ADD COLUMN logradouro  TEXT NOT NULL DEFAULT '';
            ALTER TABLE membro ADD COLUMN numero      TEXT NOT NULL DEFAULT '';
            ALTER TABLE membro ADD COLUMN complemento TEXT NOT NULL DEFAULT '';
            ALTER TABLE membro ADD COLUMN bairro      TEXT NOT NULL DEFAULT '';
            ALTER TABLE membro ADD COLUMN cidade      TEXT NOT NULL DEFAULT '';
            ALTER TABLE membro ADD COLUMN uf          TEXT NOT NULL DEFAULT '';
            ALTER TABLE membro ADD COLUMN observacoes TEXT NOT NULL DEFAULT '';
            ALTER TABLE membro ADD COLUMN criado_em   TEXT NOT NULL DEFAULT '';
            """);

        // Registros anteriores não tinham data de criação.
        using var cmd = con.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "UPDATE membro SET criado_em = $agora WHERE criado_em = '';";
        cmd.Parameters.AddWithValue("$agora", DateTime.Now.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// A tarefa ganha o que o cronograma precisa: quando começa, quanto tempo
    /// leva e de qual tarefa depende.
    ///
    /// Prazo continua existindo e não se confunde com isso: prazo é o
    /// compromisso com o cliente, início mais duração é o plano de execução.
    /// Os dois juntos é que mostram quando o plano não cabe no compromisso.
    /// </summary>
    private static void Versao8(SqliteConnection con, SqliteTransaction tx)
    {
        Executar(con, tx, """
            ALTER TABLE tarefa ADD COLUMN inicio       TEXT;
            ALTER TABLE tarefa ADD COLUMN duracao_dias INTEGER NOT NULL DEFAULT 1;
            ALTER TABLE tarefa ADD COLUMN depende_de   INTEGER
                REFERENCES tarefa(id) ON DELETE SET NULL;

            CREATE INDEX ix_tarefa_depende ON tarefa(depende_de);
            """);
    }

    /// <summary>
    /// Dias em que o escritório não trabalha, além de sábado e domingo:
    /// feriado, ponte, recesso. Marcar um dia empurra o cronograma inteiro.
    /// </summary>
    private static void Versao9(SqliteConnection con, SqliteTransaction tx)
    {
        Executar(con, tx, """
            CREATE TABLE dia_sem_trabalho (
                data   TEXT PRIMARY KEY,
                motivo TEXT NOT NULL DEFAULT ''
            );
            """);
    }

    /// <summary>
    /// Folga entre uma tarefa e a anterior. Permite arrastar o começo de uma
    /// tarefa abrindo um vão, em vez de obrigá-la a emendar na anterior.
    /// </summary>
    private static void Versao10(SqliteConnection con, SqliteTransaction tx)
    {
        Executar(con, tx, """
            ALTER TABLE tarefa ADD COLUMN folga_dias INTEGER NOT NULL DEFAULT 0;
            """);
    }

    private static int? EscalarInt(SqliteConnection con, SqliteTransaction tx, string sql)
    {
        using var cmd = con.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        var r = cmd.ExecuteScalar();
        return r is null || r is DBNull ? null : Convert.ToInt32(r);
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
