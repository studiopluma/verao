namespace Verao.Data;

/// <summary>
/// Os pedidos de correção de horário. Quem não é administrador não muda dia, início
/// e fim de uma hora (servidor/46), mas pode PEDIR a correção: o horário que digitou
/// vira uma solicitação, e um administrador aprova ou recusa. A hora original fica
/// como estava até a aprovação.
///
/// A decisão do administrador é feita por aqui, e não por uma função do servidor: o
/// aplicativo dele grava o novo horário na hora (ele pode: o gatilho do 46 deixa
/// administrador passar) e marca o pedido. Duas gravações; se só uma chegar, o pedido
/// continua pendente e aprovar de novo dá no mesmo, porque aplicar duas vezes o mesmo
/// horário não estraga nada.
/// </summary>
public sealed partial class Repositorio
{
    public const string SolicitacaoPendente = "pendente";
    public const string SolicitacaoAprovada = "aprovada";
    public const string SolicitacaoRecusada = "recusada";

    /// <summary>Um pedido com o suficiente da hora para a tela mostrá-lo sem outra consulta.</summary>
    public sealed record SolicitacaoNaLista(
        Guid Id, Guid RegistroId, Guid? SolicitanteId,
        DateTime InicioAnterior, DateTime? FimAnterior,
        DateTime NovoInicio, DateTime? NovoFim,
        string Motivo, string Situacao,
        Guid? DecididoPor, DateTime? DecididoEm, DateTime CriadoEm,
        string TarefaTitulo, string ProjetoCodigo)
    {
        public bool Pendente => Situacao == SolicitacaoPendente;
    }

    /// <summary>Quanto tempo um pedido já decidido continua na lista: o histórico não é eterno.</summary>
    private static readonly TimeSpan HistoricoDeSolicitacoes = TimeSpan.FromDays(45);

