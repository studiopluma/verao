using Verao.Core.Modelos;

namespace Verao.Data;

/// <summary>
/// Leitura dos leads do formulário público de Briefing — a tabela
/// <c>briefing_resposta</c>, que só desce do servidor (ver o comentário em
/// <see cref="BriefingResposta"/> e claude/verao-publicacao-briefing.md).
/// Fica em arquivo à parte pela mesma razão de <c>RepositorioFinanceiro</c>:
/// um assunto inteiro, sem CRUD — só leitura, porque quem grava é sempre o
/// visitante anônimo do site, nunca o aplicativo.
/// </summary>
public sealed partial class Repositorio
{
    public List<BriefingResposta> ListarBriefingRespostas()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT id, nome, email, telefone, endereco, respostas, criado_em
              FROM briefing_resposta
             ORDER BY criado_em DESC;
            """;

        var lista = new List<BriefingResposta>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(new BriefingResposta
            {
                Id = Guid.TryParse(r.GetString(0), out var id) ? id : Guid.Empty,
                Nome = r.GetString(1),
                Email = r.GetString(2),
                Telefone = r.GetString(3),
                Endereco = r.GetString(4),
                RespostasJson = r.GetString(5),
                CriadoEm = LerDataHora(r, 6)
            });
        return lista;
    }
}
