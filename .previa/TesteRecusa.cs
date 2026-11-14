using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Verao.Data;
using Verao.Data.Servidor;

/// <summary>
/// Prova do "Pacote B": o servidor recusa de vez uma gravação, e o app desfaz, avisa e
/// segue — em vez de deixar a gravação presa na fila travando a abertura.
///
/// Usa o caminho de verdade (Repositorio -> gatilhos -> fila -> Espelho -> Sessao -> HTTP),
/// com um servidor SIMULADO no lugar da rede. Nada aqui toca o espelho do escritório, a
/// sessão guardada no computador ou o servidor real: banco e arquivo de sessão são
/// descartáveis, em %TEMP%.
/// </summary>
public static class TesteRecusa
{
    private static int _falhas;

    private static void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok    " : "FALHOU")}  {nome}{(detalhe.Length > 0 ? "  -> " + detalhe : "")}");
        if (!ok) _falhas++;
    }

    // -------------------------------------------------------- servidor simulado

    private sealed class ServidorFalso : HttpMessageHandler
    {
        public int RenovacoesDeLogin;
        public bool SemRede;
        public readonly List<string> Gravacoes = [];   // "POST tabela" / "DELETE tabela"
        public readonly Dictionary<string, List<JsonObject>> Linhas = new();

        /// <summary>(método, tabela) -> resposta de erro; nulo = aceita.</summary>
        public Func<string, string, HttpResponseMessage?>? Regra;

        public static HttpResponseMessage Erro(int status, string codigo, string mensagem) =>
            Json((HttpStatusCode)status, $"{{\"code\":\"{codigo}\",\"message\":\"{mensagem}\"}}");

        private static HttpResponseMessage Json(HttpStatusCode status, string corpo)
        {
            var r = new HttpResponseMessage(status)
            {
                Content = new StringContent(corpo, Encoding.UTF8, "application/json")
            };
            r.Headers.Date = DateTimeOffset.UtcNow;
            return r;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            if (SemRede) throw new HttpRequestException("rede caiu (simulado)");

            var caminho = req.RequestUri!.AbsolutePath;
            var consulta = req.RequestUri.Query;

            if (caminho.StartsWith("/auth/v1/token"))
            {
                if (consulta.Contains("refresh_token")) RenovacoesDeLogin++;
                return Json(HttpStatusCode.OK,
                    "{\"access_token\":\"tok\",\"refresh_token\":\"ref\",\"expires_in\":3600,"
                    + "\"user\":{\"id\":\"11111111-1111-1111-1111-111111111111\",\"email\":\"ana@teste.local\"}}");
            }

            if (caminho.EndsWith("/perfil"))
                return Json(HttpStatusCode.OK,
                    "[{\"empresa_id\":\"22222222-2222-2222-2222-222222222222\",\"admin\":false,"
                    + "\"nome\":\"Ana\",\"empresa\":{\"nome\":\"Escritório de teste\"}}]");

            // Desde o SQL 56 a conta lê a lista de escritórios dela em /participacao.
            if (caminho.EndsWith("/participacao"))
                return Json(HttpStatusCode.OK,
                    "[{\"empresa_id\":\"22222222-2222-2222-2222-222222222222\",\"admin\":false,"
                    + "\"empresa\":{\"nome\":\"Escritório de teste\"}}]");

            if (caminho.Contains("/rpc/"))
                return Json(HttpStatusCode.NotFound, "{\"code\":\"PGRST202\",\"message\":\"sem função\"}");

            var tabela = caminho[(caminho.LastIndexOf('/') + 1)..];
            Linhas.TryAdd(tabela, []);

            if (req.Method == HttpMethod.Get)
            {
                var id = consulta.Contains("id=eq.")
                    ? consulta.Split("id=eq.")[1].Split('&')[0].ToLowerInvariant() : null;
                var achadas = Linhas[tabela].Where(l => id is null
                    || string.Equals(l["id"]!.GetValue<string>(), id, StringComparison.OrdinalIgnoreCase));
                return Json(HttpStatusCode.OK, new JsonArray(achadas.Select(l => (JsonNode)l.DeepClone()).ToArray()).ToJsonString());
            }

            var metodo = req.Method.Method;
            Gravacoes.Add($"{metodo} {tabela}");

            if (Regra?.Invoke(metodo, tabela) is { } recusa)
                return recusa;

            if (req.Method == HttpMethod.Post)
            {
                var texto = await req.Content!.ReadAsStringAsync(ct);
                var linha = JsonNode.Parse(texto)!.AsObject();
                Linhas[tabela].RemoveAll(l => string.Equals(l["id"]!.GetValue<string>(),
                    linha["id"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase));
                linha["atualizado_em"] = "2026-11-13T12:00:00+00:00";
                Linhas[tabela].Add(linha);
                return Json(HttpStatusCode.Created, new JsonArray((JsonNode)linha.DeepClone()).ToJsonString());
            }

            if (req.Method == HttpMethod.Delete)
            {
                var id = consulta.Split("id=eq.")[1].Split('&')[0];
                Linhas[tabela].RemoveAll(l => string.Equals(l["id"]!.GetValue<string>(), id,
                    StringComparison.OrdinalIgnoreCase));
                return Json(HttpStatusCode.OK, "[]");
            }

            return Json(HttpStatusCode.OK, "[]");
        }
    }

    // ------------------------------------------------------------ montagem

    private sealed class Cenario : IDisposable
    {
        public required ServidorFalso Servidor { get; init; }
        public required Banco Banco { get; init; }
        public required Repositorio Repo { get; init; }
        public required Sessao Sessao { get; init; }
        public required Espelho Espelho { get; init; }
        public required string Pasta { get; init; }

        public string? Texto(string sql)
        {
            using var con = Banco.Abrir();
            using var cmd = con.CreateCommand();
            cmd.CommandText = sql;
            return cmd.ExecuteScalar() as string;
        }

        public int Contar(string tabela)
        {
            using var con = Banco.Abrir();
            using var cmd = con.CreateCommand();
            cmd.CommandText = $"select count(*) from {tabela};";
            return Convert.ToInt32(cmd.ExecuteScalar());
        }

        public string? Descricao(Guid id)
        {
            using var con = Banco.Abrir();
            using var cmd = con.CreateCommand();
            cmd.CommandText = "select descricao from custo_fixo_item where id = $id;";
            cmd.Parameters.AddWithValue("$id", id.ToString());
            return cmd.ExecuteScalar() as string;
        }

        public void Dispose()
        {
            Sessao.Dispose();
            try { Directory.Delete(Pasta, true); } catch { /* descartável */ }
        }
    }

    private static async Task<Cenario> MontarAsync(Action<Repositorio>? antes = null)
    {
        var pasta = Path.Combine(Path.GetTempPath(), $"verao-recusa-{Guid.NewGuid():N}");
        Directory.CreateDirectory(pasta);

        var banco = new Banco(Path.Combine(pasta, "espelho.db"));
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);
        var repo = new Repositorio(banco);

        var servidor = new ServidorFalso();
        var config = new ConfigServidor { Url = "http://servidor-falso.local", ChavePublica = "chave-de-teste" };
        var sessao = new Sessao(config, new GuardaSessao(Path.Combine(pasta, "sessao.dat")),
                                new HttpClient(servidor));
        await sessao.EntrarAsync("ana@teste.local", "senha-de-teste");

        // O que o teste quer deixar na fila ANTES de o Espelho existir (as "sobras").
        antes?.Invoke(repo);

        return new Cenario
        {
            Servidor = servidor, Banco = banco, Repo = repo, Sessao = sessao,
            Espelho = new Espelho(banco, sessao), Pasta = pasta
        };
    }

    // --------------------------------------------------------------- provas

    public static async Task<bool> RodarAsync()
    {
        _falhas = 0;

        // S. Mensagens de senha do servidor: o número vem do servidor, nunca de uma frase fixa.
        {
            string T(string m, string? cod = null) => ErroServidor.Da(422, cod, m).Message;
            Confere("S1 mínimo de 8 mostra 8 (não mais o 6 fixo)",
                T("Password should be at least 8 characters.").Contains("8 caracteres"), T("Password should be at least 8 characters."));
            Confere("S2 mínimo de 12 mostra 12", T("Password should be at least 12 characters.").Contains("12 caracteres"));
            Confere("S3 exigência de letra e número tem frase própria",
                T("Password should contain at least one character of each: abc, 123.").Contains("letras e números"));
            Confere("S4 senha vazada tem frase própria (por texto)",
                T("Password is known to be weak and easy to guess, please choose a different one.").Contains("vazado"));
            Confere("S5 senha vazada tem frase própria (por código)", T("qualquer coisa", "weak_password").Contains("vazado"));
            Confere("S6 e-mail ou senha incorretos continua igual", T("Invalid login credentials") == "E-mail ou senha incorretos.");
        }

        // A. Permissão negada em linha NOVA: desfaz, avisa, fila vazia, sem renovar o login.
        using (var c = await MontarAsync())
        {
            c.Servidor.Regra = (_, _) => ServidorFalso.Erro(403, "42501", "new row violates row-level security policy");
            Espelho.Recusa? avisada = null;
            c.Espelho.Recusou += r => avisada = r;

            var id = c.Repo.AdicionarCustoFixo("Linha que o servidor vai recusar");
            Confere("A0 a gravação local entrou na fila", c.Espelho.Pendentes() == 1);

            await c.Espelho.EnviarPendentesAsync();

            Confere("A1 recusa de permissão: a fila esvazia (não fica presa)", c.Espelho.Pendentes() == 0,
                    $"pendentes={c.Espelho.Pendentes()}");
            Confere("A2 a linha criada só aqui some do local", c.Contar("custo_fixo_item") == 0);
            Confere("A3 a recusa é avisada, com a tabela e o motivo",
                    avisada is { Tabela: "custo_fixo_item", Operacao: "gravar" } && avisada.Motivo.Length > 0,
                    avisada?.Motivo ?? "nenhum aviso");
            Confere("A4 o desfazer NÃO entra na fila de novo", c.Espelho.Pendentes() == 0);
            Confere("A5 nenhuma renovação de login por causa do 403 (era o 'rate limit')",
                    c.Servidor.RenovacoesDeLogin == 0, $"renovações={c.Servidor.RenovacoesDeLogin}");
            Confere("A6 só uma tentativa de gravação no servidor", c.Servidor.Gravacoes.Count == 1,
                    string.Join(", ", c.Servidor.Gravacoes));
            Confere("A7 a recusa aparece nas Recusadas da volta", c.Espelho.Recusadas.Count == 1);
            Confere("A7b o que a pessoa tinha fica guardado numa cópia (dentro do banco cifrado)",
                    c.Contar("recusa_copia") == 1
                    && (c.Texto("select linha_json from recusa_copia") ?? "").Contains("Linha que o servidor vai recusar"),
                    c.Texto("select linha_json from recusa_copia") ?? "sem cópia");

            // O que travava a abertura: com a fila limpa, recarregar tudo funciona.
            var travou = false;
            try { await c.Espelho.BaixarTudoAsync(); } catch { travou = true; }
            Confere("A8 recarregar tudo funciona depois da recusa (a abertura não trava)", !travou);

            _ = id;
        }

        // B. Recusa de ALTERAÇÃO de linha que já existe: volta ao que o servidor tem.
        using (var c = await MontarAsync())
        {
            var id = c.Repo.AdicionarCustoFixo("Original");
            await c.Espelho.EnviarPendentesAsync();                       // sobe normalmente
            Confere("B0 a linha existe no servidor", c.Servidor.Linhas["custo_fixo_item"].Count == 1);

            c.Repo.SalvarCustoFixo(new Verao.Core.Modelos.CustoFixoItem { Id = id, Descricao = "Editada sem permissão", ValorMensal = 0 });
            Confere("B1 a edição local aparece na tela", c.Descricao(id) == "Editada sem permissão");

            c.Servidor.Regra = (m, _) => m == "POST" ? ServidorFalso.Erro(403, "42501", "sem permissão") : null;
            await c.Espelho.EnviarPendentesAsync();

            Confere("B2 a edição recusada volta ao valor do servidor", c.Descricao(id) == "Original",
                    c.Descricao(id) ?? "(sumiu)");
            Confere("B3 fila vazia", c.Espelho.Pendentes() == 0);
        }

        // C. Regra do banco (chave estrangeira, 23503): também é definitiva.
        using (var c = await MontarAsync())
        {
            c.Servidor.Regra = (_, _) => ServidorFalso.Erro(409, "23503", "violates foreign key constraint");
            c.Repo.AdicionarCustoFixo("Aponta para o nada");
            await c.Espelho.EnviarPendentesAsync();
            Confere("C1 chave estrangeira recusada: desfeita e fora da fila",
                    c.Espelho.Pendentes() == 0 && c.Contar("custo_fixo_item") == 0);
        }

        // D. Servidor ainda sem a coluna (app chegou antes do SQL): NÃO pode desfazer.
        using (var c = await MontarAsync())
        {
            c.Servidor.Regra = (_, _) => ServidorFalso.Erro(400, "PGRST204", "Could not find the 'coluna_nova' column");
            c.Repo.AdicionarCustoFixo("Trabalho que não pode ser jogado fora");
            await c.Espelho.EnviarPendentesAsync();
            Confere("D1 coluna desconhecida: a alteração FICA na fila", c.Espelho.Pendentes() == 1);
            Confere("D2 e continua no local", c.Contar("custo_fixo_item") == 1);
            Confere("D3 e não é anunciada como recusa definitiva", c.Espelho.Recusadas.Count == 0);
            Confere("D3b e não guarda cópia (nada foi desfeito)", c.Contar("recusa_copia") == 0);
            Confere("D4 mas a queixa existe (a tela mostra)", c.Espelho.Falhas.Count == 1);
        }

        // E. Servidor com problema (500) ou limite de pedidos (429): tenta de novo, não desfaz.
        foreach (var (status, codigo) in new[] { (500, "XX000"), (429, "") })
            using (var c = await MontarAsync())
            {
                c.Servidor.Regra = (_, _) => ServidorFalso.Erro(status, codigo, "indisponível agora");
                c.Repo.AdicionarCustoFixo("Vai passar depois");
                await c.Espelho.EnviarPendentesAsync();
                Confere($"E {status}: fica na fila e no local, nada desfeito",
                        c.Espelho.Pendentes() == 1 && c.Contar("custo_fixo_item") == 1
                        && c.Espelho.Recusadas.Count == 0);

                c.Servidor.Regra = null;     // o servidor volta
                await c.Espelho.EnviarPendentesAsync();
                Confere($"E {status}: quando volta, sobe sozinho", c.Espelho.Pendentes() == 0
                        && c.Servidor.Linhas["custo_fixo_item"].Count == 1);
            }

        // F. Sem internet: nada é desfeito.
        using (var c = await MontarAsync())
        {
            c.Repo.AdicionarCustoFixo("Escrita sem rede");
            c.Servidor.SemRede = true;
            ErroServidor? queda = null;
            try { await c.Espelho.EnviarPendentesAsync(); } catch (ErroServidor e) { queda = e; }
            Confere("F1 sem rede: lança 'sem conexão' e não desfaz nada",
                    queda is { SemConexao: true } && c.Espelho.Pendentes() == 1 && c.Contar("custo_fixo_item") == 1);
        }

        // G. APAGAR recusado: a linha volta a existir aqui.
        using (var c = await MontarAsync())
        {
            var id = c.Repo.AdicionarCustoFixo("Tentarei apagar");
            await c.Espelho.EnviarPendentesAsync();

            c.Repo.ExcluirCustoFixo(id);
            Confere("G0 apagada no local", c.Contar("custo_fixo_item") == 0);

            c.Servidor.Regra = (m, _) => m == "DELETE" ? ServidorFalso.Erro(403, "42501", "sem permissão para apagar") : null;
            await c.Espelho.EnviarPendentesAsync();

            Confere("G1 apagar recusado: a linha volta, fila vazia",
                    c.Contar("custo_fixo_item") == 1 && c.Espelho.Pendentes() == 0
                    && c.Espelho.Recusadas is [{ Operacao: "apagar" }]);
            Confere("G2 apagar recusado: cópia guardada, sem conteúdo (a linha já não existia aqui)",
                    c.Contar("recusa_copia") == 1 && c.Texto("select linha_json from recusa_copia") is null);
        }

        // H. Sobras de antes: retidas, não sobem, e a pessoa escolhe.
        foreach (var escolha in new[] { "enviar", "descartar" })
            using (var c = await MontarAsync(repo =>
                repo.AdicionarCustoFixo("Feita ontem, sem internet")))   // fica na fila antes do Espelho
            {
                var n = c.Espelho.SegurarSobras();
                Confere($"H1[{escolha}] a fila de antes é reconhecida e retida", n == 1 && c.Espelho.SobrasParaDecidir == 1);
                Confere($"H2[{escolha}] retido não conta como pendente (o vigia não insiste)", c.Espelho.Pendentes() == 0);

                await c.Espelho.EnviarPendentesAsync();
                Confere($"H3[{escolha}] retido NÃO sobe sozinho", c.Servidor.Gravacoes.Count == 0);

                var apagou = false;
                try { await c.Espelho.BaixarTudoAsync(); } catch (InvalidOperationException) { apagou = true; }
                Confere($"H4[{escolha}] recarregar tudo é impedido enquanto espera decisão (e nada é apagado)",
                        apagou && c.Contar("custo_fixo_item") == 1);

                // Uma alteração nova, feita depois da abertura, sobe normalmente.
                c.Repo.AdicionarCustoFixo("Feita agora");
                await c.Espelho.EnviarPendentesAsync();
                Confere($"H5[{escolha}] o que a pessoa faz DEPOIS sobe normalmente",
                        c.Servidor.Gravacoes.Count == 1 && c.Espelho.Pendentes() == 0);

                if (escolha == "enviar")
                {
                    c.Espelho.LiberarSobras();
                    await c.Espelho.EnviarPendentesAsync();
                    Confere("H6[enviar] depois de 'enviar', a sobra sobe",
                            c.Servidor.Linhas["custo_fixo_item"].Count == 2 && c.Espelho.SobrasParaDecidir == 0);
                }
                else
                {
                    await c.Espelho.DescartarSobrasAsync();
                    Confere("H6[descartar] 'descartar': a sobra some do local e do servidor nunca a recebe",
                            c.Contar("custo_fixo_item") == 1 && c.Servidor.Linhas["custo_fixo_item"].Count == 1
                            && c.Espelho.SobrasParaDecidir == 0 && c.Espelho.Pendentes() == 0);
                }
            }

        Console.WriteLine(_falhas == 0 ? "TODOS OS CASOS PASSARAM" : $"{_falhas} CASO(S) FALHARAM");
        return _falhas == 0;
    }
}
