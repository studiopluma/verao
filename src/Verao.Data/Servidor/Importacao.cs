using Microsoft.Data.Sqlite;

namespace Verao.Data.Servidor;

/// <summary>Quanto veio de cada coisa. Serve para contar à pessoa o que entrou.</summary>
public readonly record struct ResumoImportacao(
    int Contatos, int Membros, int Projetos, int Tarefas,
    int ItensDeChecklist, int DiasSemTrabalho)
{
    public int Total => Contatos + Membros + Projetos + Tarefas
                      + ItensDeChecklist + DiasSemTrabalho;

    public bool Vazio => Total == 0;
}

/// <summary>
/// Traz para o escritório do servidor o que estava no banco de antes do login.
///
/// O banco antigo numerava as linhas com 1, 2, 3 — o que só funciona numa
/// máquina. No servidor, cada linha precisa de um identificador que nenhuma
/// outra máquina vá repetir. A importação, então, não é uma cópia: é uma
/// tradução, e o mapa de "número antigo → identificador novo" é o miolo dela.
///
/// O arquivo antigo nunca é alterado. A leitura acontece sobre uma cópia
/// descartável, porque atualizar o formato do arquivo para conseguir lê-lo
/// seria mexer no único registro que a pessoa ainda tem se algo der errado.
/// </summary>
public static class Importacao
{
    public static bool ExisteBancoAntigo() => File.Exists(Banco.CaminhoAntigo());

    /// <summary>Marca deixada no escritório para a importação não acontecer duas vezes.</summary>
    public const string ChaveDeControle = "importado.banco.antigo";

    /// <summary>
    /// Só importa para escritório recém-criado e ainda vazio. Num escritório
    /// em uso, misturar dois cadastros faria estrago silencioso.
    /// </summary>
    public static bool PodeImportar(Banco espelho)
    {
        if (!ExisteBancoAntigo()) return false;

        using var con = espelho.Abrir();

        if (LerConfig(con, ChaveDeControle) is { Length: > 0 })
            return false;

        return Contar(con, "projeto") == 0
            && Contar(con, "contato") == 0
            && Contar(con, "tarefa") == 0;
    }

    public static ResumoImportacao Importar(Banco espelho)
    {
        var copia = Path.Combine(Path.GetTempPath(),
                                 $"gea-antigo-{Guid.NewGuid():N}.db");
        File.Copy(Banco.CaminhoAntigo(), copia, overwrite: true);

        try
        {
            // A cópia é levada ao último formato antigo antes de ser lida: o
            // arquivo pode ter parado numa versão intermediária.
            var antigo = new Banco(copia);
            Esquema.Garantir(antigo);

            using var velho = antigo.Abrir();
            using var novo = espelho.Abrir();
            using var tx = novo.BeginTransaction();

            var contatos = new Dictionary<long, Guid>();
            var membros = new Dictionary<long, Guid>();
            var projetos = new Dictionary<long, Guid>();
            var colunas = new Dictionary<long, Guid>();
            var tarefas = new Dictionary<long, Guid>();

            var r = new ResumoImportacao(
                Contatos: Contatos(velho, novo, tx, contatos),
                Membros: Membros(velho, novo, tx, membros),
                Projetos: Projetos(velho, novo, tx, projetos, contatos),
                Tarefas: 0, ItensDeChecklist: 0, DiasSemTrabalho: 0);

            Colunas(velho, novo, tx, colunas);

            r = r with
            {
                Tarefas = Tarefas(velho, novo, tx, tarefas, projetos, membros, colunas),
                ItensDeChecklist = Checklist(velho, novo, tx, tarefas),
                DiasSemTrabalho = Dias(velho, novo, tx)
            };

            Preferencias(velho, novo, tx);
            GravarConfig(novo, tx, ChaveDeControle, DateTime.Now.ToString("s"));

            tx.Commit();
            return r;
        }
        finally
        {
            try { File.Delete(copia); } catch { /* é temporário; some sozinho */ }
        }
    }

    // ------------------------------------------------------------------ tabelas

    private static int Contatos(SqliteConnection velho, SqliteConnection novo,
                                SqliteTransaction tx, Dictionary<long, Guid> mapa)
    {
        const string colunas = """
            nome, tipo, papel, documento, email, telefone, cep, logradouro,
            numero, complemento, bairro, cidade, uf, observacoes, criado_em
            """;

        return Copiar(velho, novo, tx, "contato", colunas, mapa);
    }

