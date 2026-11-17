using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Verao.Data.Servidor;

/// <summary>
/// Fica ouvindo o servidor e avisa assim que alguma coisa muda no escritório.
///
/// O aviso é só um toque no ombro: ele diz "mexeram em tarefa", nada mais.
/// Quem busca o dado continua sendo o <see cref="Espelho"/>, que passa pelas
/// regras de acesso do banco. Essa separação é de propósito — se um aviso
/// chegasse de outro escritório, o pior que aconteceria seria uma consulta à
/// toa, nunca um dado alheio na tela.
///
/// A conexão cai: máquina dorme, Wi-Fi oscila, o servidor reinicia. Por isso
/// ela se refaz sozinha, com espera crescente, e por isso o ciclo periódico do
/// aplicativo continua existindo. Conexão caída não avisa que caiu.
/// </summary>
public sealed class TempoReal(ConfigServidor config, Sessao sessao) : IDisposable
{
    /// <summary>Tabelas cujo movimento interessa. "removido" cobre as exclusões.</summary>
    private static readonly string[] Tabelas =
    [
        "membro", "contato", "projeto", "coluna", "tarefa",
        "checklist_item", "registro_tempo", "dia_sem_trabalho", "config",
        "removido", "bloqueio",
        // Sem isto, uma resposta nova do Briefing público só seria percebida
        // no próximo ciclo de segurança (até 5 minutos) — a pasta e o
        // download automáticos (AcompanhamentoBriefingViewModel.ProcessarLeadsAutomaticamenteAsync)
        // ficariam parecendo lentos por um motivo que não é deles.
        "briefing_resposta", "lead_crm",
        // A conversa. Fora desta lista, mensagem nova só chegava na volta de segurança (5 minutos), que é o contrário do que
        // um chat precisa. (O marcador de leitura, leitura_conversa, é só da própria pessoa e não precisa de aviso.)
        "mensagem"
    ];

    /// <summary>As tabelas cujo movimento o aplicativo percebe na hora (para as provas conferirem a lista).</summary>
    public static IReadOnlyList<string> TabelasEscutadas => Tabelas;

    /// <summary>Nome da tabela que se mexeu.</summary>
    public event Action<string>? Mudou;

    /// <summary>Verdadeiro quando a escuta está de pé.</summary>
    public event Action<bool>? Conexao;

    public bool Ligado { get; private set; }

    private CancellationTokenSource? _parada;
    private ClientWebSocket? _soquete;
    private int _referencia;

    private const string Canal = "realtime:gea";

    /// <summary>
    /// O canal PRÓPRIO do escritório (servidor/59): o servidor transmite nele quando uma mensagem nasce ou muda, e só quem
    /// participa do escritório consegue ouvir. Existe porque o aviso do canal de cima (postgres_changes) passa pelas regras de
    /// acesso, que decidem o escritório pelo cabeçalho X-Empresa — e o Realtime não tem cabeçalho, então quem está em DOIS ou
    /// mais escritórios não recebia aviso nenhum. Neste canal nada depende de cabeçalho.
    /// </summary>
    public static string CanalDoEscritorio(Guid empresa) => $"realtime:empresa:{empresa:D}";

    /// <summary>A mensagem que entra no canal privado do escritório (a regra de quem pode ouvir mora no servidor).</summary>
    public static JsonObject EntradaDoCanalDoEscritorio(Guid empresa, string token, string referencia) => new()
    {
        ["topic"] = CanalDoEscritorio(empresa),
        ["event"] = "phx_join",
        ["ref"] = referencia,
        ["payload"] = new JsonObject
        {
            ["config"] = new JsonObject
            {
                ["private"] = true,
                ["broadcast"] = new JsonObject { ["self"] = false, ["ack"] = false },
                ["presence"] = new JsonObject { ["key"] = "" },
                ["postgres_changes"] = new JsonArray()
            },
            ["access_token"] = token
        }
    };

