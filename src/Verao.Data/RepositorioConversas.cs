using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Verao.Core.Modelos;

namespace Verao.Data;

/// <summary>
/// Conversas: o chat da equipe e os comentários de projeto e de tarefa (servidor/58_conversas.sql).
/// Leituras só leem; só enviar, editar, apagar e marcar como lida gravam.
///
/// DUAS regras que não se enxergam lendo um método por vez:
///  * <b>Nunca se apaga a linha da mensagem aqui.</b> Apagar marca <c>apagada</c> e esvazia o texto. O servidor nem
///    concede DELETE nesta tabela; um DELETE local entraria na fila, o servidor o recusaria e o aplicativo "desfaria"
///    a recusa trazendo a mensagem de volta. Projeto e tarefa apagados levam as mensagens deles por cascata NO SERVIDOR
///    (e o aviso de remoção do sincronismo as tira daqui); enquanto isso, nada que conta ou lista as enxerga, porque
///    tudo parte de um projeto ou de uma tarefa que ainda exista.
///  * <b>Instantes não se comparam como texto.</b> O mesmo momento aparece com o fuso daqui ("-03:00") ou em UTC
///    ("+00:00"); por isso a ordem, o "não lida" e o marcador de leitura são conferidos em C#, depois de converter.
/// </summary>
public sealed partial class Repositorio
{
    public const int LimiteDaMensagem = 4000;

