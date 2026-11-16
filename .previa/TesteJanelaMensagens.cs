using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Verao.App.ViewModels;
using Verao.Core.Modelos;
using Verao.Data;
using Verao.Data.Servidor;

/// <summary>
/// A janela de 90 dias das mensagens (N1.7): o computador guarda só os últimos 90 dias de conversa; o resto fica no
/// servidor e vem quando a pessoa pede "Ver mensagens mais antigas". Servidor simulado, banco descartável em %TEMP%.
/// O que se prova aqui: o que desce e o que não desce, o pedido que o aplicativo faz, a ordem na tela, que o que veio
/// sob demanda NÃO entra na fila de envio, que a poda tira o velho mas nunca o que ainda não subiu, e a falha de rede.
/// </summary>
public static class TesteJanelaMensagens
{
    private static int _falhas;

    private static void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok    " : "FALHOU")}  {nome}{(detalhe.Length > 0 ? "  -> " + detalhe : "")}");
        if (!ok) _falhas++;
    }

    private static readonly DateTimeOffset Hoje = new(2026, 11, 16, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Eu = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Caio = Guid.Parse("c0000000-0000-0000-0000-000000000002");
    private static readonly Guid ProjetoA = Guid.Parse("a0000000-0000-0000-0000-00000000000a");
    private static readonly Guid ProjetoB = Guid.Parse("b0000000-0000-0000-0000-00000000000b");
    private static readonly Guid Tarefa = Guid.Parse("7a000000-0000-0000-0000-0000000000a1");

    private sealed class ServidorFalso : HttpMessageHandler
    {
        public readonly List<JsonObject> Mensagens = [];
        public readonly List<string> Pedidos = [];   // "GET /tabela?consulta"
        public bool SemRede;
        public bool RecusarGravacao;                 // 503 em toda gravação: o que sobe fica na fila

        private static HttpResponseMessage Json(HttpStatusCode status, string corpo)
        {
            var r = new HttpResponseMessage(status) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") };
            r.Headers.Date = DateTimeOffset.UtcNow;
            return r;
        }

        public void Por(string escopo, Guid? alvo, DateTimeOffset criada, string texto)
        {
            var id = Guid.NewGuid().ToString();
            var quando = criada.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff") + "+00:00";
            Mensagens.Add(new JsonObject
            {
                ["id"] = id, ["escopo"] = escopo,
                ["projeto_id"] = escopo == "projeto" ? alvo?.ToString() : null,
                ["tarefa_id"] = escopo == "tarefa" ? alvo?.ToString() : null,
                ["autor_id"] = Caio.ToString(), ["texto"] = texto, ["mencoes"] = "", ["apagada"] = false,
                ["criada_em"] = quando, ["editada_em"] = null, ["atualizado_em"] = quando,
            });
        }

        private static string? Valor(string consulta, string campo, string operador)
        {
            foreach (var parte in consulta.TrimStart('?').Split('&'))
            {
                var par = parte.Split('=', 2);
                if (par.Length == 2 && par[0] == campo && par[1].StartsWith(operador + "."))
                    return Uri.UnescapeDataString(par[1][(operador.Length + 1)..]);
            }
            return null;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            if (SemRede) throw new HttpRequestException("rede caiu (simulado)");

            var caminho = req.RequestUri!.AbsolutePath;
            var consulta = req.RequestUri.Query;

            if (caminho.StartsWith("/auth/v1/token"))
                return Task.FromResult(Json(HttpStatusCode.OK,
                    "{\"access_token\":\"t\",\"refresh_token\":\"r\",\"expires_in\":3600,\"user\":{\"id\":\"11111111-1111-1111-1111-111111111111\",\"email\":\"ana@teste.local\"}}"));
            if (caminho.EndsWith("/perfil"))
                return Task.FromResult(Json(HttpStatusCode.OK,
                    "[{\"empresa_id\":\"22222222-2222-2222-2222-222222222222\",\"admin\":false,\"nome\":\"Ana\",\"empresa\":{\"nome\":\"Escritório de teste\"}}]"));
            if (caminho.EndsWith("/participacao"))
                return Task.FromResult(Json(HttpStatusCode.OK,
                    "[{\"empresa_id\":\"22222222-2222-2222-2222-222222222222\",\"admin\":false,\"empresa\":{\"nome\":\"Escritório de teste\"}}]"));
            if (caminho.Contains("/rpc/"))
                return Task.FromResult(Json(HttpStatusCode.NotFound, "{\"code\":\"PGRST202\",\"message\":\"sem função\"}"));

            var tabela = caminho[(caminho.LastIndexOf('/') + 1)..];

            if (req.Method != HttpMethod.Get)
            {
                Pedidos.Add($"{req.Method.Method} /{tabela}");
                return Task.FromResult(RecusarGravacao
                    ? Json(HttpStatusCode.ServiceUnavailable, "{\"code\":\"503\",\"message\":\"fora do ar (simulado)\"}")
                    : Json(HttpStatusCode.Created, "[]"));
            }

            Pedidos.Add($"GET /{tabela}{Uri.UnescapeDataString(consulta)}");
            if (tabela != "mensagem") return Task.FromResult(Json(HttpStatusCode.OK, "[]"));

            IEnumerable<JsonObject> achadas = Mensagens;
            if (Valor(consulta, "escopo", "eq") is { } escopo) achadas = achadas.Where(m => (string?)m["escopo"] == escopo);
            if (Valor(consulta, "projeto_id", "eq") is { } p) achadas = achadas.Where(m => (string?)m["projeto_id"] == p);
            if (Valor(consulta, "tarefa_id", "eq") is { } t) achadas = achadas.Where(m => (string?)m["tarefa_id"] == t);
            if (Valor(consulta, "criada_em", "gte") is { } de) achadas = achadas.Where(m => Quando(m, "criada_em") >= DateTimeOffset.Parse(de));
            if (Valor(consulta, "criada_em", "lt") is { } ate) achadas = achadas.Where(m => Quando(m, "criada_em") < DateTimeOffset.Parse(ate));
            if (Valor(consulta, "atualizado_em", "gte") is { } desde) achadas = achadas.Where(m => Quando(m, "atualizado_em") >= DateTimeOffset.Parse(desde));
            if (consulta.Contains("order=criada_em.desc")) achadas = achadas.OrderByDescending(m => Quando(m, "criada_em"));
            if (Valor(consulta, "limit", "") is null && consulta.Contains("limit="))
            {
                var n = int.Parse(consulta.Split("limit=")[1].Split('&')[0]);
                achadas = achadas.Take(n);
            }

            return Task.FromResult(Json(HttpStatusCode.OK,
                new JsonArray(achadas.Select(m => (JsonNode)m.DeepClone()).ToArray()).ToJsonString()));
        }

        private static DateTimeOffset Quando(JsonObject m, string campo) => DateTimeOffset.Parse((string)m[campo]!);
    }

    private static int Contar(Banco banco, string sql)
    {
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public static async Task<bool> RodarAsync()
    {
        _falhas = 0;

        var pasta = Path.Combine(Path.GetTempPath(), $"verao-janela-{Guid.NewGuid():N}");
        Directory.CreateDirectory(pasta);
        try
        {
            var servidor = new ServidorFalso();
            // Dentro da janela (o corte é 18/08/2026): 1, 10 e 80 dias atrás. Fora: 100, 120, 150, 200 e 300.
            foreach (var dias in new[] { 1, 10, 80 }) servidor.Por("geral", null, Hoje.AddDays(-dias), $"recente há {dias} dias");
            foreach (var dias in new[] { 100, 120, 150, 200, 300 }) servidor.Por("geral", null, Hoje.AddDays(-dias), $"velha há {dias} dias");
            servidor.Por("projeto", ProjetoA, Hoje.AddDays(-5), "projeto A recente");
            servidor.Por("projeto", ProjetoA, Hoje.AddDays(-110), "projeto A velha 1");
            servidor.Por("projeto", ProjetoA, Hoje.AddDays(-130), "projeto A velha 2");
            servidor.Por("projeto", ProjetoB, Hoje.AddDays(-120), "projeto B velha (de outra conversa)");
            servidor.Por("tarefa", Tarefa, Hoje.AddDays(-2), "tarefa recente");
            servidor.Por("tarefa", Tarefa, Hoje.AddDays(-140), "tarefa velha");

            var banco = new Banco(Path.Combine(pasta, "espelho.db"));
            using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);
            var repo = new Repositorio(banco);
            var config = new ConfigServidor { Url = "http://servidor-falso.local", ChavePublica = "chave-de-teste" };
            using var sessao = new Sessao(config, new GuardaSessao(Path.Combine(pasta, "sessao.dat")), new HttpClient(servidor));
            await sessao.EntrarAsync("ana@teste.local", "senha-de-teste");

            var espelho = new Espelho(banco, sessao) { Relogio = () => Hoje };

            // ------------------------------------------------------------ J1. a primeira carga traz só a janela
            await espelho.BaixarTudoAsync();
            Confere("J1 a carga completa traz só o que tem até 90 dias (3 do chat + 1 do projeto A + 1 da tarefa)",
                Contar(banco, "select count(*) from mensagem;") == 5,
                Contar(banco, "select count(*) from mensagem;").ToString());
            Confere("J2 o pedido de mensagens leva o corte em 18/08/2026 (hoje menos 90 dias)",
                servidor.Pedidos.Any(p => p.StartsWith("GET /mensagem") && p.Contains("criada_em=gte.2026-08-18T12:00:00")));
            Confere("J3 as outras tabelas NÃO levam filtro de data (a janela é só da conversa)",
                servidor.Pedidos.Where(p => p.StartsWith("GET /") && !p.StartsWith("GET /mensagem")).All(p => !p.Contains("criada_em")));
            Confere("J4 nada do que desceu entrou na fila de envio", Contar(banco, "select count(*) from pendente;") == 0);

            // ------------------------------------------------------------ J5. "Ver mensagens mais antigas" busca no servidor
            ConversaViewModel.BuscadorDeAntigas = (c, antes) => espelho.BaixarMensagensAntigasAsync(c, antes);
            var chat = new ConversaViewModel(repo, Eu, Conversa.Geral, "Conversa", "");
            Confere("J5 o chat mostra as 3 recentes e oferece buscar as antigas", chat.Itens.Count == 3 && chat.TemMaisAntigas);

            var antesDosPedidos = servidor.Pedidos.Count;
            await chat.MostrarMaisAntigasCommand.ExecuteAsync(null);
            var pedidoAntigas = servidor.Pedidos.Skip(antesDosPedidos).FirstOrDefault(p => p.StartsWith("GET /mensagem")) ?? "";
            Confere("J6 o pedido é só da conversa geral, só do que é mais velho que a mais antiga daqui, com microssegundos",
                pedidoAntigas.Contains("escopo=eq.geral") && !pedidoAntigas.Contains("projeto_id")
                && System.Text.RegularExpressions.Regex.IsMatch(pedidoAntigas, @"criada_em=lt\.\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{6}Z")
                && pedidoAntigas.Contains("order=criada_em.desc"), pedidoAntigas);
            Confere("J7 vieram as 5 velhas: agora são 8 na tela", chat.Itens.Count == 8, chat.Itens.Count.ToString());
            Confere("J8 na ordem certa: da mais velha para a mais nova, e as velhas ficam ANTES das recentes",
                chat.Itens.Select(i => i.Mensagem.CriadaEm).SequenceEqual(chat.Itens.Select(i => i.Mensagem.CriadaEm).OrderBy(d => d))
                && chat.Itens[0].Texto == "velha há 300 dias" && chat.Itens[^1].Texto == "recente há 1 dias",
                string.Join(" | ", chat.Itens.Select(i => i.Texto)));
            Confere("J9 menos que uma página veio: o histórico acabou, o botão some", !chat.TemMaisAntigas);
            Confere("J10 o que veio sob demanda NÃO entrou na fila de envio (os gatilhos ficaram desligados)",
                Contar(banco, "select count(*) from pendente;") == 0);

            var pedidosAntes = servidor.Pedidos.Count;
            await chat.MostrarMaisAntigasCommand.ExecuteAsync(null);
            Confere("J11 pedir de novo com o histórico acabado não vai ao servidor", servidor.Pedidos.Count == pedidosAntes);

            // ------------------------------------------------------------ J12. a conversa de projeto busca só a do projeto
            var projeto = new ConversaViewModel(repo, Eu, Conversa.DoProjeto(ProjetoA), "Projeto A", "");
            Confere("J12 a conversa do projeto A mostra a recente e oferece as antigas", projeto.Itens.Count == 1 && projeto.TemMaisAntigas);
            antesDosPedidos = servidor.Pedidos.Count;
            await projeto.MostrarMaisAntigasCommand.ExecuteAsync(null);
            var pedidoProjeto = servidor.Pedidos.Skip(antesDosPedidos).First(p => p.StartsWith("GET /mensagem"));
            Confere("J13 vieram as 2 velhas DO PROJETO A, e a do projeto B ficou onde estava",
                projeto.Itens.Count == 3 && pedidoProjeto.Contains($"projeto_id=eq.{ProjetoA:D}")
                && Contar(banco, $"select count(*) from mensagem where projeto_id = '{ProjetoB.ToString().ToUpperInvariant()}';") == 0,
                pedidoProjeto);

            // ------------------------------------------------------------ J14. sem internet: avisa e não muda nada
            var semRede = new ConversaViewModel(repo, Eu, Conversa.DaTarefa(Tarefa), "Tarefa", "");
            var itensAntes = semRede.Itens.Count;
            servidor.SemRede = true;
            await semRede.MostrarMaisAntigasCommand.ExecuteAsync(null);
            servidor.SemRede = false;
            Confere("J14 sem rede: um recado claro, nenhuma mensagem some ou aparece, e o botão continua lá para tentar de novo",
                semRede.Recado.Contains("conexão") && semRede.TemMaisAntigas && semRede.Itens.Count == itensAntes && itensAntes == 1);

            // ------------------------------------------------------------ J15. a poda, na próxima execução
            // Uma mensagem velha que a pessoa escreveu e que AINDA NÃO SUBIU não pode ser podada: seria perder o trabalho dela.
            servidor.RecusarGravacao = true;
            using (var con = banco.Abrir())
            using (var cmd = con.CreateCommand())
            {
                cmd.CommandText = """
                    INSERT INTO mensagem (id, escopo, autor_id, texto, mencoes, apagada, criada_em)
                    VALUES ($id, 'geral', $a, 'minha, velha e ainda na fila', '', 0, $c);
                    """;
                cmd.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
                cmd.Parameters.AddWithValue("$a", Eu.ToString());
                cmd.Parameters.AddWithValue("$c", Hoje.AddDays(-200).ToString("o"));
                cmd.ExecuteNonQuery();
            }
            var antesDaPoda = Contar(banco, "select count(*) from mensagem;");

            var proximaExecucao = new Espelho(banco, sessao) { Relogio = () => Hoje };   // outra execução: ainda não podou
            await proximaExecucao.AtualizarAsync();
            var restantes = Contar(banco, "select count(*) from mensagem;");
            Confere("J15 a poda tira as velhas que vieram sob demanda (sobram as 5 da janela + a minha ainda não enviada)",
                restantes == 6 && Contar(banco, "select count(*) from mensagem where texto = 'minha, velha e ainda na fila';") == 1,
                $"{antesDaPoda} -> {restantes}");
            Confere("J16 a minha mensagem velha continua na fila de envio (nada se perdeu)",
                Contar(banco, "select count(*) from pendente where tabela = 'mensagem';") == 1);

            servidor.RecusarGravacao = false;
            var ciclo2 = servidor.Pedidos.Count;
            await proximaExecucao.AtualizarAsync();
            Confere("J17 a poda roda uma vez por execução, não a cada volta", Contar(banco, "select count(*) from mensagem;") == 6);
        }
        finally
        {
            ConversaViewModel.BuscadorDeAntigas = null;
            try { Directory.Delete(pasta, true); } catch { /* descartável */ }
        }

        Console.WriteLine(_falhas == 0 ? "\nTODOS OS CASOS PASSARAM" : $"\n{_falhas} CASO(S) FALHARAM");
        return _falhas == 0;
    }
}
