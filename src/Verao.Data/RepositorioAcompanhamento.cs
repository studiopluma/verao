using Verao.Core.Modelos;

namespace Verao.Data;

/// <summary>
/// Acompanhamento por projeto: reuniões e propostas de layout (servidor/52_acompanhamento_projeto.sql).
/// Leituras só leem; só os métodos de salvar gravam.
/// </summary>
public sealed partial class Repositorio
{
    private static string TextoDoTipo(TipoReuniao t) => t switch
    {
        TipoReuniao.Presencial => "presencial",
        TipoReuniao.Telefone => "telefone",
        _ => "video",
    };

    private static TipoReuniao TipoDoTexto(string? t) => t switch
    {
        "presencial" => TipoReuniao.Presencial,
        "telefone" => TipoReuniao.Telefone,
        _ => TipoReuniao.Video,
    };

    // ------------------------------------------------------------------ reuniões

    /// <summary>As reuniões do projeto, já numeradas (VÍDEO 1, PRESENCIAL 1, VÍDEO 2...).</summary>
    public List<ReuniaoNumerada> ListarReunioes(Guid projetoId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT id, tipo, realizada_em, resumo, criado_em
              FROM reuniao
             WHERE projeto_id = $p;
            """;
        cmd.Parameters.AddWithValue("$p", projetoId.ToString());

        var lista = new List<Reuniao>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(new Reuniao
            {
                Id = Guid.Parse(r.GetString(0)),
                ProjetoId = projetoId,
                Tipo = TipoDoTexto(r.GetString(1)),
                RealizadaEm = LerDataOuNulo(r, 2) ?? DateOnly.FromDateTime(DateTime.Today),
                Resumo = r.GetString(3),
                CriadoEm = LerDataHora(r, 4),
            });

        return Numeracao.Numerar(lista);
    }

    public Guid AdicionarReuniao(Guid projetoId, TipoReuniao tipo, DateOnly realizadaEm, string resumo)
    {
        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO reuniao (id, projeto_id, tipo, realizada_em, resumo, criado_em)
            VALUES ($id, $p, $tipo, $data, $resumo, $criado);
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$p", projetoId.ToString());
        cmd.Parameters.AddWithValue("$tipo", TextoDoTipo(tipo));
        cmd.Parameters.AddWithValue("$data", realizadaEm.ToString("yyyy-MM-dd"));
        cmd.Parameters.AddWithValue("$resumo", resumo);
        cmd.Parameters.AddWithValue("$criado", DateTime.Now.ToString("o"));
        cmd.ExecuteNonQuery();
        return id;
    }

    public void SalvarReuniao(Reuniao reuniao)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE reuniao SET tipo = $tipo, realizada_em = $data, resumo = $resumo WHERE id = $id;";
        cmd.Parameters.AddWithValue("$tipo", TextoDoTipo(reuniao.Tipo));
        cmd.Parameters.AddWithValue("$data", reuniao.RealizadaEm.ToString("yyyy-MM-dd"));
        cmd.Parameters.AddWithValue("$resumo", reuniao.Resumo);
        cmd.Parameters.AddWithValue("$id", reuniao.Id.ToString());
        cmd.ExecuteNonQuery();
    }

    public void ExcluirReuniao(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "DELETE FROM reuniao WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    /// <summary>Quantas reuniões cada projeto tem (para o cartão do quadro, de uma vez só).</summary>
    public Dictionary<Guid, int> ContarReunioesPorProjeto()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT projeto_id, COUNT(*) FROM reuniao GROUP BY projeto_id;";

        var mapa = new Dictionary<Guid, int>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            if (Guid.TryParse(r.GetString(0), out var id))
                mapa[id] = (int)r.GetInt64(1);
        return mapa;
    }

    // ------------------------------------------------------------------ propostas

    /// <summary>
    /// Lê as propostas do projeto. <b>Não grava:</b> sem linha ainda, devolve zero e zero (a linha
    /// nasce em <see cref="SalvarPropostas"/>). A linha de cada projeto tem como id o próprio id
    /// do projeto, então duas pessoas que a criam ao mesmo tempo criam a MESMA linha.
    /// </summary>
    public AcompanhamentoProjeto ObterAcompanhamento(Guid projetoId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT propostas_enviadas, propostas_contratadas FROM acompanhamento_projeto WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", projetoId.ToString());

        using var r = cmd.ExecuteReader();
        return r.Read()
            ? new AcompanhamentoProjeto { ProjetoId = projetoId, PropostasEnviadas = (int)r.GetInt64(0), PropostasContratadas = (int)r.GetInt64(1) }
            : new AcompanhamentoProjeto { ProjetoId = projetoId };
    }

    public Dictionary<Guid, AcompanhamentoProjeto> ListarAcompanhamentos()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT id, propostas_enviadas, propostas_contratadas FROM acompanhamento_projeto;";

        var mapa = new Dictionary<Guid, AcompanhamentoProjeto>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            if (Guid.TryParse(r.GetString(0), out var id))
                mapa[id] = new AcompanhamentoProjeto
                {
                    ProjetoId = id,
                    PropostasEnviadas = (int)r.GetInt64(1),
                    PropostasContratadas = (int)r.GetInt64(2),
                };
        return mapa;
    }

    /// <summary>Grava as duas contagens (nunca negativas). Cria a linha do projeto se for a primeira vez.</summary>
    public void SalvarPropostas(Guid projetoId, int enviadas, int contratadas)
    {
        enviadas = Math.Max(0, enviadas);
        contratadas = Math.Max(0, contratadas);

        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO acompanhamento_projeto (id, propostas_enviadas, propostas_contratadas)
            VALUES ($id, $e, $c)
            ON CONFLICT (id) DO UPDATE SET propostas_enviadas = $e, propostas_contratadas = $c;
            """;
        cmd.Parameters.AddWithValue("$id", projetoId.ToString());
        cmd.Parameters.AddWithValue("$e", enviadas);
        cmd.Parameters.AddWithValue("$c", contratadas);
        cmd.ExecuteNonQuery();
    }
}