    /// <summary>
    /// Ao criar o escritório, o servidor já cadastra quem criou como
    /// integrante. Se essa mesma pessoa também está no banco antigo — e está,
    /// é o mesmo escritório —, copiar às cegas a deixaria duas vezes na
    /// equipe, e as tarefas antigas apontariam para a duplicata. Integrante
    /// com o mesmo nome, então, aproveita o que já existe: mantém o
    /// identificador e a ligação com a conta, e recebe os dados do cadastro
    /// antigo, que são mais completos.
    /// </summary>
    private static int Membros(SqliteConnection velho, SqliteConnection novo,
                               SqliteTransaction tx, Dictionary<long, Guid> mapa)
    {
        // usuario_id não existe no banco antigo: ninguém tinha conta ainda.
        string[] campos =
        [
            "nome", "cargo", "iniciais", "email", "telefone", "documento", "cep",
            "logradouro", "numero", "complemento", "bairro", "cidade", "uf",
            "observacoes", "ativo", "criado_em"
        ];

        var existentes = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        foreach (var linha in Ler(novo, "SELECT id, nome FROM membro;", tx))
            existentes[((string)linha[1]!).Trim()] = Guid.Parse((string)linha[0]!);

        var lidos = Ler(velho, $"SELECT id, {string.Join(", ", campos)} FROM membro ORDER BY id;");

        foreach (var linha in lidos)
        {
            var valores = campos.Select((_, i) => ($"$c{i}", linha[i + 1])).ToArray();
            var nome = ((string)(linha[1] ?? "")).Trim();

            if (existentes.TryGetValue(nome, out var jaExiste))
            {
                mapa[(long)linha[0]!] = jaExiste;

                var atribuicoes = string.Join(", ", campos.Select((c, i) => $"{c} = $c{i}"));
                Executar(novo, tx,
                    $"UPDATE membro SET {atribuicoes} WHERE id = $id;",
                    [.. valores, ("$id", jaExiste)]);

                continue;
            }

            var id = Guid.NewGuid();
            mapa[(long)linha[0]!] = id;
            existentes[nome] = id;

            var marcas = campos.Select((_, i) => $"$c{i}");
            Executar(novo, tx,
                $"INSERT INTO membro (id, {string.Join(", ", campos)}) " +
                $"VALUES ($id, {string.Join(", ", marcas)});",
                [("$id", (object?)id), .. valores]);
        }

        return lidos.Count;
    }

    private static int Projetos(SqliteConnection velho, SqliteConnection novo,
                                SqliteTransaction tx, Dictionary<long, Guid> mapa,
                                Dictionary<long, Guid> contatos)
    {
        var lidos = Ler(velho, """
            SELECT id, nome, codigo, cliente, contato_id, situacao, inicio, entrega, criado_em
              FROM projeto ORDER BY id;
            """);

        foreach (var linha in lidos)
        {
            var id = Guid.NewGuid();
            mapa[(long)linha[0]!] = id;

            Executar(novo, tx, """
                INSERT INTO projeto (id, nome, codigo, cliente, contato_id, situacao,
                                     inicio, entrega, criado_em)
                VALUES ($id, $nome, $codigo, $cliente, $contato, $situacao,
                        $inicio, $entrega, $criado);
                """,
                ("$id", id),
                ("$nome", linha[1] ?? ""),
                ("$codigo", linha[2] ?? ""),
                ("$cliente", linha[3] ?? ""),
                ("$contato", Traduzir(linha[4], contatos)),
                ("$situacao", linha[5] ?? 0L),
                ("$inicio", linha[6]),
                ("$entrega", linha[7]),
                ("$criado", linha[8] ?? ""));
        }

        return lidos.Count;
    }

