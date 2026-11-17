using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Verao.App.ViewModels;
using Verao.App.Views;
using Verao.Data.Servidor;

/// <summary>
/// Uma conta em mais de um escritório (servidor/56), do lado do aplicativo. Um servidor simulado se comporta como
/// o de verdade: só devolve dado de um escritório se o pedido trouxer o aviso <c>X-Empresa</c> E a conta participar
/// dele. Prova: que NENHUM pedido de dado sai antes de a pessoa escolher, que depois TODO pedido leva o escritório
/// certo, a escolha na tela de entrada, o "trocar", o papel por escritório e a volta ao jeito antigo quando o
/// servidor ainda não tem o SQL 56. O SQL em si é provado em servidor/teste_multi_escritorio.py.
/// </summary>
public static class TesteMultiEscritorio
{
    private static int _falhas;

    private static void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok    " : "FALHOU")}  {nome}{(detalhe.Length > 0 ? "  -> " + detalhe : "")}");
        if (!ok) _falhas++;
    }

    private const string Usuario = "11111111-1111-1111-1111-111111111111";
    private const string E1 = "aaaaaaaa-0000-0000-0000-000000000001";
    private const string E2 = "bbbbbbbb-0000-0000-0000-000000000002";
    private const string E3 = "cccccccc-0000-0000-0000-000000000003";

    private sealed class Participacao(string empresa, string nome, bool admin)
    {
        public string Empresa = empresa; public string Nome = nome; public bool Admin = admin;
    }

    /// <summary>O servidor de mentira: conhece as participações da conta e confere o aviso de escritório.</summary>
    private sealed class Servidor : HttpMessageHandler
    {
        public readonly List<Participacao> Participacoes = [];
        public bool SemTabelaParticipacao;     // simula servidor sem o SQL 56
        public readonly List<(string Caminho, string? Aviso)> Pedidos = [];

        private static HttpResponseMessage Json(HttpStatusCode status, string corpo)
        {
            var r = new HttpResponseMessage(status) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") };
            r.Headers.Date = DateTimeOffset.UtcNow;
            return r;
        }

        private Participacao? Ativa(string? aviso) =>
            aviso is not null ? Participacoes.FirstOrDefault(p => p.Empresa == aviso)
            : Participacoes.Count == 1 ? Participacoes[0] : null;   // sem aviso: só vale com um escritório

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            var caminho = req.RequestUri!.AbsolutePath;
            var consulta = req.RequestUri.Query;
            string? aviso = req.Headers.TryGetValues("X-Empresa", out var v) ? v.FirstOrDefault() : null;
            Pedidos.Add((caminho + consulta, aviso));

            HttpResponseMessage R(string corpo) => Json(HttpStatusCode.OK, corpo);

            if (caminho.StartsWith("/auth/v1/token"))
                return Task.FromResult(R($"{{\"access_token\":\"tok\",\"refresh_token\":\"ref\",\"expires_in\":3600,\"user\":{{\"id\":\"{Usuario}\",\"email\":\"ana@teste.local\"}}}}"));

            if (caminho.EndsWith("/perfil"))
            {
                var primeira = Participacoes.FirstOrDefault();
                return Task.FromResult(primeira is null ? R("[]") :
                    R($"[{{\"empresa_id\":\"{primeira.Empresa}\",\"admin\":{(primeira.Admin ? "true" : "false")},\"nome\":\"Ana\",\"empresa\":{{\"nome\":\"{primeira.Nome}\"}}}}]"));
            }

            if (caminho.EndsWith("/participacao"))
            {
                if (SemTabelaParticipacao)
                    return Task.FromResult(Json(HttpStatusCode.NotFound, "{\"code\":\"PGRST205\",\"message\":\"sem tabela\"}"));

                if (consulta.Contains("usuario_id=eq."))   // as próprias participações: não precisa de aviso
                    return Task.FromResult(R("[" + string.Join(",", Participacoes.Select(p =>
                        $"{{\"empresa_id\":\"{p.Empresa}\",\"admin\":{(p.Admin ? "true" : "false")},\"empresa\":{{\"nome\":\"{p.Nome}\"}}}}")) + "]"));

                // os colegas do escritório ATIVO: sem o aviso certo, nada
                var alvo = consulta.Split("empresa_id=eq.").ElementAtOrDefault(1)?.Split('&')[0];
                return Task.FromResult(alvo is not null && Ativa(aviso)?.Empresa == alvo
                    ? R($"[{{\"usuario_id\":\"{Usuario}\",\"admin\":{(Ativa(aviso)!.Admin ? "true" : "false")},\"perfil\":{{\"nome\":\"Ana\"}}}}]")
                    : R("[]"));
            }

            if (caminho.EndsWith("/membro"))
                return Task.FromResult(Ativa(aviso) is { } a ? R($"[{{\"nome\":\"Ana em {a.Nome}\"}}]") : R("[]"));

            if (caminho.EndsWith("/contato"))
                return Task.FromResult(Ativa(aviso) is { } c ? R($"[{{\"nome\":\"Contato de {c.Nome}\"}}]") : R("[]"));

            if (caminho.EndsWith("/rpc/aceitar_convite"))
            {
                // Aceitar convite só ACRESCENTA uma participação: o que a conta já tinha continua.
                Participacoes.Add(new Participacao(E2, "Escritório Dois", false));
                return Task.FromResult(R($"\"{E2}\""));
            }

            if (caminho.EndsWith("/rpc/criar_empresa"))
            {
                Participacoes.Add(new Participacao(E3, "Escritório Novo", true));
                return Task.FromResult(R($"\"{E3}\""));
            }

            return Task.FromResult(R("[]"));
        }
    }

    private static Sessao NovaSessao(Servidor servidor)
    {
        var pasta = Path.Combine(Path.GetTempPath(), $"verao-multi-{Guid.NewGuid():N}");
        Directory.CreateDirectory(pasta);
        var config = new ConfigServidor { Url = "http://servidor-falso.local", ChavePublica = "chave-de-teste" };
        return new Sessao(config, new GuardaSessao(Path.Combine(pasta, "sessao.dat")), new HttpClient(servidor));
    }

    private static string? Nome(object? o) => o?.ToString();

    public static async Task<bool> RodarAsync(string pasta)
    {
        _falhas = 0;
        Directory.CreateDirectory(pasta);

        // ---- 1. um escritório só: entra direto, e todo pedido leva o aviso
        {
            var s = new Servidor(); s.Participacoes.Add(new Participacao(E1, "Escritório Um", true));
            using var sessao = NovaSessao(s);
            await sessao.EntrarAsync("ana@teste.local", "senha-de-teste");
            Confere("1a com um escritório só, entra direto nele", sessao.EmpresaId == Guid.Parse(E1) && !sessao.PrecisaEscolherEscritorio);
            Confere("1b e é administradora nele", sessao.EhAdministrador);
            var contatos = await sessao.ObterAsync<JsonArray>("/contato?select=nome");
            Confere("1c todo pedido de dado leva o aviso do escritório", s.Pedidos.Last().Aviso == E1, s.Pedidos.Last().Aviso ?? "sem aviso");
            Confere("1d e recebe os dados dele", contatos?.Count == 1 && contatos[0]!["nome"]!.GetValue<string>() == "Contato de Escritório Um");
        }

        // ---- 2. dois escritórios: ninguém é escolhido sozinho, e NADA de dado sai antes da escolha
        var servidor = new Servidor();
        servidor.Participacoes.Add(new Participacao(E1, "Escritório Um", true));
        servidor.Participacoes.Add(new Participacao(E2, "Escritório Dois", false));
        var sessaoDois = NovaSessao(servidor);
        await sessaoDois.EntrarAsync("ana@teste.local", "senha-de-teste");

        Confere("2a com dois escritórios, nenhum é escolhido sozinho", sessaoDois.EmpresaId is null && sessaoDois.PrecisaEscolherEscritorio);
        Confere("2b a lista traz os dois, com o papel de cada um",
            sessaoDois.Escritorios.Count == 2 && sessaoDois.Escritorios[0].Papel == "Administrador" && sessaoDois.Escritorios[1].Papel == "Integrante",
            string.Join(", ", sessaoDois.Escritorios.Select(e => $"{e.Nome}/{e.Papel}")));
        Confere("2c até aqui NENHUM pedido levou aviso de escritório (não há escolhido)",
            servidor.Pedidos.All(p => p.Aviso is null));
        Confere("2d e nenhum pedido foi de dado de escritório (contato, tarefa...)",
            servidor.Pedidos.All(p => !p.Caminho.Contains("/contato") && !p.Caminho.Contains("/tarefa") && !p.Caminho.Contains("/projeto")));

        var semAviso = await sessaoDois.ObterAsync<JsonArray>("/contato?select=nome");
        Confere("2e pedir dado sem escolher não devolve nada (o servidor não adivinha)", semAviso?.Count == 0);

        // ---- 3. a tela de entrada: escolher
        var entrada = new EntradaViewModel(sessaoDois);
        entrada.Email = "ana@teste.local"; entrada.Senha = "senha-de-teste";
        var concluiu = false;
        entrada.Concluiu += () => concluiu = true;
        // a sessão já está logada; a janela de entrada decide o passo pelo que a sessão sabe
        entrada.Passo = PassoEntrada.Entrar;
        await entrada.ConfirmarAsync();
        Confere("3a depois de entrar, a tela mostra 'Qual escritório?' e NÃO abre o aplicativo",
            entrada.Passo == PassoEntrada.Escolher && entrada.MostrandoEscolha && !concluiu, entrada.Passo.ToString());
        Confere("3b o título e a lista estão certos", entrada.Titulo == "Qual escritório?" && entrada.Escritorios.Count == 2);
        Confere("3c o botão principal some (cada escritório é um botão)", !entrada.MostrandoBotaoPrincipal);

        await entrada.ConfirmarAsync();   // Enter numa tela de escolha não faz nada
        Confere("3d Enter na lista não escolhe por conta própria", !concluiu && sessaoDois.EmpresaId is null);

        // desenha a lista de escolha
        {
            var janela = new JanelaEntrada { DataContext = entrada };
            janela.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            janela.CaptureRenderedFrame()?.Save(Path.Combine(pasta, "multi-escolher.png"), new PngBitmapEncoderOptions());
            janela.Close();
        }

        await entrada.EscolherAsync(sessaoDois.Escritorios[1]);
        Confere("3e escolher o 2º abre o aplicativo", concluiu);
        Confere("3f a sessão passa a estar no escritório 2, comum nele",
            sessaoDois.EmpresaId == Guid.Parse(E2) && !sessaoDois.EhAdministrador && sessaoDois.NomeEmpresa == "Escritório Dois");
        Confere("3g o nome da pessoa vem do integrante DAQUELE escritório", sessaoDois.NomeUsuario == "Ana em Escritório Dois", sessaoDois.NomeUsuario ?? "");

        // ---- 4. com o escritório escolhido, todo pedido leva o aviso certo e traz só os dados dele
        var c2 = await sessaoDois.ObterAsync<JsonArray>("/contato?select=nome");
        Confere("4a os pedidos levam o aviso do escritório 2", servidor.Pedidos.Last().Aviso == E2, servidor.Pedidos.Last().Aviso ?? "sem aviso");
        Confere("4b e trazem só os dados do 2", c2?.Count == 1 && c2[0]!["nome"]!.GetValue<string>() == "Contato de Escritório Dois");

        var perfis = await sessaoDois.ListarPerfisAsync();
        Confere("4c o papel da equipe vem da participação do escritório ativo (comum no 2, mesmo sendo admin no 1)",
            perfis.Count == 1 && !perfis[0].Admin, string.Join(",", perfis.Select(p => p.Admin)));

        await sessaoDois.AtualizarPerfilAsync();
        Confere("4d reler o perfil (trocar o nome) NÃO tira a pessoa do escritório em que está", sessaoDois.EmpresaId == Guid.Parse(E2));

        // ---- 5. trocar de escritório
        sessaoDois.SairDoEscritorio();
        Confere("5a 'trocar' larga o escritório sem sair da conta", sessaoDois.EmpresaId is null && sessaoDois.Autenticado && sessaoDois.PrecisaEscolherEscritorio);
        var depoisDeLargar = servidor.Pedidos.Count;
        var vazio = await sessaoDois.ObterAsync<JsonArray>("/contato?select=nome");
        Confere("5b sem escritório escolhido, nada volta e o pedido não leva aviso",
            vazio?.Count == 0 && servidor.Pedidos[depoisDeLargar].Aviso is null);

        await sessaoDois.UsarEscritorioAsync(Guid.Parse(E1));
        var c1 = await sessaoDois.ObterAsync<JsonArray>("/contato?select=nome");
        Confere("5c escolher o 1 mostra só os dados do 1 (e a pessoa é administradora nele)",
            c1?[0]!["nome"]!.GetValue<string>() == "Contato de Escritório Um" && sessaoDois.EhAdministrador);

        var inventado = false;
        var pedidosAntes = servidor.Pedidos.Count;
        try { await sessaoDois.UsarEscritorioAsync(Guid.Parse(E3)); } catch (InvalidOperationException) { inventado = true; }
        Confere("5d escolher um escritório que não é da conta é recusado e não manda pedido nenhum",
            inventado && servidor.Pedidos.Count == pedidosAntes && sessaoDois.EmpresaId == Guid.Parse(E1));

        // ---- 6. criar outro escritório estando na lista
        {
            sessaoDois.SairDoEscritorio();
            var e = new EntradaViewModel(sessaoDois) { Passo = PassoEntrada.Escolher };
            var fim = false; e.Concluiu += () => fim = true;
            e.NovoEscritorio(porConvite: false);
            Confere("6a 'criar outro escritório' leva ao cadastro, com o nome da pessoa já sugerido",
                e.Passo == PassoEntrada.Escritorio && e.NomeUsuario == "Ana" && e.PodeVoltarParaLista);
            e.NomeEscritorio = "Escritório Novo";
            await e.ConfirmarAsync();
            Confere("6b criou e entrou no novo, mesmo tendo outros", fim && sessaoDois.EmpresaId == Guid.Parse(E3) && sessaoDois.Escritorios.Count == 3);
            Confere("6c a partir daí os pedidos levam o aviso do novo", (await sessaoDois.ObterAsync<JsonArray>("/contato?select=nome")) is { Count: 1 } && servidor.Pedidos.Last().Aviso == E3);

            sessaoDois.SairDoEscritorio();
            var e2 = new EntradaViewModel(sessaoDois) { Passo = PassoEntrada.Escolher };
            e2.NovoEscritorio(porConvite: true);
            e2.VoltarParaLista();
            Confere("6d 'voltar para a lista' volta à escolha", e2.Passo == PassoEntrada.Escolher && e2.MostrandoEscolha);
            e2.UsarOutraConta();
            Confere("6e 'não sou eu' sai da conta e volta ao formulário de entrada",
                e2.Passo == PassoEntrada.Entrar && !sessaoDois.Autenticado && sessaoDois.Escritorios.Count == 0);
        }

        // ---- 9. quem tem UM escritório só chega a "Tenho um código de convite" (pelo "trocar") e ganha o segundo
        {
            var s = new Servidor(); s.Participacoes.Add(new Participacao(E1, "Escritório Um", true));
            using var sessao = NovaSessao(s);
            sessao.EscolhaPedida = true;   // o que o "trocar" faz ao refazer a janela
            await sessao.EntrarAsync("ana@teste.local", "senha-de-teste");
            Confere("9a pedindo a lista, mesmo com UM escritório a conta não entra direto",
                sessao.PrecisaEscolherEscritorio && sessao.EmpresaId is null && sessao.Escritorios.Count == 1);

            var entradaConvite = new EntradaViewModel(sessao) { Passo = PassoEntrada.Escolher };
            Confere("9b e vê a lista, com o escritório dela e os botões de criar outro e de convite", entradaConvite.MostrandoEscolha && entradaConvite.Escritorios.Count == 1);

            var fimConvite = false; entradaConvite.Concluiu += () => fimConvite = true;
            entradaConvite.NovoEscritorio(porConvite: true);
            entradaConvite.CodigoConvite = "codigo-de-convite-de-teste-1234567890";
            await entradaConvite.ConfirmarAsync();
            Confere("9c aceitar o convite ACRESCENTA o segundo escritório (o primeiro continua na conta) e entra nele, como comum",
                sessao.Escritorios.Count == 2 && sessao.Escritorios.Any(x => x.Id == Guid.Parse(E1)) && sessao.Escritorios.Any(x => x.Id == Guid.Parse(E2))
                && fimConvite && sessao.EmpresaId == Guid.Parse(E2) && !sessao.EhAdministrador,
                $"escritorios={sessao.Escritorios.Count} passo={entradaConvite.Passo} fim={fimConvite}");

            var c = await sessao.ObterAsync<JsonArray>("/contato?select=nome");
            Confere("9d e só vê os dados DELE, com o aviso certo", c?.Count == 1 && c[0]!["nome"]!.GetValue<string>() == "Contato de Escritório Dois" && s.Pedidos.Last().Aviso == E2);

            // sem pedir a lista, quem tem um escritório só continua entrando direto (o caminho de todo dia)
            var servidor2 = new Servidor(); servidor2.Participacoes.Add(new Participacao(E1, "Escritório Um", true));
            using var normal = NovaSessao(servidor2);
            await normal.EntrarAsync("ana@teste.local", "senha-de-teste");
            Confere("9e sem o 'trocar', um escritório só entra direto, como sempre", normal.EmpresaId == Guid.Parse(E1) && !normal.PrecisaEscolherEscritorio);
        }

        // ---- 10. a conversa e as contas em mais de um escritório chegam sem esperar 5 minutos
        {
            Confere("10a a conversa está entre as tabelas que o aplicativo percebe na hora", TempoReal.TabelasEscutadas.Contains("mensagem"));
            var cinco = TimeSpan.FromMinutes(5);
            Confere("10b um escritório só: volta de segurança de 5 minutos (a escuta cuida do resto)",
                Verao.App.Abertura.EsperaDoCiclo(true, 1, cinco) == cinco && Verao.App.Abertura.EsperaDoCiclo(true, 0, cinco) == cinco);
            Confere("10c dois ou mais escritórios: 30 segundos (o aviso em tempo real não chega para eles)",
                Verao.App.Abertura.EsperaDoCiclo(true, 2, cinco) == TimeSpan.FromSeconds(30));
            Confere("10d sem internet: 20 segundos, em qualquer caso",
                Verao.App.Abertura.EsperaDoCiclo(false, 1, cinco) == TimeSpan.FromSeconds(20) && Verao.App.Abertura.EsperaDoCiclo(false, 3, cinco) == TimeSpan.FromSeconds(20));
            Confere("10e um intervalo de prova mais curto que 30 s nunca é alongado",
                Verao.App.Abertura.EsperaDoCiclo(true, 2, TimeSpan.FromSeconds(2)) == TimeSpan.FromSeconds(2));

            // O canal PRÓPRIO do escritório (servidor/59): é ele que faz a conversa chegar na hora para quem está em vários.
            var empresaId = Guid.Parse(E2);
            Confere("10f o canal do escritório tem o nome que o servidor transmite (empresa:<id>, com o prefixo do Realtime)",
                TempoReal.CanalDoEscritorio(empresaId) == $"realtime:empresa:{E2}");
            var entradaDoCanal = TempoReal.EntradaDoCanalDoEscritorio(empresaId, "token-de-teste", "7");
            Confere("10g a entrada no canal pede canal PRIVADO (é o que faz o servidor conferir a participação) e leva a credencial",
                entradaDoCanal["event"]!.GetValue<string>() == "phx_join" && entradaDoCanal["topic"]!.GetValue<string>() == $"realtime:empresa:{E2}"
                && entradaDoCanal["payload"]!["config"]!["private"]!.GetValue<bool>() && entradaDoCanal["payload"]!["access_token"]!.GetValue<string>() == "token-de-teste"
                && entradaDoCanal["ref"]!.GetValue<string>() == "7");
            Confere("10h o aviso do canal de CIMA (postgres_changes) continua entendido",
                TempoReal.TabelaDoAviso("{\"event\":\"postgres_changes\",\"topic\":\"realtime:gea\",\"payload\":{\"data\":{\"table\":\"tarefa\",\"type\":\"INSERT\"},\"ids\":[1]},\"ref\":null}") == "tarefa");
            Confere("10i o aviso do canal do ESCRITÓRIO (broadcast 'mudou') também: é de onde vem a mensagem para quem está em vários",
                TempoReal.TabelaDoAviso($"{{\"event\":\"broadcast\",\"topic\":\"realtime:empresa:{E2}\",\"payload\":{{\"event\":\"mudou\",\"type\":\"broadcast\",\"payload\":{{\"tabela\":\"mensagem\",\"operacao\":\"INSERT\"}}}},\"ref\":null}}") == "mensagem");
            Confere("10j o que não é aviso não vira aviso (resposta de entrada, batida de vida, broadcast de outro nome, lixo)",
                TempoReal.TabelaDoAviso("{\"event\":\"phx_reply\",\"topic\":\"realtime:gea\",\"payload\":{\"status\":\"ok\"},\"ref\":\"1\"}") is null
                && TempoReal.TabelaDoAviso("{\"event\":\"broadcast\",\"payload\":{\"event\":\"outra-coisa\",\"payload\":{\"tabela\":\"x\"}}}") is null
                && TempoReal.TabelaDoAviso("isto nao e json") is null && TempoReal.TabelaDoAviso("{}") is null);
        }

        // ---- 7. servidor sem o SQL 56: continua funcionando como antes
        {
            var antigo = new Servidor { SemTabelaParticipacao = true };
            antigo.Participacoes.Add(new Participacao(E1, "Escritório Um", true));
            using var sessao = NovaSessao(antigo);
            await sessao.EntrarAsync("ana@teste.local", "senha-de-teste");
            Confere("7a sem a tabela nova, a conta entra no escritório do perfil (jeito antigo)",
                sessao.EmpresaId == Guid.Parse(E1) && sessao.Escritorios.Count == 1);
            var perfis2 = await sessao.ListarPerfisAsync();
            Confere("7b e a lista de colegas cai no perfil, sem erro", perfis2 is not null);
        }

        // ---- 8. sair apaga tudo
        {
            var s = new Servidor(); s.Participacoes.Add(new Participacao(E1, "Escritório Um", true));
            using var sessao = NovaSessao(s);
            await sessao.EntrarAsync("ana@teste.local", "senha-de-teste");
            sessao.Sair();
            Confere("8 sair da conta esquece escritório, lista e nome", sessao.EmpresaId is null && sessao.Escritorios.Count == 0 && sessao.NomeDaConta is null && !sessao.Autenticado);
        }

        sessaoDois.Dispose();
        Console.WriteLine(_falhas == 0 ? "\nTODOS OS CASOS PASSARAM" : $"\n{_falhas} CASO(S) FALHARAM");
        return _falhas == 0;
    }
}