    /// <summary>
    /// De qual tabela é o aviso que chegou, venha ele do canal de cima (postgres_changes) ou do canal do escritório
    /// (broadcast). Nulo para tudo o que não é aviso (resposta de entrada, batida de vida...).
    /// </summary>
    public static string? TabelaDoAviso(string texto)
    {
        JsonObject? m;
        try { m = JsonNode.Parse(texto)?.AsObject(); }
        catch (JsonException) { return null; }

        return m?["event"]?.GetValue<string>() switch
        {
            "postgres_changes" => m["payload"]?["data"]?["table"]?.GetValue<string>(),
            "broadcast" when m["payload"]?["event"]?.GetValue<string>() == "mudou"
                => m["payload"]?["payload"]?["tabela"]?.GetValue<string>(),
            _ => null,
        };
    }

    public void Comecar()
    {
        if (_parada is not null) return;

        _parada = new CancellationTokenSource();
        _ = Task.Run(() => LacoAsync(_parada.Token));
    }

    /// <summary>
    /// Uma volta por conexão. Sai quando o aplicativo fecha; a qualquer outro
    /// motivo, espera e tenta de novo — dobrando a espera até meio minuto,
    /// para não martelar um servidor que já está com problema.
    /// </summary>
    private async Task LacoAsync(CancellationToken ct)
    {
        var espera = TimeSpan.FromSeconds(2);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await UmaConexaoAsync(ct);
                espera = TimeSpan.FromSeconds(2);   // deu certo: recomeça curta
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex_)
            {
                global::Verao.Data.Registro.Erro("TempoReal", ex_);
                // Silêncio de propósito: queda é rotina aqui, e o aplicativo
                // continua funcionando pelo ciclo periódico.
            }

            Avisar(false);

            if (ct.IsCancellationRequested) return;

            try { await Task.Delay(espera, ct); }
            catch (OperationCanceledException) { return; }