    /// <summary>
    /// As colunas do quadro não são copiadas: o escritório já nasce com as
    /// três padrão, criadas pelo servidor. Coluna antiga com o mesmo nome
    /// aproveita a que existe; só as diferentes são criadas.
    /// </summary>
    private static void Colunas(SqliteConnection velho, SqliteConnection novo,
                                SqliteTransaction tx, Dictionary<long, Guid> mapa)
    {
        var existentes = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        foreach (var linha in Ler(novo, "SELECT id, nome FROM coluna;", tx))
            existentes[(string)linha[1]!] = Guid.Parse((string)linha[0]!);

        var maiorOrdem = Ler(novo, "SELECT COALESCE(MAX(ordem), -1) FROM coluna;", tx)
            is [[var m]] ? Convert.ToInt64(m) : -1L;

        foreach (var linha in Ler(velho, "SELECT id, nome, ordem, conclui FROM coluna ORDER BY ordem;"))
        {
            var nome = (string)(linha[1] ?? "");

            if (existentes.TryGetValue(nome, out var jaExiste))
            {
                mapa[(long)linha[0]!] = jaExiste;
                continue;
            }

            var id = Guid.NewGuid();
            mapa[(long)linha[0]!] = id;
            maiorOrdem++;

            Executar(novo, tx, """
                INSERT INTO coluna (id, nome, ordem, conclui)
                VALUES ($id, $nome, $ordem, $conclui);
                """,
                ("$id", id), ("$nome", nome),
                ("$ordem", maiorOrdem), ("$conclui", linha[3] ?? 0L));

            existentes[nome] = id;
        }
    }

    private static int Tarefas(SqliteConnection velho, SqliteConnection novo,
                               SqliteTransaction tx, Dictionary<long, Guid> mapa,
                               Dictionary<long, Guid> projetos,
                               Dictionary<long, Guid> membros,
                               Dictionary<long, Guid> colunas)
    {
        var lidas = Ler(velho, """
            SELECT id, titulo, descricao, projeto_id, membro_id, coluna_id, prioridade,
                   prazo, inicio, duracao_dias, depende_de, folga_dias, ordem,
                   criada_em, concluida_em
              FROM tarefa ORDER BY id;
            """);

        // Duas voltas: uma tarefa pode depender de outra criada depois dela.
        foreach (var linha in lidas)
            mapa[(long)linha[0]!] = Guid.NewGuid();

        foreach (var linha in lidas)
        {
            Executar(novo, tx, """
                INSERT INTO tarefa (id, titulo, descricao, projeto_id, membro_id, coluna_id,
                                    prioridade, prazo, inicio, duracao_dias, depende_de,
                                    folga_dias, ordem, criada_em, concluida_em)
                VALUES ($id, $titulo, $descricao, $projeto, $membro, $coluna,
                        $prioridade, $prazo, $inicio, $duracao, $depende,
                        $folga, $ordem, $criada, $concluida);
                """,
                ("$id", mapa[(long)linha[0]!]),
                ("$titulo", linha[1] ?? ""),
                ("$descricao", linha[2] ?? ""),
                ("$projeto", Traduzir(linha[3], projetos)),
                ("$membro", Traduzir(linha[4], membros)),
                ("$coluna", Traduzir(linha[5], colunas) ?? (object)""),
                ("$prioridade", linha[6] ?? 1L),
                ("$prazo", linha[7]),
                ("$inicio", linha[8]),
                ("$duracao", linha[9] ?? 1L),
                ("$depende", Traduzir(linha[10], mapa)),
                ("$folga", linha[11] ?? 0L),
                ("$ordem", linha[12] ?? 0L),
                ("$criada", linha[13] ?? ""),
                ("$concluida", linha[14]));
        }

        return lidas.Count;
    }

    private static int Checklist(SqliteConnection velho, SqliteConnection novo,
                                 SqliteTransaction tx, Dictionary<long, Guid> tarefas)
    {
        var lidos = Ler(velho, """
            SELECT tarefa_id, texto, feito, ordem FROM checklist_item ORDER BY tarefa_id, ordem;
            """);

        var contados = 0;
        foreach (var linha in lidos)
        {
            // Item órfão não tem para onde ir; entrar sem tarefa seria lixo.
            if (Traduzir(linha[0], tarefas) is not { } tarefa) continue;

            Executar(novo, tx, """
                INSERT INTO checklist_item (id, tarefa_id, texto, feito, ordem)
                VALUES ($id, $tarefa, $texto, $feito, $ordem);
                """,
                ("$id", Guid.NewGuid()), ("$tarefa", tarefa),
                ("$texto", linha[1] ?? ""), ("$feito", linha[2] ?? 0L),
                ("$ordem", linha[3] ?? 0L));

            contados++;
        }

        return contados;
    }

