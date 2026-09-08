using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

namespace Verao.Data.Servidor;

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
            new("criado_em", Tipo.Texto), new("atualizado_em", Tipo.Texto)
        ],
        ["contato"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto), new("tipo", Tipo.Numero),
            new("papel", Tipo.Numero), new("documento", Tipo.Texto), new("email", Tipo.Texto),
            new("telefone", Tipo.Texto), new("cep", Tipo.Texto), new("logradouro", Tipo.Texto),
            new("numero", Tipo.Texto), new("complemento", Tipo.Texto), new("bairro", Tipo.Texto),
            new("cidade", Tipo.Texto), new("uf", Tipo.Texto), new("observacoes", Tipo.Texto),
            new("criado_em", Tipo.Texto), new("atualizado_em", Tipo.Texto)
        ],
        ["projeto"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto), new("codigo", Tipo.Texto),
            new("cliente", Tipo.Texto), new("contato_id", Tipo.Identificador),
            new("situacao", Tipo.Numero), new("inicio", Tipo.Texto), new("entrega", Tipo.Texto),
            new("criado_em", Tipo.Texto), new("atualizado_em", Tipo.Texto)
        ],
        ["coluna"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto),
            new("ordem", Tipo.Numero), new("conclui", Tipo.Booleano),
            new("atualizado_em", Tipo.Texto)
        ],
        ["tarefa"] =
        [
            new("id", Tipo.Identificador), new("titulo", Tipo.Texto), new("descricao", Tipo.Texto),
            new("projeto_id", Tipo.Identificador), new("membro_id", Tipo.Identificador),
            new("coluna_id", Tipo.Identificador), new("prioridade", Tipo.Numero),
            new("etapa", Tipo.Texto),
            new("prazo", Tipo.Texto), new("inicio", Tipo.Texto), new("duracao_dias", Tipo.Numero),
            new("depende_de", Tipo.Identificador), new("folga_dias", Tipo.Numero),
            new("ordem", Tipo.Numero), new("concluida_em", Tipo.Texto),
            new("criada_em", Tipo.Texto), new("atualizado_em", Tipo.Texto)
        ],
        ["checklist_item"] =
        [
            new("id", Tipo.Identificador), new("tarefa_id", Tipo.Identificador),
            new("texto", Tipo.Texto), new("feito", Tipo.Booleano), new("ordem", Tipo.Numero),
            new("atualizado_em", Tipo.Texto)
        ],
        ["registro_tempo"] =
        [
            new("id", Tipo.Identificador), new("tarefa_id", Tipo.Identificador),
            new("usuario_id", Tipo.Identificador),
            new("inicio", Tipo.Texto), new("fim", Tipo.Texto),
            new("descricao", Tipo.Texto), new("criado_em", Tipo.Texto),
            new("atualizado_em", Tipo.Texto)
        ],
        ["dia_sem_trabalho"] =
        [
            new("id", Tipo.Identificador), new("data", Tipo.Texto), new("motivo", Tipo.Texto),
            new("atualizado_em", Tipo.Texto)
        ],
        ["config"] =
        [
            new("id", Tipo.Identificador), new("chave", Tipo.Texto), new("valor", Tipo.Texto),
            new("atualizado_em", Tipo.Texto)
        ],
        ["modelo"] =
        [
            new("id", Tipo.Identificador), new("nome", Tipo.Texto),
            new("descricao", Tipo.Texto), new("criado_em", Tipo.Texto),
            new("atualizado_em", Tipo.Texto)
        ],
        ["modelo_tarefa"] =
        [
            new("id", Tipo.Identificador), new("modelo_id", Tipo.Identificador),
            new("etapa", Tipo.Texto), new("titulo", Tipo.Texto),
            new("descricao", Tipo.Texto), new("prioridade", Tipo.Numero),
            new("duracao_dias", Tipo.Numero), new("folga_dias", Tipo.Numero),
            new("depende_de", Tipo.Identificador), new("ordem", Tipo.Numero),
            new("atualizado_em", Tipo.Texto)
        ],
        ["modelo_item"] =
        [
            new("id", Tipo.Identificador), new("modelo_tarefa_id", Tipo.Identificador),
            new("texto", Tipo.Texto), new("ordem", Tipo.Numero),
            new("atualizado_em", Tipo.Texto)
        ]
    };

    /// <summary>
    /// Ordem de gravação no servidor. Tarefa depende de projeto e coluna;
    /// item de checklist depende de tarefa. Subir fora de ordem quebra as
    /// chaves estrangeiras.
    /// </summary>
    private static readonly string[] Ordem =
    [
        "coluna", "membro", "contato", "projeto", "tarefa", "checklist_item",

        // Registro de tempo aponta para tarefa, então vem depois dela.
        "registro_tempo",

        "dia_sem_trabalho", "config",

        // Modelo antes das tarefas dele, que vêm antes dos itens: a mesma
        // regra de dependência que vale para projeto e tarefa.
        "modelo", "modelo_tarefa", "modelo_item"
    ];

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
    /// Apaga o local e traz tudo do servidor. É a primeira carga do escritório,
    /// e o socorro quando a máquina ficou tempo demais sem abrir.
    /// Pendências ainda não enviadas sobem antes, para não serem perdidas.
    /// </summary>
    public async Task BaixarTudoAsync(CancellationToken ct = default)
    {
        if (Pendentes() > 0)
            await EnviarPendentesAsync(ct);

        // O relógio é lido antes da consulta, não depois: assim o intervalo se
        // sobrepõe em vez de deixar buraco. Baixar duas vezes a mesma linha não
        // custa nada; deixar uma para trás custa o dado.
        var inicio = sessao.HoraDoServidor;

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
            GravarMarco(con, tx, inicio ?? sessao.HoraDoServidor);
            tx.Commit();
        }
        finally
        {
            EsquemaEspelho.Baixando(con, false);
        }
    }

    /// <summary>O que aconteceu num ciclo de sincronismo.</summary>
    public readonly record struct Resultado(int Enviados, int Baixados, int Removidos)
    {
        /// <summary>Se nada veio de fora, a tela não precisa ser refeita.</summary>
        public bool MudouAlgo => Baixados > 0 || Removidos > 0;
    }

    /// <summary>
    /// Traz só o que mudou desde a última vez, e aplica o que foi apagado por
    /// outra pessoa. É este o caminho que roda enquanto o aplicativo está
    /// aberto — baixar tudo de minuto em minuto seria desperdício, e apagar o
    /// local antes de baixar destruiria o que ainda não subiu.
    ///
    /// Sem marco guardado, cai na carga completa: é a primeira vez.
    /// </summary>
    public async Task<Resultado> AtualizarAsync(CancellationToken ct = default)
    {
        // Sobe primeiro. O que esta máquina fez tem de chegar ao servidor
        // antes de perguntar o que mudou, senão a resposta viria sem isso.
        var enviados = await EnviarPendentesAsync(ct);

        if (LerMarco() is not { } marco)
        {
            await BaixarTudoAsync(ct);
            return new Resultado(enviados, -1, 0);
        }

        var inicio = sessao.HoraDoServidor;
        var desde = Momento(marco);

        var baixado = new Dictionary<string, JsonArray>();
        foreach (var tabela in Ordem)
        {
            var linhas = await sessao.ObterAsync<JsonArray>(
                $"/{tabela}?select=*&atualizado_em=gte.{desde}", ct);
            baixado[tabela] = linhas ?? [];
        }

        var apagadas = await sessao.ObterAsync<JsonArray>(
            $"/removido?select=tabela,linha_id&em=gte.{desde}", ct) ?? [];

        using var con = banco.Abrir();

        // O que ainda não subiu é intocável. Se a gravação desta máquina falhou
        // e ficou na fila, deixar o servidor sobrescrever apagaria o trabalho
        // de quem está na frente da tela.
        var naFila = IdsPendentes(con);

        EsquemaEspelho.Baixando(con, true);
        var baixados = 0;
        var removidos = 0;

        try
        {
            using var tx = con.BeginTransaction();

            foreach (var tabela in Ordem)
                foreach (var linha in baixado[tabela].OfType<JsonObject>())
                {
                    var id = linha["id"]?.GetValue<string>()?.ToUpperInvariant();
                    if (id is null || naFila.Contains((tabela, id)))
                        continue;

                    // A leitura pede um instante a mais do que precisaria, de
                    // propósito, para não deixar buraco entre dois ciclos. O
                    // preço é a linha da borda voltar sempre. Comparar a marca
                    // de tempo separa o que de fato mudou do que só reapareceu
                    // — senão a tela se refaria a cada minuto, sem motivo.
                    var mudou = MarcaLocal(con, tx, tabela, id)
                             != linha["atualizado_em"]?.GetValue<string>();

                    Inserir(con, tx, tabela, linha);
                    if (mudou) baixados++;
                }

            // Remoções na ordem inversa: o item de checklist sai antes da
            // tarefa, senão a chave estrangeira do banco local recusa.
            foreach (var tabela in Ordem.Reverse())
                foreach (var item in apagadas.OfType<JsonObject>())
                {
                    if (item["tabela"]?.GetValue<string>() != tabela) continue;

                    var id = item["linha_id"]?.GetValue<string>()?.ToUpperInvariant();
                    if (id is null || naFila.Contains((tabela, id))) continue;

                    removidos += Apagar(con, tx, tabela, id);
                }

            GravarMarco(con, tx, inicio ?? sessao.HoraDoServidor);
            tx.Commit();
        }
        finally
        {
            EsquemaEspelho.Baixando(con, false);
        }

        return new Resultado(enviados, baixados, removidos);
    }

    // ------------------------------------------------------- marco de leitura

    /// <summary>Formato que o PostgREST entende num filtro de data.</summary>
    private static string Momento(DateTimeOffset quando) =>
        Uri.EscapeDataString(quando.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'"));

    private DateTimeOffset? LerMarco()
    {
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "select valor from marca where chave = 'lido_ate';";

        return cmd.ExecuteScalar() is string texto
            && DateTimeOffset.TryParse(texto, null,
                   System.Globalization.DateTimeStyles.RoundtripKind, out var quando)
            ? quando
            : null;
    }

    private static void GravarMarco(SqliteConnection con, SqliteTransaction tx,
                                    DateTimeOffset? quando)
    {
        // Sem hora do servidor não se grava marco nenhum: um marco errado faz
        // a próxima leitura pular alterações, e isso não dá erro — só falta.
        if (quando is not { } q) return;

        using var cmd = con.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            insert into marca (chave, valor) values ('lido_ate', $v)
            on conflict(chave) do update set valor = excluded.valor;
            """;
        cmd.Parameters.AddWithValue("$v", q.UtcDateTime.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// A marca de tempo que esta linha já tem aqui, ou nulo se ela nem existe.
    /// O servidor devolve com fuso ("+00:00"); comparar como texto exige que os
    /// dois lados falem o mesmo formato, e é ele quem manda nos dois.
    /// </summary>
    private static string? MarcaLocal(SqliteConnection con, SqliteTransaction tx,
                                      string tabela, string id)
    {
        using var cmd = con.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"select atualizado_em from {tabela} where id = $i;";
        cmd.Parameters.AddWithValue("$i", id);

        return cmd.ExecuteScalar() as string is { Length: > 0 } m ? m : null;
    }

    private static HashSet<(string, string)> IdsPendentes(SqliteConnection con)
    {
        using var cmd = con.CreateCommand();
        cmd.CommandText = "select tabela, linha_id from pendente;";

        var conjunto = new HashSet<(string, string)>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            conjunto.Add((r.GetString(0), r.GetString(1).ToUpperInvariant()));
        return conjunto;
    }

    private static int Apagar(SqliteConnection con, SqliteTransaction tx,
                              string tabela, string id)
    {
        using var cmd = con.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"delete from {tabela} where id = $i;";
        cmd.Parameters.AddWithValue("$i", id);
        return cmd.ExecuteNonQuery();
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

        // Quem escreve a marca de tempo é o servidor, pelo relógio dele. Mandar
        // a nossa seria mandar palpite — e numa linha recém-criada aqui ela nem
        // existe ainda, o que o servidor recusa.
        linha.Remove("atualizado_em");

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
