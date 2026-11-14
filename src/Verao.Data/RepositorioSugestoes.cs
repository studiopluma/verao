using System.Security.Cryptography;
using System.Text;

namespace Verao.Data;

/// <summary>
/// As sugestões para o aplicativo e os votos delas. É a única lista que atravessa
/// escritórios: todo mundo que usa o Verão vê as sugestões de todo mundo, sem
/// nome de autor. A lista que a pessoa vê é a do espelho, e quem decide o que cada
/// um pode gravar é o servidor (ver servidor/45_sugestoes.sql).
///
/// Nada é apagado de verdade: apagar marca `apagada` e tirar o voto grava 0. O
/// aviso de remoção do sincronismo é por escritório, e uma linha removida ficaria
/// para sempre nos computadores dos outros escritórios.
/// </summary>
public sealed partial class Repositorio
{
    /// <summary>Uma sugestão com a contagem de votos e o voto de quem está olhando.</summary>
    public sealed record SugestaoNaLista(
        Guid Id, Guid? AutorId, string Texto, DateTime CriadoEm,
        int Likes, int Deslikes, int MeuVoto);

    public const int TamanhoMaximoDaSugestao = 600;

    public List<SugestaoNaLista> ListarSugestoes(Guid usuarioId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT s.id, s.autor_id, s.texto, s.criado_em,
                   COALESCE(SUM(CASE WHEN v.valor =  1 THEN 1 ELSE 0 END), 0),
                   COALESCE(SUM(CASE WHEN v.valor = -1 THEN 1 ELSE 0 END), 0),
                   COALESCE(MAX(CASE WHEN v.usuario_id = $eu THEN v.valor END), 0)
              FROM sugestao s
              LEFT JOIN sugestao_voto v ON v.sugestao_id = s.id
             WHERE s.apagada = 0
             GROUP BY s.id;
            """;
        cmd.Parameters.AddWithValue("$eu", usuarioId.ToString());

        var lista = new List<SugestaoNaLista>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            lista.Add(new SugestaoNaLista(
                Guid.Parse(r.GetString(0)),
                r.IsDBNull(1) || r.GetString(1).Length == 0 ? null : Guid.Parse(r.GetString(1)),
                r.GetString(2), LerDataHora(r, 3),
                (int)r.GetInt64(4), (int)r.GetInt64(5), (int)r.GetInt64(6)));
        }
        return lista;
    }

    /// <summary>
    /// Grava uma sugestão nova. O texto é aparado e cortado no limite. Não se guarda
    /// nome de autor: a tela não mostra autoria, então não se coleta.
    /// </summary>
    public Guid? CriarSugestao(Guid autorId, string texto)
    {
        texto = texto.Trim();
        if (texto.Length == 0) return null;
        if (texto.Length > TamanhoMaximoDaSugestao) texto = texto[..TamanhoMaximoDaSugestao];

        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO sugestao (id, autor_id, texto, criado_em)
            VALUES ($id, $autor, $texto, $criado);
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$autor", autorId.ToString());
        cmd.Parameters.AddWithValue("$texto", texto);
        cmd.Parameters.AddWithValue("$criado", DateTime.Now.ToString("o"));
        cmd.ExecuteNonQuery();
        return id;
    }

    /// <summary>
    /// O voto é UM por pessoa por sugestão. Votar igual ao que já votou tira o
    /// voto; votar diferente troca. Tirar NÃO apaga a linha: grava 0, porque a
    /// remoção de uma linha não chega aos outros escritórios (ver o topo da classe).
    /// O identificador do voto sai da dupla (sugestão, pessoa): se a mesma pessoa
    /// votar em duas máquinas sem conexão, as duas gravam o MESMO registro — com
    /// identificadores diferentes o servidor recusaria o segundo (a dupla é única
    /// lá), e a fila de envio ficaria presa.
    /// </summary>
    public void Votar(Guid sugestaoId, Guid usuarioId, int valor)
    {
        if (valor is not (1 or -1)) return;

        var id = IdDoVoto(sugestaoId, usuarioId);
        using var con = _banco.Abrir();

        long? atual;
        using (var ler = con.CreateCommand())
        {
            ler.CommandText = "SELECT valor FROM sugestao_voto WHERE sugestao_id = $s AND usuario_id = $u;";
            ler.Parameters.AddWithValue("$s", sugestaoId.ToString());
            ler.Parameters.AddWithValue("$u", usuarioId.ToString());
            atual = ler.ExecuteScalar() as long?;
        }

        using var cmd = con.CreateCommand();
        if (atual is null)
        {
            cmd.CommandText = """
                INSERT INTO sugestao_voto (id, sugestao_id, usuario_id, valor, criado_em)
                VALUES ($id, $s, $u, $valor, $criado);
                """;
            cmd.Parameters.AddWithValue("$id", id.ToString());
            cmd.Parameters.AddWithValue("$valor", valor);
            cmd.Parameters.AddWithValue("$criado", DateTime.Now.ToString("o"));
        }
        else
        {
            cmd.CommandText = "UPDATE sugestao_voto SET valor = $valor WHERE sugestao_id = $s AND usuario_id = $u;";
            cmd.Parameters.AddWithValue("$valor", atual == valor ? 0 : valor);
        }
        cmd.Parameters.AddWithValue("$s", sugestaoId.ToString());
        cmd.Parameters.AddWithValue("$u", usuarioId.ToString());
        cmd.ExecuteNonQuery();
    }

    public static Guid IdDoVoto(Guid sugestaoId, Guid usuarioId)
    {
        var bytes = MD5.HashData(Encoding.UTF8.GetBytes($"voto:{sugestaoId:N}:{usuarioId:N}"));
        return new Guid(bytes);
    }

    /// <summary>
    /// "Apaga" a sugestão marcando-a (os votos ficam, sem efeito: ela some da lista).
    /// Só quem escreveu pode, e quem garante é o servidor.
    /// </summary>
    public void ExcluirSugestao(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE sugestao SET apagada = 1 WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }
}