    private static DateTimeOffset LerInstante(string? texto) =>
        DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d)
            ? d
            : DateTimeOffset.MinValue;

    private static string TextoDoInstante(DateTimeOffset d) => d.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);

    /// <summary>
    /// O id do marcador de leitura é SEMPRE o mesmo para a mesma pessoa e a mesma conversa. Com id sorteado, a mesma
    /// pessoa lendo em dois computadores sem conexão criaria dois marcadores; o servidor recusaria o segundo (a dupla é
    /// única lá) e a fila de envio ficaria presa. (Mesma razão de <see cref="IdDoVoto"/>.)
    /// </summary>
    public static Guid IdDaLeitura(Guid usuarioId, string conversa)
    {
        var bytes = MD5.HashData(Encoding.UTF8.GetBytes($"leitura:{usuarioId:N}:{conversa}"));
        return new Guid(bytes);
    }

    private static (string Onde, string? Alvo) FiltroDa(Conversa c) => c.Escopo switch
    {
        EscopoDaConversa.Projeto => ("escopo = 'projeto' AND projeto_id = $alvo", c.AlvoId?.ToString()),
        EscopoDaConversa.Tarefa => ("escopo = 'tarefa' AND tarefa_id = $alvo", c.AlvoId?.ToString()),
        _ => ("escopo = 'geral'", null),
    };

    // ------------------------------------------------------------------ ler

    /// <summary>As mensagens da conversa, da mais antiga para a mais nova, com o nome de quem escreveu.</summary>
    public List<Mensagem> ListarMensagens(Conversa conversa)
    {
        var (onde, alvo) = FiltroDa(conversa);
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = $"""
            SELECT m.id, m.autor_id, m.texto, m.mencoes, m.apagada, m.criada_em, m.editada_em,
                   (SELECT nome     FROM membro WHERE usuario_id = m.autor_id LIMIT 1),
                   (SELECT iniciais FROM membro WHERE usuario_id = m.autor_id LIMIT 1),
                   (SELECT cor      FROM membro WHERE usuario_id = m.autor_id LIMIT 1)
              FROM mensagem m
             WHERE {onde};
            """;
        if (alvo is not null) cmd.Parameters.AddWithValue("$alvo", alvo);

        var lista = new List<Mensagem>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(new Mensagem
            {
                Id = Guid.Parse(r.GetString(0)),
                Conversa = conversa,
                AutorId = r.IsDBNull(1) || !Guid.TryParse(r.GetString(1), out var a) ? null : a,
                Texto = r.GetString(2),
                Mencoes = Mencoes.Separar(r.GetString(3)),
                Apagada = r.GetInt64(4) != 0,
                CriadaEm = LerInstante(r.GetString(5)),
                EditadaEm = r.IsDBNull(6) ? null : LerInstante(r.GetString(6)),
                AutorNome = r.IsDBNull(7) ? "" : r.GetString(7),
                AutorIniciais = r.IsDBNull(8) ? "" : r.GetString(8),
                AutorCor = r.IsDBNull(9) ? 0 : (int)r.GetInt64(9),
            });

        // A ordem é conferida aqui, depois de converter o fuso (ver o comentário da classe).
        return lista.OrderBy(m => m.CriadaEm).ThenBy(m => m.Id).ToList();
    }

    /// <summary>
    /// As mensagens que a pessoa ainda não leu: de OUTRA pessoa, não apagadas, depois do marcador de leitura (sem marcador:
    /// todas — conversa que ela nunca abriu). Conversa de projeto ou de tarefa que já não existe aqui não conta.
    /// É daqui que saem o selo (<see cref="ContarNaoLidas"/>) e o aviso do Windows, para os dois nunca discordarem.
    /// </summary>
    public List<MensagemNaoLida> ListarNaoLidas(Guid usuarioId)
    {
        using var con = _banco.Abrir();

        var marcadores = new Dictionary<string, DateTimeOffset>();
        using (var cmdM = con.CreateCommand())
        {
            cmdM.CommandText = "SELECT conversa, lida_ate FROM leitura_conversa WHERE usuario_id = $u;";
            cmdM.Parameters.AddWithValue("$u", usuarioId.ToString());
            using var rm = cmdM.ExecuteReader();
            while (rm.Read()) marcadores[rm.GetString(0)] = LerInstante(rm.GetString(1));
        }

        var resultado = new List<MensagemNaoLida>();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT m.id, m.escopo, m.projeto_id, m.tarefa_id, m.criada_em, m.mencoes, m.texto,
                   (SELECT nome   FROM membro  WHERE usuario_id = m.autor_id LIMIT 1),
                   (SELECT nome   FROM projeto WHERE id = m.projeto_id),
                   (SELECT titulo FROM tarefa  WHERE id = m.tarefa_id)
              FROM mensagem m
             WHERE m.apagada = 0
               AND (m.autor_id IS NULL OR m.autor_id <> $u)
               AND (   m.escopo = 'geral'
                    OR (m.escopo = 'projeto' AND EXISTS (SELECT 1 FROM projeto WHERE id = m.projeto_id))
                    OR (m.escopo = 'tarefa'  AND EXISTS (SELECT 1 FROM tarefa  WHERE id = m.tarefa_id)));
            """;
        cmd.Parameters.AddWithValue("$u", usuarioId.ToString());

        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var conversa = r.GetString(1) switch
            {
                "projeto" => Conversa.DoProjeto(Guid.Parse(r.GetString(2))),
                "tarefa" => Conversa.DaTarefa(Guid.Parse(r.GetString(3))),
                _ => Conversa.Geral,
            };

            var criada = LerInstante(r.GetString(4));
            if (marcadores.TryGetValue(conversa.Chave, out var lidaAte) && criada <= lidaAte) continue;

            var contexto = conversa.Escopo switch
            {
                EscopoDaConversa.Projeto => "Projeto " + (r.IsDBNull(8) ? "" : r.GetString(8)),
                EscopoDaConversa.Tarefa => "Tarefa " + (r.IsDBNull(9) ? "" : r.GetString(9)),
                _ => "Conversa da equipe",
            };

            resultado.Add(new MensagemNaoLida(
                Guid.Parse(r.GetString(0)), conversa,
                r.IsDBNull(7) ? "Alguém da equipe" : r.GetString(7),
                r.GetString(6), Mencoes.Separar(r.GetString(5)).Contains(usuarioId), criada, contexto.TrimEnd()));
        }

        return resultado;
    }

    /// <summary>Quantas mensagens a pessoa ainda não leu, por conversa (ver <see cref="ListarNaoLidas"/>).</summary>
    public Dictionary<string, NaoLidas> ContarNaoLidas(Guid usuarioId) => Contar(ListarNaoLidas(usuarioId));

    /// <summary>A mesma conta, sobre uma lista que quem chama já tem (para não ler o banco duas vezes).</summary>
    public static Dictionary<string, NaoLidas> Contar(IEnumerable<MensagemNaoLida> naoLidas)
    {
        var resultado = new Dictionary<string, NaoLidas>();
        foreach (var m in naoLidas)
        {
            var antes = resultado.GetValueOrDefault(m.Conversa.Chave);
            resultado[m.Conversa.Chave] = new NaoLidas(antes.Total + 1, antes.Mencoes + (m.MencionaEu ? 1 : 0));
        }
        return resultado;
    }

    // ------------------------------------------------------------------ gravar

    /// <summary>Escreve uma mensagem. Devolve o id, ou nulo se o texto está vazio ou passa do limite (nada é gravado).</summary>
    public Guid? EnviarMensagem(Conversa conversa, Guid autorUsuarioId, string texto, IReadOnlyList<Guid>? mencoes = null)
    {
        texto = (texto ?? "").Trim();
        if (texto.Length == 0 || texto.Length > LimiteDaMensagem) return null;

        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO mensagem (id, escopo, projeto_id, tarefa_id, autor_id, texto, mencoes, apagada, criada_em)
            VALUES ($id, $escopo, $projeto, $tarefa, $autor, $texto, $mencoes, 0, $criada);
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$escopo", conversa.Escopo switch
        {
            EscopoDaConversa.Projeto => "projeto",
            EscopoDaConversa.Tarefa => "tarefa",
            _ => "geral",
        });
        cmd.Parameters.AddWithValue("$projeto", conversa.Escopo == EscopoDaConversa.Projeto ? conversa.AlvoId?.ToString() : DBNull.Value);
        cmd.Parameters.AddWithValue("$tarefa", conversa.Escopo == EscopoDaConversa.Tarefa ? conversa.AlvoId?.ToString() : DBNull.Value);
        cmd.Parameters.AddWithValue("$autor", autorUsuarioId.ToString());
        cmd.Parameters.AddWithValue("$texto", texto);
        cmd.Parameters.AddWithValue("$mencoes", Mencoes.Juntar(mencoes ?? []));
        cmd.Parameters.AddWithValue("$criada", TextoDoInstante(DateTimeOffset.UtcNow));
        cmd.ExecuteNonQuery();
        return id;
    }

    /// <summary>
    /// Troca o texto de uma mensagem SUA. Falso se não é sua, se já foi apagada, ou se o texto não serve. (O servidor
    /// confere de novo, e é ele que escreve "editada em".)
    /// </summary>
    public bool EditarMensagem(Guid id, Guid usuarioId, string texto, IReadOnlyList<Guid>? mencoes = null)
    {
        texto = (texto ?? "").Trim();
        if (texto.Length == 0 || texto.Length > LimiteDaMensagem) return false;

        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            UPDATE mensagem
               SET texto = $texto, mencoes = $mencoes, editada_em = $agora
             WHERE id = $id AND autor_id = $autor AND apagada = 0 AND texto <> $texto;
            """;
        cmd.Parameters.AddWithValue("$texto", texto);
        cmd.Parameters.AddWithValue("$mencoes", Mencoes.Juntar(mencoes ?? []));
        cmd.Parameters.AddWithValue("$agora", TextoDoInstante(DateTimeOffset.UtcNow));
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$autor", usuarioId.ToString());
        return cmd.ExecuteNonQuery() > 0;
    }

    /// <summary>"Apaga" uma mensagem SUA: marca e esvazia (a linha fica, ver o comentário da classe).</summary>
    public bool ApagarMensagem(Guid id, Guid usuarioId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE mensagem SET apagada = 1, texto = '', mencoes = '' WHERE id = $id AND autor_id = $autor AND apagada = 0;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$autor", usuarioId.ToString());
        return cmd.ExecuteNonQuery() > 0;
    }

    /// <summary>
    /// Marca a conversa como lida até a última mensagem. Só grava se isso AVANÇA o marcador: abrir a conversa de novo, sem
    /// nada novo, não escreve nada (desenhar a tela não pode virar gravação, e cada gravação sobe para o servidor).
    /// Devolve se gravou.
    /// </summary>
    public bool MarcarConversaComoLida(Conversa conversa, Guid usuarioId)
    {
        var (onde, alvo) = FiltroDa(conversa);
        using var con = _banco.Abrir();

        DateTimeOffset? ultima = null;
        using (var cmdU = con.CreateCommand())
        {
            cmdU.CommandText = $"SELECT criada_em FROM mensagem WHERE {onde};";
            if (alvo is not null) cmdU.Parameters.AddWithValue("$alvo", alvo);
            using var r = cmdU.ExecuteReader();
            while (r.Read())
            {
                var d = LerInstante(r.GetString(0));
                if (ultima is null || d > ultima) ultima = d;
            }
        }
        if (ultima is null) return false;

        DateTimeOffset? atual = null;
        using (var cmdA = con.CreateCommand())
        {
            cmdA.CommandText = "SELECT lida_ate FROM leitura_conversa WHERE usuario_id = $u AND conversa = $c;";
            cmdA.Parameters.AddWithValue("$u", usuarioId.ToString());
            cmdA.Parameters.AddWithValue("$c", conversa.Chave);
            if (cmdA.ExecuteScalar() is string s) atual = LerInstante(s);
        }
        if (atual is { } a && a >= ultima) return false;

        // Acha o marcador pela PESSOA e pela CONVERSA, que é a regra única (e do servidor também), e não pelo id: quem está
        // em dois escritórios recebe do servidor o marcador do segundo com um id DERIVADO (servidor/60), e gravar com o id
        // fixo esbarrava na unicidade, estourava no meio da troca de tela e o menu "Conversa" deixava de abrir. Só se NÃO
        // existe marcador nenhum é que ele nasce, com o id fixo de sempre.
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE leitura_conversa SET lida_ate = $ate WHERE usuario_id = $u AND conversa = $c;";
        cmd.Parameters.AddWithValue("$u", usuarioId.ToString());
        cmd.Parameters.AddWithValue("$c", conversa.Chave);
        cmd.Parameters.AddWithValue("$ate", TextoDoInstante(ultima.Value));
        if (cmd.ExecuteNonQuery() > 0) return true;

        cmd.CommandText = "INSERT INTO leitura_conversa (id, usuario_id, conversa, lida_ate) VALUES ($id, $u, $c, $ate);";
        cmd.Parameters.AddWithValue("$id", IdDaLeitura(usuarioId, conversa.Chave).ToString());
        cmd.ExecuteNonQuery();
        return true;
    }

    /// <summary>Os integrantes da equipe que têm conta (as pessoas que se pode mencionar), com o nome da equipe.</summary>
    public List<PessoaMencionavel> ListarPessoasMencionaveis()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT usuario_id, nome FROM membro WHERE usuario_id IS NOT NULL AND ativo <> 0 ORDER BY nome;";
        var lista = new List<PessoaMencionavel>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            if (Guid.TryParse(r.GetString(0), out var u))
                lista.Add(new PessoaMencionavel(u, r.GetString(1)));
        return lista;
    }
}