    /// <summary>
    /// O administrador enxerga as do escritório; os demais, só as próprias (o servidor
    /// já entrega só as próprias, mas o espelho de uma máquina que trocou de conta
    /// pode ter outras: o filtro aqui é o cinto). Pendentes primeiro; as decididas há
    /// mais de 45 dias saem da lista. Pedido de hora que foi excluída não aparece: o
    /// servidor apaga junto (on delete cascade) e o aviso de remoção do sincronismo leva
    /// isso ao espelho; apagar daqui geraria um DELETE que ninguém tem permissão de fazer.
    /// </summary>
    public List<SolicitacaoNaLista> ListarSolicitacoes(Guid usuarioId, bool administrador)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT s.id, s.registro_id, s.solicitante_id,
                   s.inicio_anterior, s.fim_anterior, s.novo_inicio, s.novo_fim,
                   s.motivo, s.situacao, s.decidido_por, s.decidido_em, s.criado_em,
                   COALESCE(t.titulo, ''), COALESCE(p.codigo, '')
              FROM solicitacao_tempo s
              JOIN registro_tempo r ON r.id = s.registro_id
              LEFT JOIN tarefa  t ON t.id = r.tarefa_id
              LEFT JOIN projeto p ON p.id = t.projeto_id
             WHERE ($todas = 1 OR s.solicitante_id = $eu);
            """;
        cmd.Parameters.AddWithValue("$todas", administrador ? 1 : 0);
        cmd.Parameters.AddWithValue("$eu", usuarioId.ToString());

        var corte = DateTime.Now - HistoricoDeSolicitacoes;
        var lista = new List<SolicitacaoNaLista>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var s = new SolicitacaoNaLista(
                Guid.Parse(r.GetString(0)), Guid.Parse(r.GetString(1)),
                LerIdOuNulo(r, 2),
                LerDataHora(r, 3), LerDataHoraOuNulo(r, 4),
                LerDataHora(r, 5), LerDataHoraOuNulo(r, 6),
                r.GetString(7), r.GetString(8),
                LerIdOuNulo(r, 9), LerDataHoraOuNulo(r, 10), LerDataHora(r, 11),
                r.GetString(12), r.GetString(13));

            if (!s.Pendente && (s.DecididoEm ?? s.CriadoEm) < corte) continue;
            lista.Add(s);
        }

        return lista
            .OrderByDescending(s => s.Pendente)
            .ThenByDescending(s => s.DecididoEm ?? s.CriadoEm)
            .ToList();
    }

    private static Guid? LerIdOuNulo(Microsoft.Data.Sqlite.SqliteDataReader r, int coluna)
        => r.IsDBNull(coluna) || r.GetString(coluna).Length == 0 ? null : Guid.Parse(r.GetString(coluna));

    /// <summary>Quantos pedidos esperam decisão: é o que o aviso do administrador conta.</summary>
    public int ContarSolicitacoesPendentes()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*) FROM solicitacao_tempo s
             WHERE s.situacao = 'pendente'
               AND EXISTS (SELECT 1 FROM registro_tempo r WHERE r.id = s.registro_id);
            """;
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    /// <summary>As horas desta pessoa que já têm um pedido esperando: a lista marca "correção pedida".</summary>
    public HashSet<Guid> RegistrosComPedidoPendente(Guid solicitanteId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT registro_id FROM solicitacao_tempo WHERE situacao = 'pendente' AND solicitante_id = $eu;";
        cmd.Parameters.AddWithValue("$eu", solicitanteId.ToString());

        var ids = new HashSet<Guid>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) ids.Add(Guid.Parse(r.GetString(0)));
        return ids;
    }

    /// <summary>
    /// Pede a correção do horário de uma hora. Guarda também o horário que a hora tem
    /// agora, para a tela do administrador mostrar "de ... para ..." mesmo que a hora
    /// mude depois. Se já há um pedido PENDENTE desta pessoa para a mesma hora, ele é
    /// reescrito em vez de empilhar um segundo: quem corrige o próprio pedido não
    /// deixa dois para o administrador decidir.
    /// </summary>
    /// <param name="novoFim">Nulo quando o cronômetro ainda corre: só o início é corrigido.</param>
    public Guid? PedirCorrecaoDeHorario(Guid registroId, Guid solicitanteId,
                                        DateTime novoInicio, DateTime? novoFim, string motivo)
    {
        using var con = _banco.Abrir();

        DateTime inicioAtual;
        DateTime? fimAtual;
        using (var ler = con.CreateCommand())
        {
            ler.CommandText = "SELECT inicio, fim FROM registro_tempo WHERE id = $id;";
            ler.Parameters.AddWithValue("$id", registroId.ToString());
            using var r = ler.ExecuteReader();
            if (!r.Read()) return null;
            inicioAtual = LerDataHora(r, 0);
            fimAtual = LerDataHoraOuNulo(r, 1);
        }

        using var tx = con.BeginTransaction();

        Guid? existente = null;
        using (var achar = con.CreateCommand())
        {
            achar.Transaction = tx;
            achar.CommandText = """
                SELECT id FROM solicitacao_tempo
                 WHERE registro_id = $reg AND solicitante_id = $eu AND situacao = 'pendente';
                """;
            achar.Parameters.AddWithValue("$reg", registroId.ToString());
            achar.Parameters.AddWithValue("$eu", solicitanteId.ToString());
            if (achar.ExecuteScalar() is string achado) existente = Guid.Parse(achado);
        }

        using var cmd = con.CreateCommand();
        cmd.Transaction = tx;
        var id = existente ?? Guid.NewGuid();
        if (existente is null)
        {
            cmd.CommandText = """
                INSERT INTO solicitacao_tempo
                    (id, registro_id, solicitante_id, inicio_anterior, fim_anterior,
                     novo_inicio, novo_fim, motivo, situacao, criado_em)
                VALUES ($id, $reg, $eu, $ia, $fa, $ni, $nf, $motivo, 'pendente', $criado);
                """;
            cmd.Parameters.AddWithValue("$criado", DateTime.Now.ToString("o"));
        }
        else
        {
            cmd.CommandText = """
                UPDATE solicitacao_tempo
                   SET inicio_anterior = $ia, fim_anterior = $fa,
                       novo_inicio = $ni, novo_fim = $nf, motivo = $motivo
                 WHERE id = $id;
                """;
        }
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$reg", registroId.ToString());
        cmd.Parameters.AddWithValue("$eu", solicitanteId.ToString());
        cmd.Parameters.AddWithValue("$ia", inicioAtual.ToString("o"));
        cmd.Parameters.AddWithValue("$fa", (object?)fimAtual?.ToString("o") ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$ni", novoInicio.ToString("o"));
        cmd.Parameters.AddWithValue("$nf", (object?)novoFim?.ToString("o") ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$motivo", motivo.Trim());
        cmd.ExecuteNonQuery();

        tx.Commit();
        return id;
    }

    /// <summary>
    /// Aprova: grava o horário pedido na hora e marca o pedido. Devolve a mensagem do
    /// que impediu (a hora foi excluída, já foi decidido, o horário não cabe mais),
    /// ou nulo quando deu certo. Nada é gravado quando devolve mensagem.
    ///
    /// Se o cronômetro ainda corria quando a pessoa pediu, só o início muda; se a
    /// hora foi parada nesse meio tempo, o fim que ela tem agora fica, e o novo
    /// início precisa caber antes dele.
    /// </summary>
    public string? AprovarSolicitacao(Guid id, Guid decididoPor)
    {
        using var con = _banco.Abrir();
        using var tx = con.BeginTransaction();

        Guid registroId;
        DateTime novoInicio;
        DateTime? novoFim;
        using (var ler = con.CreateCommand())
        {
            ler.Transaction = tx;
            ler.CommandText = "SELECT registro_id, novo_inicio, novo_fim, situacao FROM solicitacao_tempo WHERE id = $id;";
            ler.Parameters.AddWithValue("$id", id.ToString());
            using var r = ler.ExecuteReader();
            if (!r.Read()) return "Este pedido não existe mais.";
            if (r.GetString(3) != SolicitacaoPendente) return "Este pedido já foi decidido.";
            registroId = Guid.Parse(r.GetString(0));
            novoInicio = LerDataHora(r, 1);
            novoFim = LerDataHoraOuNulo(r, 2);
        }

        DateTime? fimAtual;
        using (var ler = con.CreateCommand())
        {
            ler.Transaction = tx;
            ler.CommandText = "SELECT fim FROM registro_tempo WHERE id = $id;";
            ler.Parameters.AddWithValue("$id", registroId.ToString());
            using var r = ler.ExecuteReader();
            if (!r.Read()) return "A hora deste pedido foi excluída. Recuse o pedido.";
            fimAtual = LerDataHoraOuNulo(r, 0);
        }

        // Ainda correndo: só o início. Já fechada: o fim pedido, ou o que ela tem.
        DateTime? fimFinal = fimAtual is null ? null : (novoFim ?? fimAtual);
        if (fimFinal is { } f && f < novoInicio)
            return "O horário pedido não cabe mais nesta hora (o início ficaria depois do fim).";
        if (fimFinal is null && novoInicio > DateTime.Now)
            return "O início pedido está no futuro e o cronômetro ainda corre.";

        using (var gravar = con.CreateCommand())
        {
            gravar.Transaction = tx;
            gravar.CommandText = "UPDATE registro_tempo SET inicio = $inicio, fim = $fim WHERE id = $id;";
            gravar.Parameters.AddWithValue("$id", registroId.ToString());
            gravar.Parameters.AddWithValue("$inicio", novoInicio.ToString("o"));
            gravar.Parameters.AddWithValue("$fim", (object?)fimFinal?.ToString("o") ?? DBNull.Value);
            gravar.ExecuteNonQuery();
        }

        MarcarDecisao(con, tx, id, SolicitacaoAprovada, decididoPor);
        tx.Commit();
        return null;
    }

    /// <summary>Recusa: a hora fica como estava. Devolve a mensagem do que impediu, ou nulo.</summary>
    public string? RecusarSolicitacao(Guid id, Guid decididoPor)
    {
        using var con = _banco.Abrir();
        using var tx = con.BeginTransaction();

        using (var ler = con.CreateCommand())
        {
            ler.Transaction = tx;
            ler.CommandText = "SELECT situacao FROM solicitacao_tempo WHERE id = $id;";
            ler.Parameters.AddWithValue("$id", id.ToString());
            if (ler.ExecuteScalar() is not string situacao) return "Este pedido não existe mais.";
            if (situacao != SolicitacaoPendente) return "Este pedido já foi decidido.";
        }

        MarcarDecisao(con, tx, id, SolicitacaoRecusada, decididoPor);
        tx.Commit();
        return null;
    }

    private static void MarcarDecisao(Microsoft.Data.Sqlite.SqliteConnection con,
                                      Microsoft.Data.Sqlite.SqliteTransaction tx,
                                      Guid id, string situacao, Guid decididoPor)
    {
        using var cmd = con.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            UPDATE solicitacao_tempo
               SET situacao = $situacao, decidido_por = $por, decidido_em = $em
             WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$situacao", situacao);
        cmd.Parameters.AddWithValue("$por", decididoPor.ToString());
        cmd.Parameters.AddWithValue("$em", DateTime.Now.ToString("o"));
        cmd.ExecuteNonQuery();
    }
}
