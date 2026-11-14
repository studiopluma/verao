using Verao.Core.Modelos;
using Microsoft.Data.Sqlite;

namespace Verao.Data;

/// <summary>
/// Horas trabalhadas. Fica em arquivo próprio porque o repositório principal já
/// é grande, não porque seja outra coisa: é a mesma classe, o mesmo banco.
///
/// Nada aqui grava duração. Ela é a diferença entre início e fim, e quem soma
/// é a tela — pela mesma razão que o prazo da tarefa não é guardado.
/// </summary>
public sealed partial class Repositorio
{
    /// <summary>Um registro junto com o que a lista precisa mostrar.</summary>
    public sealed record RegistroNaLista(
        RegistroTempo Registro,
        string TarefaTitulo,
        Guid? ProjetoId,
        string ProjetoNome,
        string ProjetoCodigo);

    private const string SelecaoTempo = """
        SELECT  r.id, r.tarefa_id, r.usuario_id, r.inicio, r.fim, r.descricao, r.criado_em, r.presencial,
                COALESCE(t.titulo, ''), t.projeto_id,
                COALESCE(p.nome, ''), COALESCE(p.codigo, '')
        FROM registro_tempo r
        LEFT JOIN tarefa  t ON t.id = r.tarefa_id
        LEFT JOIN projeto p ON p.id = t.projeto_id
        """;

    private static RegistroNaLista LerRegistro(SqliteDataReader r) => new(
        new RegistroTempo
        {
            Id = Guid.Parse(r.GetString(0)),
            // Vazio é hora sem tarefa: a tarefa concluída foi apagada e as
            // horas ficaram (servidor/36_horas_sobrevivem_tarefa_concluida.sql).
            TarefaId = r.IsDBNull(1) || r.GetString(1).Length == 0
                ? Guid.Empty : Guid.Parse(r.GetString(1)),
            UsuarioId = r.IsDBNull(2) || r.GetString(2).Length == 0
                ? Guid.Empty : Guid.Parse(r.GetString(2)),
            Inicio = LerDataHora(r, 3),
            Fim = LerDataHoraOuNulo(r, 4),
            Descricao = r.GetString(5),
            CriadoEm = LerDataHora(r, 6),
            Presencial = !r.IsDBNull(7) && r.GetInt32(7) == 1
        },
        r.GetString(8),
        r.IsDBNull(9) ? null : Guid.Parse(r.GetString(9)),
        r.GetString(10),
        r.GetString(11));

    /// <summary>
    /// Registros que começaram dentro do período, do mais recente para o mais
    /// antigo. O corte é pelo início: um intervalo que atravessa a meia-noite
    /// pertence ao dia em que a pessoa sentou para trabalhar.
    ///
    /// O período é conferido aqui, no C#, e não no SQL. A mesma hora chega
    /// escrita de duas formas: o que esta máquina gravou tem o fuso daqui
    /// ("-03:00") e o que voltou do servidor vem em UTC ("+00:00"). Comparadas
    /// como texto, 09h daqui parece anterior a 12h de lá, que é o mesmo
    /// instante — e o registro cairia no dia errado. O SQL só faz o recorte
    /// grosso, com um dia de folga de cada lado para nenhum fuso ficar de fora.
    /// </summary>
    public List<RegistroNaLista> ListarTempo(
        DateOnly de, DateOnly ate,
        Guid? projetoId = null, Guid? tarefaId = null, Guid? usuarioId = null)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = $"""
            {SelecaoTempo}
            WHERE r.inicio >= $de AND r.inicio < $ate
              AND ($projeto IS NULL OR t.projeto_id = $projeto)
              AND ($tarefa  IS NULL OR r.tarefa_id  = $tarefa)
              AND ($usuario IS NULL OR r.usuario_id = $usuario);
            """;
        cmd.Parameters.AddWithValue("$de", de.AddDays(-1).ToString(Iso));
        cmd.Parameters.AddWithValue("$ate", ate.AddDays(2).ToString(Iso));
        cmd.Parameters.AddWithValue("$projeto", (object?)projetoId?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$tarefa", (object?)tarefaId?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$usuario", (object?)usuarioId?.ToString() ?? DBNull.Value);

