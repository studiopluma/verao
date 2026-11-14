using Microsoft.Data.Sqlite;
using Verao.Core.Modelos;

namespace Verao.Data;

/// <summary>
/// O quadro Kanban do Acompanhamento (CRM) — as etapas do funil
/// ("coluna_crm") e o lead de cada resposta do Briefing dentro de uma delas
/// ("lead_crm"). Ver servidor/25_acompanhamento_crm.sql para por que são
/// tabelas próprias, e não um campo a mais em "briefing_resposta".
/// </summary>
public sealed partial class Repositorio
{
    // ------------------------------------------------------------ colunas

    public List<Coluna> ListarColunasCrm()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT id, nome, ordem FROM coluna_crm ORDER BY ordem, id;";

        var lista = new List<Coluna>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(new Coluna
            {
                Id = Guid.Parse(r.GetString(0)),
                Nome = r.GetString(1),
                Ordem = r.GetInt32(2)
            });
        return lista;
    }

    public Guid CriarColunaCrm(string nome)
    {
        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO coluna_crm (id, nome, ordem)
            VALUES ($id, $nome, COALESCE((SELECT MAX(ordem) + 1 FROM coluna_crm), 0));
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$nome", nome);
        cmd.ExecuteNonQuery();
        return id;
    }

    public void RenomearColunaCrm(Guid id, string nome)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE coluna_crm SET nome = $nome WHERE id = $id;";
        cmd.Parameters.AddWithValue("$nome", nome);
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    public int ContarLeadsDaColuna(Guid colunaId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM lead_crm WHERE coluna_id = $id;";
        cmd.Parameters.AddWithValue("$id", colunaId.ToString());
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    /// <summary>Só remove se estiver vazia — os leads dela ficam "sem etapa" em vez de sumir.</summary>
    public bool ExcluirColunaCrmSeVazia(Guid id)
    {
        using var con = _banco.Abrir();

        using var conta = con.CreateCommand();
        conta.CommandText = "SELECT COUNT(*) FROM lead_crm WHERE coluna_id = $id;";
        conta.Parameters.AddWithValue("$id", id.ToString());
        if (Convert.ToInt32(conta.ExecuteScalar()) > 0)
            return false;

        using var cmd = con.CreateCommand();
        cmd.CommandText = "DELETE FROM coluna_crm WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
        return true;
    }

    // --------------------------------------------------------------- leads

    /// <summary>Um lead junto com a resposta que o originou.</summary>
    public sealed record LeadNoQuadro(LeadCrm Lead, BriefingResposta Resposta);

    public List<LeadNoQuadro> ListarLeadsDoQuadro()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT l.id, l.briefing_resposta_id, l.coluna_id, l.ordem, l.temperatura_manual, l.projeto_id,
                   l.pasta_local,
                   b.id, b.nome, b.email, b.telefone, b.endereco, b.respostas, b.criado_em
              FROM lead_crm l
              JOIN briefing_resposta b ON b.id = l.briefing_resposta_id
             ORDER BY l.coluna_id, l.ordem, l.id;
            """;

        var lista = new List<LeadNoQuadro>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var lead = new LeadCrm
            {
                Id = Guid.Parse(r.GetString(0)),
                BriefingRespostaId = Guid.Parse(r.GetString(1)),
                ColunaId = r.IsDBNull(2) ? null : Guid.Parse(r.GetString(2)),
                Ordem = r.GetInt32(3),
                TemperaturaManual = r.IsDBNull(4) ? null : r.GetInt32(4),
                ProjetoId = r.IsDBNull(5) ? null : Guid.Parse(r.GetString(5)),
                PastaLocal = r.IsDBNull(6) ? null : r.GetString(6)
            };
            var resposta = new BriefingResposta
            {
                Id = Guid.Parse(r.GetString(7)),
                Nome = r.GetString(8),
                Email = r.GetString(9),
                Telefone = r.GetString(10),
                Endereco = r.GetString(11),
                RespostasJson = r.GetString(12),
                CriadoEm = LerDataHora(r, 13)
            };
            lista.Add(new LeadNoQuadro(lead, resposta));
        }
        return lista;
    }

    /// <summary>Grava o nome da pasta local que <see cref="Verao.App.ViewModels.AcompanhamentoBriefingViewModel.ProcessarLeadsAutomaticamenteAsync"/>
    /// acabou de criar para este lead — ver servidor/31_lead_pasta_local.sql.</summary>
    public void SalvarPastaLocalDoLead(Guid leadId, string pastaLocal)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE lead_crm SET pasta_local = $pasta WHERE id = $id;";
        cmd.Parameters.AddWithValue("$pasta", pastaLocal);
        cmd.Parameters.AddWithValue("$id", leadId.ToString());
        cmd.ExecuteNonQuery();
    }

    /// <summary>Liga o lead ao projeto criado a partir dele — é por aqui que
    /// o Verão sabe, depois, em qual pasta do Drive colocar os arquivos que
    /// chegarem pelo Briefing (ver servidor/29_briefing_upload_arquivo.sql).</summary>
    public void VincularLeadAoProjeto(Guid leadId, Guid projetoId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE lead_crm SET projeto_id = $projeto WHERE id = $id;";
        cmd.Parameters.AddWithValue("$projeto", projetoId.ToString());
        cmd.Parameters.AddWithValue("$id", leadId.ToString());
        cmd.ExecuteNonQuery();
    }

    /// <summary>Corrige a temperatura calculada, ou volta para o cálculo
    /// automático (<paramref name="valor"/> nulo) — ver
    /// servidor/26_temperatura_manual_lead.sql.</summary>
    public void DefinirTemperaturaManual(Guid leadId, int? valor)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE lead_crm SET temperatura_manual = $valor WHERE id = $id;";
        cmd.Parameters.AddWithValue("$valor", (object?)valor ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$id", leadId.ToString());
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Cria um lead para toda resposta do Briefing que ainda não tem um —
    /// chamada toda vez que a tela de Acompanhamento carrega, porque só o
    /// visitante anônimo grava em "briefing_resposta" (o Verão nunca sabe de
    /// antemão quando uma resposta nova vai chegar). Entra sempre na
    /// primeira coluna do funil; sem nenhuma coluna ainda, cria "Novos
    /// leads" — o quadro nunca pode ficar sem lugar para um lead recém-chegado.
    /// </summary>
    /// <summary>
    /// Id fixo do lead de uma resposta do Briefing: dois computadores que abrem o
    /// Acompanhamento antes de o espelho trazer o lead criam o MESMO id, e o upsert os
    /// une. Com id sorteado, o servidor (lead_crm_unico: um lead por resposta) recusava o
    /// segundo. Mesma ideia de <see cref="Repositorio.IdDaLinhaDoMembro"/>.
    /// </summary>
    public static Guid IdDoLeadDaResposta(string respostaId)
    {
        var bytes = System.Security.Cryptography.MD5.HashData(
            System.Text.Encoding.UTF8.GetBytes($"lead_crm:{respostaId.ToLowerInvariant()}"));
        return new Guid(bytes);
    }

    public void SincronizarLeadsComBriefing()
    {
        using var con = _banco.Abrir();

        var idsComLead = new HashSet<string>();
        using (var cmd = con.CreateCommand())
        {
            cmd.CommandText = "SELECT briefing_resposta_id FROM lead_crm;";
            using var r = cmd.ExecuteReader();
            while (r.Read()) idsComLead.Add(r.GetString(0));
        }

        var idsSemLead = new List<string>();
        using (var cmd = con.CreateCommand())
        {
            cmd.CommandText = "SELECT id FROM briefing_resposta;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var id = r.GetString(0);
                if (!idsComLead.Contains(id)) idsSemLead.Add(id);
            }
        }

        if (idsSemLead.Count == 0) return;

        var primeiraColuna = ListarColunasCrm().FirstOrDefault()?.Id
            ?? CriarColunaCrm("Novos leads");

        foreach (var respostaId in idsSemLead)
        {
            using var cmd = con.CreateCommand();
            cmd.CommandText = """
                INSERT INTO lead_crm (id, briefing_resposta_id, coluna_id, ordem)
                VALUES ($id, $resposta, $coluna,
                        COALESCE((SELECT MAX(ordem) + 1 FROM lead_crm WHERE coluna_id = $coluna), 0));
                """;
            cmd.Parameters.AddWithValue("$id", IdDoLeadDaResposta(respostaId).ToString());
            cmd.Parameters.AddWithValue("$resposta", respostaId);
            cmd.Parameters.AddWithValue("$coluna", primeiraColuna.ToString());
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>
    /// Apaga o lead — e a resposta do Briefing que o originou junto, ou ela
    /// ressuscitaria um lead novo no próximo <see cref="SincronizarLeadsComBriefing"/>,
    /// já que continuaria existindo sem nenhum lead apontando para ela. O
    /// servidor até cuidaria disso sozinho (o "on delete cascade" de
    /// "lead_crm" para "briefing_resposta"), mas o espelho local não repete
    /// essa cascata — por isso os dois DELETE aqui, e não um só.
    /// </summary>
    public void ExcluirLead(Guid leadId, Guid briefingRespostaId)
    {
        using var con = _banco.Abrir();

        using (var cmd = con.CreateCommand())
        {
            cmd.CommandText = "DELETE FROM lead_crm WHERE id = $id;";
            cmd.Parameters.AddWithValue("$id", leadId.ToString());
            cmd.ExecuteNonQuery();
        }

        using (var cmd = con.CreateCommand())
        {
            cmd.CommandText = "DELETE FROM briefing_resposta WHERE id = $id;";
            cmd.Parameters.AddWithValue("$id", briefingRespostaId.ToString());
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>Move um lead para outra coluna do funil.</summary>
    public void MoverLead(Guid leadId, Guid colunaDestinoId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            UPDATE lead_crm
               SET coluna_id = $coluna,
                   ordem     = COALESCE((SELECT MAX(ordem) + 1 FROM lead_crm WHERE coluna_id = $coluna), 0)
             WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$coluna", colunaDestinoId.ToString());
        cmd.Parameters.AddWithValue("$id", leadId.ToString());
        cmd.ExecuteNonQuery();
    }
}