    private static int Dias(SqliteConnection velho, SqliteConnection novo,
                            SqliteTransaction tx)
    {
        var lidos = Ler(velho, "SELECT data, motivo FROM dia_sem_trabalho ORDER BY data;");

        foreach (var linha in lidos)
            Executar(novo, tx, """
                INSERT OR IGNORE INTO dia_sem_trabalho (id, data, motivo)
                VALUES ($id, $data, $motivo);
                """,
                ("$id", Guid.NewGuid()), ("$data", linha[0] ?? ""), ("$motivo", linha[1] ?? ""));

        return lidos.Count;
    }

    /// <summary>
    /// Preferências guardadas antes do login. O nome do escritório e o de quem
    /// usa ficam de fora: agora quem responde isso é o servidor.
    /// </summary>
    private static void Preferencias(SqliteConnection velho, SqliteConnection novo,
                                     SqliteTransaction tx)
    {
        foreach (var linha in Ler(velho, "SELECT chave, valor FROM config;"))
        {
            var chave = (string)(linha[0] ?? "");
            if (chave.StartsWith("escritorio.") || chave.StartsWith("usuario.")) continue;

            GravarConfig(novo, tx, chave, (string)(linha[1] ?? ""));
        }
    }

    // ------------------------------------------------------------------ apoio

    /// <summary>
    /// Copia uma tabela inteira gerando identificador novo para cada linha.
    /// As colunas listadas precisam existir com o mesmo nome nos dois bancos —
    /// é o caso de contato e membro, que nasceram iguais dos dois lados.
    /// </summary>
    private static int Copiar(SqliteConnection velho, SqliteConnection novo,
                              SqliteTransaction tx, string tabela, string colunas,
                              Dictionary<long, Guid> mapa)
    {
        var nomes = colunas.Split(',', StringSplitOptions.TrimEntries
                                      | StringSplitOptions.RemoveEmptyEntries)
                           .Select(n => n.Trim())
                           .ToArray();

        var lidas = Ler(velho, $"SELECT id, {string.Join(", ", nomes)} FROM {tabela} ORDER BY id;");

        foreach (var linha in lidas)
        {
            var id = Guid.NewGuid();
            mapa[(long)linha[0]!] = id;

            var marcas = nomes.Select((_, i) => $"$c{i}");
            var argumentos = new List<(string, object?)> { ("$id", id) };
            for (var i = 0; i < nomes.Length; i++)
                argumentos.Add(($"$c{i}", linha[i + 1]));

            Executar(novo, tx,
                $"INSERT INTO {tabela} (id, {string.Join(", ", nomes)}) " +
                $"VALUES ($id, {string.Join(", ", marcas)});",
                [.. argumentos]);
        }

        return lidas.Count;
    }

    private static Guid? Traduzir(object? numeroAntigo, Dictionary<long, Guid> mapa) =>
        numeroAntigo is long n && mapa.TryGetValue(n, out var id) ? id : null;

    private static List<object?[]> Ler(SqliteConnection con, string sql,
                                       SqliteTransaction? tx = null)
    {
        using var cmd = con.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = tx;

        var linhas = new List<object?[]>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var linha = new object?[r.FieldCount];
            for (var i = 0; i < r.FieldCount; i++)
                linha[i] = r.IsDBNull(i) ? null : r.GetValue(i);
            linhas.Add(linha);
        }

        return linhas;
    }

    private static void Executar(SqliteConnection con, SqliteTransaction tx, string sql,
                                 params (string Nome, object? Valor)[] argumentos)
    {
        using var cmd = con.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;

        foreach (var (nome, valor) in argumentos)
            cmd.Parameters.AddWithValue(nome, valor ?? DBNull.Value);

        cmd.ExecuteNonQuery();
    }

    private static long Contar(SqliteConnection con, string tabela)
    {
        using var cmd = con.CreateCommand();
        cmd.CommandText = $"SELECT COUNT(*) FROM {tabela};";
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    private static string? LerConfig(SqliteConnection con, string chave)
    {
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT valor FROM config WHERE chave = $c;";
        cmd.Parameters.AddWithValue("$c", chave);
        return cmd.ExecuteScalar() as string;
    }

    private static void GravarConfig(SqliteConnection con, SqliteTransaction tx,
                                     string chave, string valor) =>
        Executar(con, tx, """
            INSERT INTO config (id, chave, valor) VALUES ($id, $c, $v)
            ON CONFLICT(chave) DO UPDATE SET valor = excluded.valor;
            """,
            ("$id", Guid.NewGuid()), ("$c", chave), ("$v", valor));
}
