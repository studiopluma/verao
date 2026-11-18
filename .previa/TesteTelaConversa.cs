using System.Net;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Verao.App.Tema;
using Verao.App.ViewModels;
using Verao.App.Views;
using Verao.Core.Modelos;
using Verao.Data;
using Verao.Data.Servidor;

/// <summary>
/// A tela da conversa da equipe: o que o ViewModel faz (enviar, editar, apagar, mencionar), o selo de não lidas e o som
/// no menu (com uma sessão simulada), e as imagens. O SQL é provado em servidor/teste_conversas.py e as regras de dado em
/// TesteConversas. Nada toca de verdade: o som só é contado e o servidor é de mentira.
/// </summary>
public static class TesteTelaConversa
{
    private static int _falhas;

    private static void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok    " : "FALHOU")}  {nome}{(detalhe.Length > 0 ? "  -> " + detalhe : "")}");
        if (!ok) _falhas++;
    }

    private const string EuTexto = "11111111-1111-1111-1111-111111111111";
    private static readonly Guid Eu = Guid.Parse(EuTexto);
    private static readonly Guid Caio = Guid.Parse("c0000000-0000-0000-0000-000000000002");
    private static readonly Guid Bia = Guid.Parse("b0000000-0000-0000-0000-000000000004");

    /// <summary>O servidor de mentira: só deixa a conta entrar; todo o resto volta vazio.</summary>
    private sealed class Servidor : HttpMessageHandler
    {
        private static HttpResponseMessage Json(string corpo)
        {
            var r = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") };
            r.Headers.Date = DateTimeOffset.UtcNow;
            return r;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            var caminho = req.RequestUri!.AbsolutePath;
            if (caminho.StartsWith("/auth/v1/token"))
                return Task.FromResult(Json($"{{\"access_token\":\"t\",\"refresh_token\":\"r\",\"expires_in\":3600,\"user\":{{\"id\":\"{EuTexto}\",\"email\":\"ana@teste.local\"}}}}"));
            if (caminho.EndsWith("/perfil"))
                return Task.FromResult(Json("[{\"empresa_id\":\"22222222-2222-2222-2222-222222222222\",\"admin\":true,\"nome\":\"Ana\",\"empresa\":{\"nome\":\"Escritório de teste\"}}]"));
            if (caminho.EndsWith("/participacao"))
                return Task.FromResult(Json("[{\"empresa_id\":\"22222222-2222-2222-2222-222222222222\",\"admin\":true,\"empresa\":{\"nome\":\"Escritório de teste\"}}]"));
            return Task.FromResult(Json("[]"));
        }
    }

    private static void Executar(Banco banco, string sql, params (string, object)[] ps)
    {
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (n, v) in ps) cmd.Parameters.AddWithValue(n, v);
        cmd.ExecuteNonQuery();
    }

    private static void Foto(Window janela, string pasta, string nome)
    {
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        janela.CaptureRenderedFrame()?.Save(Path.Combine(pasta, nome + ".png"), new PngBitmapEncoderOptions());
    }

    public static async Task<bool> RodarAsync(string pasta)
    {
        _falhas = 0;
        Directory.CreateDirectory(pasta);
        Sons.Silenciado = true;

        var arquivos = Path.Combine(Path.GetTempPath(), $"verao-tela-conversa-{Guid.NewGuid():N}");
        Directory.CreateDirectory(arquivos);

        // A preferência de sons é da MÁQUINA de quem roda a prova. Sem isto, quem desligou os sons nas Configurações (o
        // %APPDATA%\Verao\sons.txt dizia "nao") via os casos de som falharem por um motivo que não é do aplicativo.
        Sons.UsarArquivo(Path.Combine(arquivos, "sons.txt"));
        var banco = new Banco(Path.Combine(arquivos, "espelho.db"));
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);
        var repo = new Repositorio(banco);

        Executar(banco, "INSERT INTO membro (id, usuario_id, nome, iniciais, cor) VALUES ($i, $u, 'Ana Lima', 'AL', 1);", ("$i", Guid.NewGuid().ToString()), ("$u", Eu.ToString()));
        Executar(banco, "INSERT INTO membro (id, usuario_id, nome, iniciais, cor) VALUES ($i, $u, 'Caio Mendes', 'CM', 2);", ("$i", Guid.NewGuid().ToString()), ("$u", Caio.ToString()));
        Executar(banco, "INSERT INTO membro (id, usuario_id, nome, iniciais, cor) VALUES ($i, $u, 'Bia Souza', 'BS', 3);", ("$i", Guid.NewGuid().ToString()), ("$u", Bia.ToString()));

        // ---------------------------------------------------------------- 1. o que o ViewModel faz
        var vm = new ConversaViewModel(repo, Eu, Conversa.Geral, "Conversa da equipe", "Todo o escritório lê.");
        Confere("1a conversa vazia: sem itens", !vm.TemItens && vm.NaoTemItens);
        Confere("1b os apelidos para mencionar não incluem a própria pessoa", vm.Apelidos.SequenceEqual(["Bia", "Caio"]), string.Join(",", vm.Apelidos));

        vm.Rascunho = "   ";
        Confere("1c texto em branco não envia", !vm.PodeEnviar);
        vm.Rascunho = "Bom dia, @Caio! Viu a planta?";
        Confere("1d texto com conteúdo envia", vm.PodeEnviar);
        vm.EnviarCommand.Execute(null);
        Confere("1e a mensagem aparece, a caixa esvazia", vm.Itens.Count == 1 && vm.Rascunho == "" && vm.Itens[0].Propria && vm.Itens[0].AutorNome == "Ana Lima");
        Confere("1f a menção ao Caio foi guardada na mensagem", vm.Itens[0].Mensagem.Mencoes.SequenceEqual([Caio]));

        var primeira = vm.Itens[0];
        vm.EditarCommand.Execute(primeira);
        Confere("1g editar leva o texto para a caixa e entra em modo de edição", vm.EmEdicao && vm.Rascunho == "Bom dia, @Caio! Viu a planta?" && vm.TextoDoBotao == "Salvar");
        vm.Rascunho = "Bom dia, @Caio! Viu a planta nova?";
        vm.EnviarCommand.Execute(null);
        Confere("1h salvar a edição: mesma mensagem (a MESMA linha), marcada como editada, sai do modo de edição",
            vm.Itens.Count == 1 && ReferenceEquals(vm.Itens[0], primeira) && primeira.Editada && primeira.Texto.EndsWith("planta nova?") && !vm.EmEdicao);

        vm.EditarCommand.Execute(primeira);
        vm.CancelarEdicaoCommand.Execute(null);
        Confere("1i cancelar a edição limpa a caixa e não muda a mensagem", !vm.EmEdicao && vm.Rascunho == "" && primeira.Texto.EndsWith("planta nova?"));

        repo.EnviarMensagem(Conversa.Geral, Caio, "Vi sim! Mando o PDF já.");
        vm.Carregar();
        Confere("1j mensagem de outra pessoa chega ao recarregar, no fim, sem refazer a lista", vm.Itens.Count == 2 && ReferenceEquals(vm.Itens[0], primeira) && !vm.Itens[1].Propria);
        vm.EditarCommand.Execute(vm.Itens[1]);
        Confere("1k não dá para editar a mensagem de outra pessoa (nem o administrador)", !vm.EmEdicao);
        Confere("1l só a própria mensagem tem Editar e Apagar", primeira.PodeMexer && !vm.Itens[1].PodeMexer);

        vm.Rascunho = "rascunho que não pode sumir";
        repo.EnviarMensagem(Conversa.Geral, Bia, "Chegando!");
        vm.Carregar();
        Confere("1m recarregar a lista (o sincronismo) NÃO mexe no que a pessoa está digitando", vm.Rascunho == "rascunho que não pode sumir" && vm.Itens.Count == 3);
        vm.Rascunho = "";

        vm.Confirmar = (_, _, _) => Task.FromResult(false);
        await vm.ApagarCommand.ExecuteAsync(primeira);
        Confere("1n apagar e desistir na pergunta: nada muda", !primeira.Apagada && primeira.Texto.Length > 0);
        vm.Confirmar = (_, _, _) => Task.FromResult(true);
        await vm.ApagarCommand.ExecuteAsync(primeira);
        Confere("1o apagar e confirmar: a mensagem fica como 'apagada', sem texto, sem Editar/Apagar",
            primeira.Apagada && primeira.Texto == "" && !primeira.PodeMexer && vm.Itens.Count == 3);

        vm.MencionarCommand.Execute("Caio");
        Confere("1p o botão '@' escreve o nome na caixa", vm.Rascunho == "@Caio ");
        vm.MencionarCommand.Execute("Bia");
        Confere("1q o segundo nome entra depois do primeiro", vm.Rascunho == "@Caio @Bia ");
        vm.Rascunho = new string('x', 4001);
        Confere("1r passar de 4000 caracteres bloqueia o envio e mostra o contador", !vm.PodeEnviar && vm.PertoDoLimite);
        vm.Rascunho = "";

        // ---------------------------------------------------------------- 1s. o seletor de emojis
        {
            var s = vm.Seletor;
            Confere("1s o seletor abre na primeira categoria, sem 'Recentes' (ninguém usou emoji ainda)",
                s.Categorias.Count == 6 && s.CategoriaAtual == "Rostos" && s.Itens.Count > 20 && s.Categorias[0].Atual);

            var escolhido = "";
            s.Escolhido += e => escolhido = e;
            s.EscolherCommand.Execute("😀");
            Confere("1t escolher um emoji avisa a tela (que o escreve na caixa)", escolhido == "😀");
            s.Atualizar();
            Confere("1u e ele passa a ser o primeiro dos Recentes", s.Categorias[0].Titulo == "Recentes" && s.Categorias.Count == 7);

            s.SelecionarCategoriaCommand.Execute("Recentes");
            Confere("1v a aba Recentes mostra o que foi usado", s.Itens.Select(i => i.Emoji).SequenceEqual(["😀"]));
            s.SelecionarCategoriaCommand.Execute("Obra e projeto");
            Confere("1w trocar de categoria troca os botões e marca a aba", s.Itens.Any(i => i.Emoji == "🏗️") && s.Categorias.First(c => c.Titulo == "Obra e projeto").Atual && !s.Categorias[0].Atual);

            s.Busca = "coração";
            Confere("1x a busca acha em TODAS as categorias, sem acento ou com", s.Itens.Any(i => i.Emoji == "❤️") && s.Itens.Count >= 7 && !s.SemResultado);
            s.Busca = "xyzxyz";
            Confere("1y busca sem resposta avisa e não mostra botão", s.SemResultado && s.Itens.Count == 0);
            s.Busca = "";
            Confere("1z apagar a busca volta à categoria", !s.SemResultado && s.Itens.Count > 0 && s.CategoriaAtual == "Obra e projeto");

            vm.Rascunho = "Obra";
            vm.InserirEmoji("🏗️");
            Confere("1za sem tela, o emoji entra no fim da caixa e conta no limite de caracteres", vm.Rascunho == "Obra🏗️" && vm.PodeEnviar);

            // os recentes: mais recente primeiro, sem repetir, no máximo 24, e sobrevivem ao fechar o aplicativo
            var arquivo = Path.Combine(arquivos, "emojis-recentes.txt");
            var r1 = new EmojisRecentes(arquivo);
            foreach (var e in Emojis.Todos.Take(30)) r1.Usar(e.Emoji);
            r1.Usar(Emojis.Todos.First().Emoji);
            Confere("1zb recentes: no máximo 24, o repetido vai para o começo e não duplica",
                r1.Lista.Count == 24 && r1.Lista[0] == Emojis.Todos.First().Emoji && r1.Lista.Distinct().Count() == 24);
            Confere("1zc e voltam na próxima vez que o aplicativo abre (arquivo da máquina)",
                new EmojisRecentes(arquivo).Lista.SequenceEqual(r1.Lista));
            Confere("1zd sem arquivo (ou arquivo ilegível) começa vazio e não estoura",
                new EmojisRecentes(Path.Combine(arquivos, "pasta-que-nao-existe", "x.txt")).Lista.Count == 0);
            vm.Rascunho = "";
        }

        // ---------------------------------------------------------------- 2. imagens da conversa
        {
            Executar(banco, "UPDATE mensagem SET criada_em = '2026-11-16T12:40:00+00:00' WHERE texto LIKE 'Chegando%';");
            repo.EnviarMensagem(Conversa.Geral, Caio, "@Ana Lima pode me mandar o contrato do cliente de Vila Nova? Preciso revisar a cláusula de prazo antes da reunião das 15h, e se tiver a minuta anterior também ajuda muito.", [Eu]);
            repo.EnviarMensagem(Conversa.Geral, Eu, "Já estou separando, te mando em dez minutos.");
            vm.Carregar();

            var janela = new Window { Width = 1100, Height = 760, Content = new ConversaView { DataContext = vm } };
            janela.Show();
            Foto(janela, pasta, "conversa-com-mensagens");

            repo.EnviarMensagem(Conversa.Geral, Caio, "Obra liberada pela prefeitura 🏗️✅ Valeu pela força 🙏👍");
            vm.Carregar();
            var janelaEmoji = new Window { Width = 1100, Height = 760, Content = new ConversaView { DataContext = vm } };
            janelaEmoji.Show();
            Foto(janelaEmoji, pasta, "conversa-com-emoji");
            {
                var botao = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(janelaEmoji).OfType<Button>().First(b => b.Name == "BotaoEmoji");
                Confere("2a o botão de emoji tem o seletor montado", botao.Flyout is Flyout { Content: SeletorDeEmojiView });
                vm.Seletor.SelecionarCategoriaCommand.Execute("Obra e projeto");
                botao.Flyout!.ShowAt(botao);
                Foto(janelaEmoji, pasta, "conversa-seletor-de-emoji");
                botao.Flyout.Hide();
            }
            janelaEmoji.Close();

            vm.EditarCommand.Execute(vm.Itens.First(i => i.Propria && !i.Apagada));
            vm.Rascunho = "";
            Foto(janela, pasta, "conversa-vazia-edicao");
            vm.CancelarEdicaoCommand.Execute(null);
            janela.Close();

            var vazia = new ConversaViewModel(new Repositorio(NovoBanco(arquivos)), Eu, Conversa.Geral, "Conversa da equipe", "Todo o escritório lê.");
            var j2 = new Window { Width = 1100, Height = 560, Content = new ConversaView { DataContext = vazia } };
            j2.Show();
            Foto(j2, pasta, "conversa-vazia");
            j2.Close();
        }

        // ---------------------------------------------------------------- 3. o menu: selo de não lidas e som
        var config = new ConfigServidor { Url = "http://servidor-falso.local", ChavePublica = "chave-de-teste" };
        var sessao = new Sessao(config, new GuardaSessao(Path.Combine(arquivos, "sessao.dat")), new HttpClient(new Servidor()));
        await sessao.EntrarAsync("ana@teste.local", "senha-de-teste");

        // Tira o que o teste acima deixou e começa de novo: duas mensagens do Caio e da Bia que a Ana ainda não leu.
        Executar(banco, "DELETE FROM mensagem; DELETE FROM leitura_conversa;");
        repo.EnviarMensagem(Conversa.Geral, Caio, "Primeira, de antes de abrir o aplicativo");
        repo.EnviarMensagem(Conversa.Geral, Bia, "Segunda, também de antes");

        var pedidos0 = Sons.Pedidos;
        var m = new MainViewModel(repo, sessao);
        var conversa = m.Sections.FirstOrDefault(s => s.Title == "Conversa");
        Confere("3a o menu tem 'Conversa', dentro de Gestão de Equipe", conversa is not null && conversa.Grupo?.Title == "Gestão de Equipe");
        Confere("3b ao abrir o aplicativo o selo mostra as 2 não lidas", conversa!.NaoLidas == 2 && conversa.TemNaoLidas && conversa.NaoLidasTexto == "2");
        Confere("3c e abrir o aplicativo NÃO toca som por mensagens que já estavam lá", Sons.Pedidos == pedidos0);

        var janelaPrincipal = new MainWindow { DataContext = m, Width = 1280, Height = 800 };
        janelaPrincipal.Show();
        m.SelectedSection = m.Sections.First(s => s.Title == "Tarefas");
        Foto(janelaPrincipal, pasta, "menu-com-selo");

        m.SelectedSection = conversa;
        Confere("3d abrir a Conversa marca como lida: o selo some", conversa.NaoLidas == 0 && !conversa.TemNaoLidas);
        Foto(janelaPrincipal, pasta, "conversa-na-tela-principal");

        m.SelectedSection = m.Sections.First(s => s.Title == "Tarefas");
        repo.EnviarMensagem(Conversa.Geral, Caio, "Alguém aí?");
        m.RecarregarTudo();
        Confere("3e mensagem nova com a conversa fechada: selo 1 e o som de mensagem", conversa.NaoLidas == 1 && Sons.UltimoPedido == Som.MensagemNova);

        repo.EnviarMensagem(Conversa.Geral, Caio, "@Ana Lima, me chama quando puder", [Eu]);
        m.RecarregarTudo();
        Confere("3f mensagem que MENCIONA a pessoa: selo 2 e o som de menção (mais marcante)", conversa.NaoLidas == 2 && Sons.UltimoPedido == Som.Mencao);

        var antes = Sons.Pedidos;
        m.RecarregarTudo();
        Confere("3g sincronizar de novo sem nada novo não toca som nenhum", Sons.Pedidos == antes);

        repo.EnviarMensagem(Conversa.Geral, Ana(), "Esta é minha");
        m.RecarregarTudo();
        Confere("3h mensagem minha não toca som nem vira não lida", Sons.Pedidos == antes && conversa.NaoLidas == 2);

        // Com a conversa à vista e o cursor na caixa (o caso de quem está num chat): a lista TEM de atualizar.
        m.SelectedSection = conversa;
        m.CampoDeTextoComCursor = () => true;
        var conv = (ConversaViewModel)conversa.Conteudo!;
        var tamanho = conv.Itens.Count;
        repo.EnviarMensagem(Conversa.Geral, Bia, "Chegou enquanto você digitava");
        m.RecarregarTudo();
        Confere("3i com a conversa aberta e o cursor na caixa, a mensagem nova APARECE (a recarga geral espera, a conversa não)",
            conv.Itens.Count == tamanho + 1 && conv.Itens[^1].Texto == "Chegou enquanto você digitava");
        Confere("3j e já conta como lida (a pessoa está vendo)", conversa.NaoLidas == 0);

        // 3k: o ciclo que apareceu em 17/11. O servidor recusou gravar o marcador de leitura, o aplicativo DESFEZ a leitura (o
        // marcador voltou ao que era) e as mensagens antigas voltaram a parecer não lidas. O som não pode tocar de novo por elas.
        {
            m.SelectedSection = m.Sections.First(s => s.Title == "Tarefas");
            m.CampoDeTextoComCursor = null;
            repo.EnviarMensagem(Conversa.Geral, Caio, "mensagem que vai soar UMA vez só");
            m.RecarregarTudo();
            var soou = Sons.Pedidos;
            Confere("3k a mensagem nova soa uma vez", Sons.UltimoPedido == Som.MensagemNova && conversa.NaoLidas >= 1);

            for (var volta = 0; volta < 3; volta++)
            {
                Executar(banco, "DELETE FROM leitura_conversa;");   // a leitura desfeita pela recusa do servidor
                m.RecarregarTudo();
            }
            Confere("3l a leitura desfeita (3 vezes) deixa as mesmas mensagens não lidas, mas NÃO toca som nenhum de novo",
                Sons.Pedidos == soou && conversa.NaoLidas >= 1, $"antes={soou} depois={Sons.Pedidos}");

            repo.EnviarMensagem(Conversa.Geral, Caio, "outra, de verdade nova");
            m.RecarregarTudo();
            Confere("3m e uma mensagem de VERDADE nova ainda soa", Sons.Pedidos == soou + 1);
            m.SelectedSection = conversa;   // volta a ler o chat, como o resto da prova espera
        }

        // ---------------------------------------------------------------- 3b. comentários no projeto e na tarefa
        {
            m.CampoDeTextoComCursor = null;
            m.SelectedSection = m.Sections.First(s => s.Title == "Projetos");
            var coluna = repo.CriarColuna("A fazer");
            var projetoId = repo.CriarProjeto("Casa Vila Nova", "CVN");
            var tarefaId = repo.CriarTarefa("Levantamento", coluna, projetoId);
            var projetos = (ProjetosViewModel)m.Sections.First(s => s.Title == "Projetos").Conteudo!;
            var tarefas = (TarefasViewModel)m.Sections.First(s => s.Title == "Tarefas").Conteudo!;
            projetos.Carregar();
            tarefas.Carregar();

            // Caio comenta na tarefa e no projeto, com a conversa fechada.
            repo.EnviarMensagem(Conversa.DaTarefa(tarefaId), Caio, "Medi tudo, sobrou 2 m de parede");
            repo.EnviarMensagem(Conversa.DoProjeto(projetoId), Caio, "Cliente quer ver a planta até sexta");
            m.RecarregarTudo();

            var cartao = tarefas.Colunas.SelectMany(c => c.Tarefas).First(t => t.Id == tarefaId);
            Confere("5a o cartão da tarefa ganha o selo de comentários não lidos", cartao.ComentariosNaoLidos == 1 && cartao.TemComentariosNaoLidos);
            Confere("5b e o som de mensagem toca", Sons.UltimoPedido == Som.MensagemNova);

            m.SelectedSection = m.Sections.First(s => s.Title == "Tarefas");
            var janelaT = new MainWindow { DataContext = m, Width = 1280, Height = 800 };
            janelaT.Show();
            Foto(janelaT, pasta, "tarefa-cartao-com-selo");

            tarefas.AbrirTarefa(cartao);
            Confere("5c abrir a tarefa mostra a conversa dela, com o comentário do Caio",
                tarefas.Edicao?.Conversa is { } cv && cv.Itens.Count == 1 && cv.Itens[0].Texto.StartsWith("Medi tudo"));
            // O quadro refaz os cartões ao abrir o painel: o cartão de agora é outro objeto.
            TarefaViewModel Cartao() => tarefas.Colunas.SelectMany(c => c.Tarefas).First(t => t.Id == tarefaId);
            Confere("5d e com o painel aberto o comentário conta como lido: o selo do cartão some", Cartao().ComentariosNaoLidos == 0,
                $"selo={Cartao().ComentariosNaoLidos}");

            m.CampoDeTextoComCursor = () => true;   // a pessoa está digitando no comentário
            repo.EnviarMensagem(Conversa.DaTarefa(tarefaId), Caio, "Posso mandar o croqui hoje?");
            m.RecarregarTudo();
            Confere("5e comentário novo CHEGA ao painel mesmo com o cursor na caixa, e já conta como lido",
                tarefas.Edicao!.Conversa!.Itens.Count == 2 && Cartao().ComentariosNaoLidos == 0,
                $"itens={tarefas.Edicao.Conversa.Itens.Count} selo={Cartao().ComentariosNaoLidos}");
            Foto(janelaT, pasta, "tarefa-painel-com-conversa");
            tarefas.FecharPainel();

            // O projeto: a aba Conversa.
            m.SelectedSection = m.Sections.First(s => s.Title == "Projetos");
            projetos.Abrir(projetos.Projetos.First(p => p.Id == projetoId));
            Confere("5f o projeto tem a aba Conversa, e o comentário do Caio aparece como não lido (aba ainda fechada)",
                projetos.Edicao is { TemConversa: true, NaAbaConversa: false });
            m.RecarregarTudo();
            Confere("5g o selo da aba mostra 1", projetos.Edicao!.ConversaDoProjeto!.NaoLidas == 1);
            Foto(janelaT, pasta, "projeto-aba-dados-com-selo");

            projetos.Edicao.SelecionarAbaCommand.Execute("conversa");
            Confere("5h abrir a aba Conversa marca como lida: o selo some", projetos.Edicao.ConversaDoProjeto!.NaoLidas == 0);
            var pedidosAntes = Sons.Pedidos;
            repo.EnviarMensagem(Conversa.DoProjeto(projetoId), Caio, "@Ana Lima pode confirmar o prazo?", [Eu]);
            m.RecarregarTudo();
            Confere("5i com a aba aberta, o comentário que me menciona aparece, toca o som de menção e já conta como lido",
                projetos.Edicao.ConversaDoProjeto.Itens.Count == 2 && Sons.Pedidos == pedidosAntes + 1 && Sons.UltimoPedido == Som.Mencao
                && projetos.Edicao.ConversaDoProjeto.NaoLidas == 0);
            Foto(janelaT, pasta, "projeto-aba-conversa");

            projetos.FecharPainel();
            Confere("5j fechar o painel tira a conversa da vista (volta a contar como não lida)", projetos.ConversaVisivel is null);
            janelaT.Close();
            m.CampoDeTextoComCursor = null;
        }

        // ---------------------------------------------------------------- 6. avisos do Windows (o mostrador é de mentira)
        {
            PreferenciasDeAvisos.UsarArquivo(Path.Combine(arquivos, "avisos.txt"));
            var mostrador = new MostradorFalso();
            m.Mostrador = mostrador;
            m.CampoDeTextoComCursor = null;
            var tarefasSecao = m.Sections.First(s => s.Title == "Tarefas");
            var projetosSecao = m.Sections.First(s => s.Title == "Projetos");
            m.SelectedSection = tarefasSecao;
            m.JanelaAtiva = false;
            m.RecarregarTudo();   // passa o que ficou da seção anterior
            mostrador.Avisos.Clear();

            repo.EnviarMensagem(Conversa.Geral, Caio, "Reunião adiada para quinta");
            m.RecarregarTudo();
            Confere("6a chat, janela fora de foco: um aviso do Windows com o nome e o texto",
                mostrador.Avisos.Count == 1 && mostrador.Avisos[0].Titulo == "Caio Mendes" && mostrador.Avisos[0].Texto == "Reunião adiada para quinta"
                && mostrador.Avisos[0].Chave == "geral", string.Join(" | ", mostrador.Avisos.Select(a => a.Titulo + ":" + a.Texto)));
            m.RecarregarTudo();
            Confere("6b sincronizar de novo, com a mensagem ainda sem ler, NÃO avisa outra vez", mostrador.Avisos.Count == 1);

            mostrador.Avisos.Clear();
            m.SelectedSection = conversa;   // abre o chat: marca tudo como lido
            m.JanelaAtiva = true;
            repo.EnviarMensagem(Conversa.Geral, Bia, "Estou vendo a conversa agora");
            repo.EnviarMensagem(Conversa.Geral, Caio, "@Ana Lima olha isto", [Eu]);
            m.RecarregarTudo();
            Confere("6c com o chat aberto e a janela em uso, nem a menção avisa (ela está lendo)", mostrador.Avisos.Count == 0);

            m.SelectedSection = tarefasSecao;
            repo.EnviarMensagem(Conversa.Geral, Bia, "E agora, em outra tela");
            m.RecarregarTudo();
            Confere("6d com a janela em uso mas em outra tela, o chat avisa", mostrador.Avisos.Count == 1 && mostrador.Avisos[0].Titulo == "Bia Souza");

            // os níveis
            mostrador.Avisos.Clear();
            PreferenciasDeAvisos.Nivel = NivelDeAviso.SoMencoes;
            repo.EnviarMensagem(Conversa.Geral, Caio, "mensagem comum");
            m.RecarregarTudo();
            Confere("6e 'só menções': mensagem comum não avisa, mas o som e o selo continuam", mostrador.Avisos.Count == 0 && Sons.UltimoPedido == Som.MensagemNova);
            repo.EnviarMensagem(Conversa.Geral, Caio, "@Ana Lima agora é com você", [Eu]);
            m.RecarregarTudo();
            Confere("6f 'só menções': a menção avisa", mostrador.Avisos.Count == 1 && mostrador.Avisos[0].Titulo == "Caio Mendes mencionou você");

            mostrador.Avisos.Clear();
            PreferenciasDeAvisos.Nivel = NivelDeAviso.Desligado;
            var pedidosSom = Sons.Pedidos;
            repo.EnviarMensagem(Conversa.Geral, Caio, "@Ana Lima urgente", [Eu]);
            m.RecarregarTudo();
            Confere("6g desligado: nenhum aviso do Windows, nem de menção; o som do Verão continua", mostrador.Avisos.Count == 0 && Sons.Pedidos == pedidosSom + 1 && Sons.UltimoPedido == Som.Mencao);

            PreferenciasDeAvisos.Nivel = NivelDeAviso.Todas;
            PreferenciasDeAvisos.MostrarTexto = false;
            repo.EnviarMensagem(Conversa.Geral, Caio, "valor do contrato: 80 mil");
            m.RecarregarTudo();
            Confere("6h sem 'mostrar o texto', o aviso chega sem o conteúdo", mostrador.Avisos.Count == 1 && !mostrador.Avisos[0].Texto.Contains("contrato"));
            PreferenciasDeAvisos.MostrarTexto = true;

            // projeto e tarefa
            mostrador.Avisos.Clear();
            var colunaA = repo.CriarColuna("Fazer avisos");
            var projetoA = repo.CriarProjeto("Reforma Alfa", "RFA");
            var tarefaA = repo.CriarTarefa("Medir o terreno", colunaA, projetoA);
            ((ProjetosViewModel)projetosSecao.Conteudo!).Carregar();
            ((TarefasViewModel)tarefasSecao.Conteudo!).Carregar();
            m.RecarregarTudo();
            mostrador.Avisos.Clear();

            repo.EnviarMensagem(Conversa.DoProjeto(projetoA), Caio, "comentário comum no projeto");
            repo.EnviarMensagem(Conversa.DaTarefa(tarefaA), Caio, "comentário comum na tarefa");
            m.RecarregarTudo();
            Confere("6i comentário de projeto e de tarefa sem menção NÃO avisa", mostrador.Avisos.Count == 0);

            repo.EnviarMensagem(Conversa.DoProjeto(projetoA), Caio, "@Ana Lima confirma a data?", [Eu]);
            m.RecarregarTudo();
            Confere("6j comentário de projeto que me menciona avisa, com o projeto no contexto",
                mostrador.Avisos.Count == 1 && mostrador.Avisos[0].Contexto == "Projeto Reforma Alfa" && mostrador.Avisos[0].Chave == $"projeto:{projetoA:D}",
                string.Join(" | ", mostrador.Avisos.Select(a => a.Contexto)));

            // clicar no aviso
            var trouxe = 0;
            m.TrazerJanela += () => trouxe++;
            m.AbrirConversa(Conversa.Geral.Chave);
            Confere("6k clicar no aviso do chat: traz a janela e abre a Conversa", trouxe == 1 && ReferenceEquals(m.SelectedSection, conversa));

            m.AbrirConversa($"projeto:{projetoA:D}");
            var projetosVm = (ProjetosViewModel)projetosSecao.Conteudo!;
            Confere("6l clicar no aviso do projeto: abre o projeto, na aba Conversa",
                trouxe == 2 && ReferenceEquals(m.SelectedSection, projetosSecao) && projetosVm.Edicao?.Id == projetoA && projetosVm.Edicao.NaAbaConversa);
            projetosVm.FecharPainel();

            m.AbrirConversa($"tarefa:{tarefaA:D}");
            var tarefasVm = (TarefasViewModel)tarefasSecao.Conteudo!;
            Confere("6m clicar no aviso da tarefa: abre o painel da tarefa", trouxe == 3 && ReferenceEquals(m.SelectedSection, tarefasSecao) && tarefasVm.Edicao is not null);
            tarefasVm.FecharPainel();

            var secaoAntes = m.SelectedSection;
            m.AbrirConversa("coisa-que-nao-existe");
            m.AbrirConversa($"projeto:{Guid.NewGuid():D}");
            Confere("6n chave que não existe só traz a janela, sem estourar", trouxe == 5 && m.SelectedSection is not null);

            Confere("6o sem mostrador (as provas, ou quem não tem avisos) nada estoura",
                Sobrevive(() => { m.Mostrador = null; repo.EnviarMensagem(Conversa.Geral, Caio, "sem mostrador"); m.RecarregarTudo(); }));
            m.Mostrador = null;
            PreferenciasDeAvisos.UsarArquivo(Path.Combine(Path.GetTempPath(), $"verao-avisos-{Guid.NewGuid():N}.txt"));
        }

        // ---------------------------------------------------------------- 7. a caixa de mensagem: Enter envia, Shift+Enter pula a linha
        // Apertando a tecla NA TELA: os outros casos chamavam o comando de enviar direto e nunca viram o Enter virar quebra de linha.
        {
            var repo7 = new Repositorio(NovoBanco(arquivos));
            var vm7 = new ConversaViewModel(repo7, Eu, Conversa.Geral, "Conversa da equipe", "Todo o escritório lê.");
            var j7 = new Window { Width = 900, Height = 620, Content = new ConversaView { DataContext = vm7 } };
            j7.Show();
            Dispatcher.UIThread.RunJobs();
            var caixa7 = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(j7).OfType<TextBox>().First(t => t.Name == "Caixa");
            var nova = ((char)10).ToString();

            caixa7.Focus();
            caixa7.Text = "Bom dia, pessoal";
            caixa7.CaretIndex = caixa7.Text.Length;
            j7.KeyPress(Avalonia.Input.Key.Enter, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Enter, null);
            Dispatcher.UIThread.RunJobs();
            Confere("7a Enter na caixa ENVIA a mensagem (e não pula a linha)",
                vm7.Itens.Count == 1 && vm7.Itens[0].Texto == "Bom dia, pessoal", $"itens={vm7.Itens.Count} rascunho=[{vm7.Rascunho}]");
            Confere("7b a caixa esvazia depois de enviar, sem sobrar quebra de linha", vm7.Rascunho == "" && !(caixa7.Text ?? "").Contains(nova));

            caixa7.Focus();
            caixa7.Text = "linha um";
            caixa7.CaretIndex = caixa7.Text.Length;
            j7.KeyPress(Avalonia.Input.Key.Enter, Avalonia.Input.RawInputModifiers.Shift, Avalonia.Input.PhysicalKey.Enter, null);
            Dispatcher.UIThread.RunJobs();
            Confere("7c Shift+Enter PULA a linha e não envia", vm7.Itens.Count == 1 && (caixa7.Text ?? "").Contains(nova),
                $"itens={vm7.Itens.Count} texto=[{caixa7.Text}]");

            caixa7.Text = "";
            j7.KeyPress(Avalonia.Input.Key.Enter, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Enter, null);
            Dispatcher.UIThread.RunJobs();
            Confere("7d Enter com a caixa vazia não envia nada nem deixa linha em branco", vm7.Itens.Count == 1 && (caixa7.Text ?? "") == "");
            j7.Close();
        }

        // ---------------------------------------------------------------- 8. a conversa pode falhar; a troca de tela não
        {
            var bancoQuebrado = NovoBanco(arquivos);
            var repoQuebrado = new Repositorio(bancoQuebrado);
            var mQuebrado = new MainViewModel(repoQuebrado, sessao);
            var secaoConversa = mQuebrado.Sections.First(s => s.Title == "Conversa");
            var outra = mQuebrado.Sections.First(s => s.Title == "Tarefas");

            // O erro de verdade que apareceu: a leitura da conversa estoura (aqui, a tabela some).
            Executar(bancoQuebrado, "DROP TABLE leitura_conversa;");
            Exception? escapou = null;
            try
            {
                mQuebrado.SelectedSection = outra;
                mQuebrado.SelectedSection = secaoConversa;
            }
            catch (Exception e) { escapou = e; }
            Confere("8a um erro na conversa NÃO impede a tela de abrir (e não escapa para quem trocou de tela)",
                escapou is null && ReferenceEquals(mQuebrado.SelectedSection, secaoConversa), escapou?.Message ?? "");
        }

        // ---------------------------------------------------------------- 4. sem sessão (pré-visualizador)
        var semSessao = new MainViewModel(repo);
        Confere("4  sem alguém logado o menu não oferece a Conversa (mensagem precisa de autor)", semSessao.Sections.All(s => s.Title != "Conversa"));

        janelaPrincipal.Close();
        Console.WriteLine(_falhas == 0 ? "\nTODOS OS CASOS PASSARAM" : $"\n{_falhas} CASO(S) FALHARAM");
        return _falhas == 0;
    }

    private static Guid Ana() => Eu;

    private static bool Sobrevive(Action acao)
    {
        try { acao(); return true; }
        catch { return false; }
    }

    private sealed class MostradorFalso : IMostradorDeAvisos
    {
        public readonly List<AvisoDeConversa> Avisos = [];
        public void Mostrar(AvisoDeConversa aviso) => Avisos.Add(aviso);
    }

    private static Banco NovoBanco(string pasta)
    {
        var b = new Banco(Path.Combine(pasta, $"vazio-{Guid.NewGuid():N}.db"));
        using var con = b.Abrir();
        EsquemaEspelho.Criar(con);
        return b;
    }
}