            espera = TimeSpan.FromSeconds(Math.Min(30, espera.TotalSeconds * 2));
        }
    }

    private async Task UmaConexaoAsync(CancellationToken ct)
    {
        var token = await sessao.TokenValidoAsync(ct);
        if (token is null) throw new InvalidOperationException("Sem sessão.");

        using var soquete = new ClientWebSocket();
        _soquete = soquete;

        var endereco = $"{config.UrlTempoReal}?apikey={config.ChavePublica}&vsn=1.0.0";
        await soquete.ConnectAsync(new Uri(endereco), ct);

        await EntrarNoCanalAsync(soquete, token, ct);

        using var interno = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var batida = Task.Run(() => BaterAsync(soquete, interno.Token), interno.Token);

        try
        {
            await OuvirAsync(soquete, ct);
        }
        finally
        {
            await interno.CancelAsync();
            try { await batida; } catch { /* já está encerrando */ }
            _soquete = null;
        }
    }

    private async Task EntrarNoCanalAsync(ClientWebSocket soquete, string token,
                                          CancellationToken ct)
    {
        var mudancas = new JsonArray();
        foreach (var t in Tabelas)
            mudancas.Add(new JsonObject
            {
                ["event"] = "*",
                ["schema"] = "public",
                ["table"] = t
            });

        var entrada = new JsonObject
        {
            ["topic"] = Canal,
            ["event"] = "phx_join",
            ["ref"] = (++_referencia).ToString(),
            ["payload"] = new JsonObject
            {
                ["config"] = new JsonObject
                {
                    ["postgres_changes"] = mudancas,
                    ["broadcast"] = new JsonObject { ["self"] = false },
                    ["presence"] = new JsonObject { ["key"] = "" }
                },
                // Sem isto o servidor não sabe quem está ouvindo, e as regras
                // de acesso não teriam como filtrar coisa nenhuma.
                ["access_token"] = token
            }
        };

        await EnviarAsync(soquete, entrada, ct);

        // Além do canal de cima, o do escritório em que se está trabalhando. Se o servidor ainda não tem o SQL 59, a entrada
        // é recusada em silêncio e o canal de cima continua valendo (para quem tem um escritório só, nada se perde).
        if (sessao.EmpresaId is { } empresa)
            await EnviarAsync(soquete, EntradaDoCanalDoEscritorio(empresa, token, (++_referencia).ToString()), ct);
    }

    /// <summary>
    /// Batida de vida a cada 25 segundos. O servidor derruba quem fica calado,
    /// e a credencial é renovada na mesma volta: ela vence em uma hora, e a
    /// conexão dura mais que isso.
    /// </summary>
    private async Task BaterAsync(ClientWebSocket soquete, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && soquete.State == WebSocketState.Open)
        {
            await Task.Delay(TimeSpan.FromSeconds(25), ct);
            if (ct.IsCancellationRequested) return;

            await EnviarAsync(soquete, new JsonObject
            {
                ["topic"] = "phoenix",
                ["event"] = "heartbeat",
                ["ref"] = (++_referencia).ToString(),
                ["payload"] = new JsonObject()
            }, ct);

            if (await sessao.TokenValidoAsync(ct) is { } novo)
            {
                var canais = new List<string> { Canal };
                if (sessao.EmpresaId is { } empresa) canais.Add(CanalDoEscritorio(empresa));

                foreach (var canal in canais)
                    await EnviarAsync(soquete, new JsonObject
                    {
                        ["topic"] = canal,
                        ["event"] = "access_token",
                        ["ref"] = (++_referencia).ToString(),
                        ["payload"] = new JsonObject { ["access_token"] = novo }
                    }, ct);
            }
        }
    }

    private async Task OuvirAsync(ClientWebSocket soquete, CancellationToken ct)
    {
        var espaco = new byte[16 * 1024];
        var acumulado = new StringBuilder();

        while (!ct.IsCancellationRequested && soquete.State == WebSocketState.Open)
        {
            var pedaco = await soquete.ReceiveAsync(espaco, ct);

            if (pedaco.MessageType == WebSocketMessageType.Close)
                return;

            acumulado.Append(Encoding.UTF8.GetString(espaco, 0, pedaco.Count));

            // Mensagem grande chega em pedaços; só dá para ler quando fecha.
            if (!pedaco.EndOfMessage) continue;

            var texto = acumulado.ToString();
            acumulado.Clear();

            Interpretar(texto);
        }
    }

    private void Interpretar(string texto)
    {
        JsonObject? m;
        try { m = JsonNode.Parse(texto)?.AsObject(); }
        catch (JsonException) { return; }

        if (m is null) return;

        var evento = m["event"]?.GetValue<string>();

        // A entrada no canal foi aceita: daqui em diante estamos ouvindo.
        if (evento == "phx_reply"
            && m["payload"]?["status"]?.GetValue<string>() == "ok"
            && m["topic"]?.GetValue<string>() == Canal)
        {
            Avisar(true);
            return;
        }

        if (TabelaDoAviso(texto) is { } tabela) Mudou?.Invoke(tabela);
    }

    private static Task EnviarAsync(ClientWebSocket soquete, JsonObject mensagem,
                                    CancellationToken ct) =>
        soquete.SendAsync(Encoding.UTF8.GetBytes(mensagem.ToJsonString()),
                          WebSocketMessageType.Text, true, ct);

    private void Avisar(bool ligado)
    {
        if (Ligado == ligado) return;

        Ligado = ligado;
        Conexao?.Invoke(ligado);
    }

    public void Dispose()
    {
        _parada?.Cancel();
        _parada?.Dispose();
        _parada = null;

        try { _soquete?.Abort(); } catch { /* já foi */ }
        _soquete = null;

        // Quem desligou fomos nós; o laço nem chega a perceber a queda. Sem
        // dizer isto aqui, a escuta continuaria se declarando ligada depois de
        // encerrada — e a tela acreditaria.
        Avisar(false);
    }
}
