using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

namespace GEA.Data.Servidor;

/// <summary>
/// Mantém o banco local igual ao do servidor.
///
/// O aplicativo lê sempre do local, que é instantâneo, e escreve sempre no
/// local. Os gatilhos anotam o que mudou numa fila, e esta classe leva a fila
/// para o servidor. Na entrada, faz o caminho inverso: apaga o local e baixa
/// tudo de novo.
///
/// O que isto NÃO é: sincronização offline. Sem internet o aplicativo não
/// entra, e alteração feita por um colega só aparece quando você atualiza.
/// </summary>
public sealed class Espelho(Banco banco, Sessao sessao)
{
    /// <summary>Como cada coluna deve ser convertida ao subir para o servidor.</summary>
    private enum Tipo { Texto, Numero, Booleano, Identificador }

    private sealed record Coluna(string Nome, Tipo Tipo);

    private static readonly Dictionary<string, Coluna[]> Mapa = new()
    {
        ["membro"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto), new("cargo", Tipo.Texto),
            new("iniciais", Tipo.Texto), new("email", Tipo.Texto), new("telefone", Tipo.Texto),
            new("documento", Tipo.Texto), new("cep", Tipo.Texto), new("logradouro", Tipo.Texto),
            new("numero", Tipo.Texto), new("complemento", Tipo.Texto), new("bairro", Tipo.Texto),
            new("cidade", Tipo.Texto), new("uf", Tipo.Texto), new("observacoes", Tipo.Texto),
            new("ativo", Tipo.Booleano), new("usuario_id", Tipo.Identificador),
            new("criado_em", Tipo.Texto)
        ],
        ["contato"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto), new("tipo", Tipo.Numero),
            new("papel", Tipo.Numero), new("documento", Tipo.Texto), new("email", Tipo.Texto),
            new("telefone", Tipo.Texto), new("cep", Tipo.Texto), new("logradouro", Tipo.Texto),
            new("numero", Tipo.Texto), new("complemento", Tipo.Texto), new("bairro", Tipo.Texto),
            new("cidade", Tipo.Texto), new("uf", Tipo.Texto), new("observacoes", Tipo.Texto),
            new("criado_em", Tipo.Texto)
        ],
        ["projeto"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto), new("codigo", Tipo.Texto),
            new("cliente", Tipo.Texto), new("contato_id", Tipo.Identificador),
            new("situacao", Tipo.Numero), new("inicio", Tipo.Texto), new("entrega", Tipo.Texto),
            new("criado_em", Tipo.Texto)
        ],
        ["coluna"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto),
            new("ordem", Tipo.Numero), new("conclui", Tipo.Booleano)
        ],
        ["tarefa"] =
        [
            new("id", Tipo.Identificador), new("titulo", Tipo.Texto), new("descricao", Tipo.Texto),
            new("projeto_id", Tipo.Identificador), new("membro_id", Tipo.Identificador),
            new("coluna_id", Tipo.Identificador), new("prioridade", Tipo.Numero),
            new("prazo", Tipo.Texto), new("inicio", Tipo.Texto), new("duracao_dias", Tipo.Numero),
            new("depende_de", Tipo.Identificador), new("folga_dias", Tipo.Numero),
            new("ordem", Tipo.Numero), new("concluida_em", Tipo.Texto),
            new("criada_em", Tipo.Texto)
        ],
        ["checklist_item"] =
        [
            new("id", Tipo.Identificador), new("tarefa_id", Tipo.Identificador),
            new("texto", Tipo.Texto), new("feito", Tipo.Booleano), new("ordem", Tipo.Numero)
        ],
        ["dia_sem_trabalho"] =
        [
            new("id", Tipo.Identificador), new("data", Tipo.Texto), new("motivo", Tipo.Texto)
        ],
        ["config"] =
        [
            new("id", Tipo.Identificador), new("chave", Tipo.Texto), new("valor", Tipo.Texto)
        ]
    };

    /// <summary>
    /// Ordem de gravação no servidor. Tarefa depende de projeto e coluna;
    /// item de checklist depende de tarefa. Subir fora de ordem quebra as
    /// chaves estrangeiras.
    /// </summary>
    private static readonly string[] Ordem =
        ["coluna", "membro", "contato", "projeto", "tarefa", "checklist_item", "dia_sem_trabalho", "config"];

    /// <summary>
    /// O que o servidor recusou na última tentativa. A tela precisa disto:
    /// alteração que não sobe e não avisa é alteração perdida em silêncio.
    /// </summary>
    public IReadOnlyList<string> Falhas => _falhas;
    private readonly List<string> _falhas = [];

    public int Pendentes()
    {
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "select count(*) from pendente;";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    // ------------------------------------------------------------- descida

    /// <summary>
    /// Apaga o local e traz tudo do servidor. Roda ao entrar e ao atualizar.
    /// Pendências ainda não enviadas sobem antes, para não serem perdidas.
    /// </summary>
    public async Task BaixarTudoAsync(CancellationToken ct = default)
    {
        if (Pendentes() > 0)
            await EnviarPendentesAsync(ct);

        var baixado = new Dictionary<string, JsonArray>();

        foreach (var tabela in Ordem)
        {
            var linhas = await sessao.ObterAsync<JsonArray>($"/{tabela}?select=*", ct);
            baixado[tabela] = linhas ?? [];
        }

        using var con = banco.Abrir();
        EsquemaEspelho.Baixando(con, true);

        try
        {
            using var tx = con.BeginTransaction();

            foreach (var tabela in Ordem.Reverse())
                Executar(con, tx, $"delete from {tabela};");

            foreach (var tabela in Ordem)
                foreach (var linha in baixado[tabela].OfType<JsonObject>())
                    Inserir(con, tx, tabela, linha);

            Executar(con, tx, "delete from pendente;");
            tx.Commit();
        }
        finally
        {
            EsquemaEspelho.Baixando(con, false);
        }
    }

    private static void Executar(SqliteConnection con, SqliteTransaction tx, string sql)
    {
        using var cmd = con.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static void Inserir(SqliteConnection con, SqliteTransaction tx,
                                string tabela, JsonObject linha)
    {
        var colunas = Mapa[tabela];
        var nomes = string.Join(", ", colunas.Select(c => c.Nome));
        var marcas = string.Join(", ", colunas.Select(c => "$" + c.Nome));

        using var cmd = con.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"insert or replace into {tabela} ({nomes}) values ({marcas});";

        foreach (var c in colunas)
        {
            var valor = linha[c.Nome];
            object? convertido = valor is null || valor.GetValueKind() == JsonValueKind.Null
                ? null
                : c.Tipo switch
                {
                    Tipo.Booleano => valor.GetValue<bool>() ? 1 : 0,
                    Tipo.Numero => valor.GetValue<int>(),

                    // O servidor devolve identificador em minúsculas; o driver
                    // do banco local grava Guid em maiúsculas. Sem igualar aqui,
                    // toda linha baixada fica invisível para qualquer busca por
                    // identificador — some sem erro nenhum.
                    Tipo.Identificador => valor.GetValue<string>().ToUpperInvariant(),

                    _ => valor.GetValue<string>()
                };

            cmd.Parameters.AddWithValue("$" + c.Nome, convertido ?? DBNull.Value);
        }

        cmd.ExecuteNonQuery();
    }

    // -------------------------------------------------------------- subida

    /// <summary>
    /// Leva a fila para o servidor. Devolve quantas alterações subiram.
    ///
    /// Cada item sai da fila só depois de aceito. O que falhar fica lá e vai
    /// junto na próxima tentativa — nada some em silêncio.
    /// </summary>
    public async Task<int> EnviarPendentesAsync(CancellationToken ct = default)
    {
        if (sessao.EmpresaId is not { } empresa)
            return 0;

        _falhas.Clear();

        var fila = LerFila();
        if (fila.Count == 0)
            return 0;

        var enviados = 0;

        // Gravações na ordem das dependências; remoções na ordem inversa,
        // para não apagar um projeto antes das tarefas dele.
        foreach (var tabela in Ordem)
            foreach (var item in fila.Where(i => i.Tabela == tabela && i.Operacao == "gravar"))
                if (await SubirGravacaoAsync(tabela, item.LinhaId, empresa, ct))
                    { TirarDaFila(item); enviados++; }

        foreach (var tabela in Ordem.Reverse())
            foreach (var item in fila.Where(i => i.Tabela == tabela && i.Operacao == "apagar"))
                if (await SubirRemocaoAsync(tabela, item.LinhaId, ct))
                    { TirarDaFila(item); enviados++; }

        return enviados;
    }

    private sealed record ItemFila(string Tabela, string LinhaId, string Operacao);

    private List<ItemFila> LerFila()
    {
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "select tabela, linha_id, operacao from pendente order by marcado_em;";

        var lista = new List<ItemFila>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(new ItemFila(r.GetString(0), r.GetString(1), r.GetString(2)));
        return lista;
    }

    private void TirarDaFila(ItemFila item)
    {
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "delete from pendente where tabela = $t and linha_id = $i;";
        cmd.Parameters.AddWithValue("$t", item.Tabela);
        cmd.Parameters.AddWithValue("$i", item.LinhaId);
        cmd.ExecuteNonQuery();
    }

    private async Task<bool> SubirGravacaoAsync(string tabela, string id, Guid empresa,
                                                CancellationToken ct)
    {
        var linha = LerLinha(tabela, id);

        // Some do local antes de subir: a remoção cuida disso, não a gravação.
        if (linha is null)
            return true;

        linha["empresa_id"] = empresa.ToString();

        try
        {
            await sessao.EnviarAsync<JsonArray>(
                HttpMethod.Post, $"/{tabela}?on_conflict=id", linha, ct,
                mesclarExistente: true);
            return true;
        }
        catch (ErroServidor e) when (e.SemConexao)
        {
            throw;   // sem internet, não adianta insistir nos próximos
        }
        catch (ErroServidor e)
        {
            _falhas.Add($"{tabela}: {e.Message}");
            return false;   // fica na fila para a próxima tentativa
        }
    }

    private async Task<bool> SubirRemocaoAsync(string tabela, string id, CancellationToken ct)
    {
        try
        {
            await sessao.EnviarAsync<JsonArray>(
                HttpMethod.Delete, $"/{tabela}?id=eq.{id}", null, ct);
            return true;
        }
        catch (ErroServidor e) when (e.SemConexao)
        {
            throw;
        }
        catch (ErroServidor e)
        {
            _falhas.Add($"{tabela}: {e.Message}");
            return false;
        }
    }

    private JsonObject? LerLinha(string tabela, string id)
    {
        var colunas = Mapa[tabela];

        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = $"select {string.Join(", ", colunas.Select(c => c.Nome))} " +
                          $"from {tabela} where id = $id;";
        cmd.Parameters.AddWithValue("$id", id);

        using var r = cmd.ExecuteReader();
        if (!r.Read())
            return null;

        var obj = new JsonObject();

        for (var i = 0; i < colunas.Length; i++)
        {
            var c = colunas[i];

            if (r.IsDBNull(i))
            {
                obj[c.Nome] = null;
                continue;
            }

            obj[c.Nome] = c.Tipo switch
            {
                Tipo.Booleano => JsonValue.Create(r.GetInt32(i) == 1),
                Tipo.Numero => JsonValue.Create(r.GetInt32(i)),

                // Vazio numa coluna de identificador é ausência de vínculo, e
                // vira nulo. Vazio numa coluna de texto é texto vazio mesmo —
                // mandar nulo faria o servidor recusar, porque lá esses campos
                // são obrigatórios com valor padrão.
                Tipo.Identificador => string.IsNullOrEmpty(r.GetString(i))
                    ? null
                    : JsonValue.Create(r.GetString(i)),

                _ => JsonValue.Create(r.GetString(i))
            };
        }

        return obj;
    }
}