        var lista = new List<RegistroNaLista>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) lista.Add(LerRegistro(r));

        return lista
            .Where(x => DateOnly.FromDateTime(x.Registro.Inicio) >= de
                     && DateOnly.FromDateTime(x.Registro.Inicio) <= ate)
            .OrderByDescending(x => x.Registro.Inicio)
            .ThenBy(x => x.Registro.Id)
            .ToList();
    }

    /// <summary>
    /// O cronômetro que ficou correndo. É o que a tela procura ao abrir: se o
    /// aplicativo fechou ontem com um registro em aberto, ele reaparece aqui em
    /// vez de virar hora perdida.
    /// </summary>
    public RegistroNaLista? ObterTempoAberto(Guid usuarioId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = $"""
            {SelecaoTempo}
            WHERE r.fim IS NULL AND r.usuario_id = $usuario;
            """;
        cmd.Parameters.AddWithValue("$usuario", usuarioId.ToString());

        var abertos = new List<RegistroNaLista>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) abertos.Add(LerRegistro(r));

        // O mais recente decide, e "mais recente" é depois de converter — pelo
        // mesmo motivo que o período é conferido aqui e não no SQL.
        return abertos.OrderByDescending(x => x.Registro.Inicio).FirstOrDefault();
    }

    /// <summary>
    /// Quantas horas estão penduradas nestas tarefas. Serve para avisar antes
    /// de apagar: no servidor o registro de hora depende da tarefa e some junto
    /// com ela (servidor/12_tempo.sql, "on delete cascade") — de todas as
    /// pessoas, não só de quem está apagando.
    ///
    /// Quem ainda está com o cronômetro correndo conta até agora.
    ///
    /// Só entram as tarefas que NÃO estão concluídas: as horas de uma tarefa
    /// concluída sobrevivem à exclusão (servidor/36), então não há o que
    /// avisar sobre elas.
    /// </summary>
    public (int Registros, int Pessoas, TimeSpan Total) TempoDasTarefas(IEnumerable<Guid> tarefaIds)
    {
        var registros = 0;
        var pessoas = new HashSet<Guid>();
        var total = TimeSpan.Zero;

        using var con = _banco.Abrir();
        foreach (var id in tarefaIds)
        {
            using var cmd = con.CreateCommand();
            cmd.CommandText = """
                SELECT r.usuario_id, r.inicio, r.fim
                  FROM registro_tempo r
                  JOIN tarefa t ON t.id = r.tarefa_id
                 WHERE r.tarefa_id = $t AND t.concluida_em IS NULL;
                """;
            cmd.Parameters.AddWithValue("$t", id.ToString());

            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                registros++;
                if (!r.IsDBNull(0) && Guid.TryParse(r.GetString(0), out var u)) pessoas.Add(u);

                var inicio = LerDataHora(r, 1);
                var fim = LerDataHoraOuNulo(r, 2) ?? DateTime.Now;
                if (fim > inicio) total += fim - inicio;
            }
        }

        return (registros, pessoas.Count, total);
    }

    /// <summary>Quem está com o cronômetro correndo, e em quê.</summary>
    public sealed record QuemTrabalha(string Nome, string Iniciais, string Tarefa, string UsuarioId = "");

    /// <summary>
    /// As pessoas do escritório que estão trabalhando agora.
    ///
    /// É o que o céu voa: uma andorinha por pessoa. Sai do espelho local, e
    /// não do servidor — o espelho já tem os registros de todo o escritório, e
    /// uma consulta de rede por causa de um indicador ambiente seria caro pelo
    /// motivo errado. O número atrasa o tanto que o sincronismo atrasa, que é o
    /// certo: a revoada mostra o escritório, não o instante.
    ///
    /// O nome vem de <c>membro.usuario_id</c>, que só existe no espelho. No
    /// banco de antes do servidor a coluna não está lá, e aí a revoada voa
    /// anônima em vez de o aplicativo quebrar.
    /// </summary>
    public List<QuemTrabalha> ListarTrabalhando()
    {
        using var con = _banco.Abrir();

        var temVinculo = false;
        using (var conf = con.CreateCommand())
        {
            conf.CommandText = "PRAGMA table_info(membro);";
            using var linhas = conf.ExecuteReader();
            while (linhas.Read())
                if (string.Equals(linhas.GetString(1), "usuario_id", StringComparison.OrdinalIgnoreCase))
                    temVinculo = true;
        }

        using var cmd = con.CreateCommand();
        cmd.CommandText = temVinculo
            ? """
              SELECT DISTINCT r.usuario_id,
                     COALESCE(m.nome, ''), COALESCE(m.iniciais, ''), COALESCE(t.titulo, '')
              FROM registro_tempo r
              LEFT JOIN membro m ON m.usuario_id = r.usuario_id
              LEFT JOIN tarefa t ON t.id = r.tarefa_id
              WHERE r.fim IS NULL;
              """
            : """
              SELECT DISTINCT r.usuario_id, '', '', COALESCE(t.titulo, '')
              FROM registro_tempo r
              LEFT JOIN tarefa t ON t.id = r.tarefa_id
              WHERE r.fim IS NULL;
              """;

        var gente = new List<QuemTrabalha>();
        using var r2 = cmd.ExecuteReader();
        while (r2.Read())
        {
            var nome = r2.GetString(1);
            if (nome.Length == 0) nome = "Alguém do escritório";
            var iniciais = r2.GetString(2);
            if (iniciais.Length == 0) iniciais = Iniciar(nome);
            gente.Add(new QuemTrabalha(nome, iniciais, r2.GetString(3),
                                       r2.IsDBNull(0) ? "" : r2.GetString(0)));
        }
        return gente;
    }

    /// <summary>Duas letras a partir do nome, quando o cadastro não trouxe.</summary>
    private static string Iniciar(string nome)
    {
        var partes = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return partes.Length switch
        {
            0 => "?",
            1 => partes[0][..Math.Min(2, partes[0].Length)].ToUpperInvariant(),
            _ => $"{partes[0][0]}{partes[^1][0]}".ToUpperInvariant()
        };
    }

    /// <summary>
    /// Começa a contar numa tarefa.
    ///
    /// Se já houver um cronômetro correndo para a mesma pessoa, ele é encerrado
    /// agora. O servidor só aceita um aberto por conta, e deixar dois subirem
    /// faria o segundo ser recusado em silêncio — o trabalho contado sumiria
    /// sem ninguém ver.
    /// </summary>
    public Guid IniciarTempo(Guid tarefaId, Guid usuarioId, string descricao = "", bool presencial = true)
    {
        var agora = DateTime.Now;
        var id = Guid.NewGuid();

        using var con = _banco.Abrir();
        using var tx = con.BeginTransaction();

        using (var fechar = con.CreateCommand())
        {
            fechar.Transaction = tx;
            fechar.CommandText =
                "UPDATE registro_tempo SET fim = $agora WHERE fim IS NULL AND usuario_id = $usuario;";
            fechar.Parameters.AddWithValue("$agora", agora.ToString("o"));
            fechar.Parameters.AddWithValue("$usuario", usuarioId.ToString());
            fechar.ExecuteNonQuery();
        }

        using (var cmd = con.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO registro_tempo (id, tarefa_id, usuario_id, inicio, fim, descricao, criado_em, presencial)
                VALUES ($id, $tarefa, $usuario, $inicio, NULL, $descricao, $criado, $presencial);
                """;
            cmd.Parameters.AddWithValue("$id", id.ToString());
            cmd.Parameters.AddWithValue("$tarefa", tarefaId.ToString());
            cmd.Parameters.AddWithValue("$usuario", usuarioId.ToString());
            cmd.Parameters.AddWithValue("$inicio", agora.ToString("o"));
            cmd.Parameters.AddWithValue("$descricao", descricao);
            cmd.Parameters.AddWithValue("$criado", agora.ToString("o"));
            cmd.Parameters.AddWithValue("$presencial", presencial ? 1 : 0);
            cmd.ExecuteNonQuery();
        }

        tx.Commit();
        return id;
    }

    /// <summary>
    /// Para o cronômetro. O fim vem de fora para que parar um registro achado
    /// em aberto no dia seguinte possa receber a hora que a pessoa disser.
    /// Nunca fecha antes de começar.
    ///
    /// A conferência é feita aqui, comparando instantes, e não dentro do SQL.
    /// Comparar as duas datas como texto foi o defeito que fez o botão "Parar"
    /// não parar: o registro que tinha ido ao servidor voltava escrito em UTC,
    /// e "09h daqui" parecia anterior a "12h de lá" — o mesmo instante. A
    /// gravação não encontrava nenhuma linha e não reclamava de nada.
    /// </summary>
    public void PararTempo(Guid id, DateTime? fim = null, bool paraSemana = false)
    {
        var quando = fim ?? DateTime.Now;

        using var con = _banco.Abrir();

        using (var ler = con.CreateCommand())
        {
            ler.CommandText = "SELECT inicio, fim FROM registro_tempo WHERE id = $id;";
            ler.Parameters.AddWithValue("$id", id.ToString());

            using var r = ler.ExecuteReader();
            if (!r.Read()) return;
            if (!r.IsDBNull(1)) return;                       // já parado
            if (!DateTime.TryParse(r.GetString(0), out var inicio)) return;
            if (quando < inicio) return;                      // fim antes do começo
        }

        using var cmd = con.CreateCommand();
        cmd.CommandText =
            "UPDATE registro_tempo SET fim = $fim, para_semana = $semana WHERE id = $id AND fim IS NULL;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$fim", quando.ToString("o"));
        cmd.Parameters.AddWithValue("$semana", paraSemana ? 1 : 0);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Um intervalo já trabalhado, digitado depois do fato.</summary>
    public Guid LancarTempo(Guid tarefaId, Guid usuarioId,
                            DateTime inicio, DateTime fim, string descricao = "", bool presencial = true)
    {
        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO registro_tempo (id, tarefa_id, usuario_id, inicio, fim, descricao, criado_em, presencial)
            VALUES ($id, $tarefa, $usuario, $inicio, $fim, $descricao, $criado, $presencial);
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$tarefa", tarefaId.ToString());
        cmd.Parameters.AddWithValue("$usuario", usuarioId.ToString());
        cmd.Parameters.AddWithValue("$inicio", inicio.ToString("o"));
        cmd.Parameters.AddWithValue("$fim", fim.ToString("o"));
        cmd.Parameters.AddWithValue("$descricao", descricao);
        cmd.Parameters.AddWithValue("$criado", DateTime.Now.ToString("o"));
        cmd.Parameters.AddWithValue("$presencial", presencial ? 1 : 0);
        cmd.ExecuteNonQuery();
        return id;
    }

    /// <summary>Correção de um registro já lançado.</summary>
    public void AtualizarTempo(Guid id, Guid tarefaId,
                               DateTime inicio, DateTime? fim, string descricao, bool presencial = true)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            UPDATE registro_tempo
               SET tarefa_id = $tarefa, inicio = $inicio, fim = $fim, descricao = $descricao,
                   presencial = $presencial
             WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$tarefa", tarefaId.ToString());
        cmd.Parameters.AddWithValue("$inicio", inicio.ToString("o"));
        cmd.Parameters.AddWithValue("$fim", (object?)fim?.ToString("o") ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$descricao", descricao);
        cmd.Parameters.AddWithValue("$presencial", presencial ? 1 : 0);
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// A correção que qualquer pessoa pode fazer: a tarefa, a descrição e o local
    /// (presencial ou remoto) de uma hora. Não toca no dia, no início nem no fim —
    /// esses são de administrador (servidor/46_bloqueio_lancamento_de_horas.sql). É
    /// um método à parte, e não o <see cref="AtualizarTempo"/> com os mesmos valores,
    /// para a tela de quem não é administrador NÃO TER como mexer no horário.
    /// </summary>
    public void AtualizarTarefaDescricaoELocal(Guid id, Guid tarefaId, string descricao, bool presencial)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            UPDATE registro_tempo
               SET tarefa_id = $tarefa, descricao = $descricao, presencial = $presencial
             WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$tarefa", tarefaId.ToString());
        cmd.Parameters.AddWithValue("$descricao", descricao);
        cmd.Parameters.AddWithValue("$presencial", presencial ? 1 : 0);
        cmd.ExecuteNonQuery();
    }

    public void ExcluirTempo(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "DELETE FROM registro_tempo WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }
}
