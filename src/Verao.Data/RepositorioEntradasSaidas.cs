using Verao.Core.Modelos;
using Microsoft.Data.Sqlite;

namespace Verao.Data;

/// <summary>
/// O fluxo de caixa do escritório: honorário recebido, boleto pago, conta de
/// consumo. A maior parte dos lançamentos chega pelo robô de WhatsApp direto
/// no servidor (ver servidor/32_entradas_saidas.sql) e desce para cá pelo
/// sincronismo normal — nenhum método aqui cria uma linha com origem
/// "whatsapp"; isso é sempre baixado, nunca digitado nesta tela.
/// </summary>
public sealed partial class Repositorio
{
    private const string ColunasLancamento =
        "id, tipo, valor, descricao, nome_contraparte, banco_origem, data_transacao, origem, texto_ocr, criado_em, categoria_id, previsto";

    public List<Lancamento> ListarLancamentos()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText =
            $"SELECT {ColunasLancamento} FROM entradas_saidas ORDER BY COALESCE(data_transacao, criado_em) DESC;";

        var lista = new List<Lancamento>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(LerLancamento(r));
        return lista;
    }

    private static Lancamento LerLancamento(SqliteDataReader r) => new()
    {
        Id = Guid.Parse(r.GetString(0)),
        Tipo = TipoLancamentoTexto.DoBanco(r.GetString(1)),
        Valor = r.GetDouble(2),
        Descricao = r.GetString(3),
        NomeContraparte = r.GetString(4),
        BancoOrigem = r.GetString(5),
        DataTransacao = LerDataHoraOuNulo(r, 6),
        Origem = r.GetString(7),
        TextoOcr = r.GetString(8),
        CriadoEm = LerDataHora(r, 9),
        CategoriaId = r.IsDBNull(10) || r.GetString(10).Length == 0 ? null : Guid.Parse(r.GetString(10)),
        Previsto = r.GetInt64(11) != 0
    };

    /// <summary>Lançamento digitado à mão na própria tela — nasce sempre com
    /// origem "manual". Um lançamento de origem "whatsapp" só existe por ter
    /// sido baixado do servidor, nunca por este método.</summary>
    public Guid CriarLancamento(Lancamento l)
    {
        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO entradas_saidas
                (id, tipo, valor, descricao, nome_contraparte, banco_origem, data_transacao, origem, texto_ocr, criado_em, categoria_id, previsto)
            VALUES
                ($id, $tipo, $valor, $descricao, $contraparte, $banco, $data, 'manual', '', $criado, $categoria, $previsto);
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$tipo", TipoLancamentoTexto.ParaBanco(l.Tipo));
        cmd.Parameters.AddWithValue("$valor", l.Valor);
        cmd.Parameters.AddWithValue("$descricao", l.Descricao);
        cmd.Parameters.AddWithValue("$contraparte", l.NomeContraparte);
        cmd.Parameters.AddWithValue("$banco", l.BancoOrigem);
        cmd.Parameters.AddWithValue("$data", (object?)l.DataTransacao?.ToString("yyyy-MM-dd") ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$categoria", (object?)l.CategoriaId?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$previsto", l.Previsto ? 1 : 0);
        cmd.Parameters.AddWithValue("$criado", DateTime.Now.ToString("o"));
        cmd.ExecuteNonQuery();
        return id;
    }

    /// <summary>Corrige um lançamento já existente — inclusive um que tenha
    /// vindo do WhatsApp com algum dado errado. Não toca em <c>origem</c> nem
    /// <c>texto_ocr</c>: a trilha de onde ele veio não muda por uma correção.</summary>
    public void SalvarLancamento(Lancamento l)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            UPDATE entradas_saidas
               SET tipo = $tipo, valor = $valor, descricao = $descricao,
                   nome_contraparte = $contraparte, banco_origem = $banco,
                   data_transacao = $data, categoria_id = $categoria, previsto = $previsto
             WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$tipo", TipoLancamentoTexto.ParaBanco(l.Tipo));
        cmd.Parameters.AddWithValue("$valor", l.Valor);
        cmd.Parameters.AddWithValue("$descricao", l.Descricao);
        cmd.Parameters.AddWithValue("$contraparte", l.NomeContraparte);
        cmd.Parameters.AddWithValue("$banco", l.BancoOrigem);
        cmd.Parameters.AddWithValue("$data", (object?)l.DataTransacao?.ToString("yyyy-MM-dd") ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$categoria", (object?)l.CategoriaId?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$previsto", l.Previsto ? 1 : 0);
        cmd.Parameters.AddWithValue("$id", l.Id.ToString());
        cmd.ExecuteNonQuery();
    }

    public void ExcluirLancamento(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "DELETE FROM entradas_saidas WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }
}
