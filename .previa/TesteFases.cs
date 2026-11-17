using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Verao.App.ViewModels;
using Verao.App.Views;
using Verao.Core.Modelos;
using Verao.Data;
using Verao.Data.Servidor;

/// <summary>
/// Fases (M4): grupos de templates, fases contratadas por projeto, e a regra "quem contratou só a
/// Fase 1 não recebe os templates da Fase 3". Prova a regra pura, o repositório, as duas telas e as
/// imagens. Banco descartável em %TEMP%.
/// </summary>
public static class TesteFases
{
    private static int _falhas;

    private static void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok    " : "FALHOU")}  {nome}{(detalhe.Length > 0 ? "  -> " + detalhe : "")}");
        if (!ok) _falhas++;
    }

    private static long Contar(Banco banco, string sql)
    {
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    /// <summary>Uma tela nova, lida do banco, mostra os mesmos templates em cada fase que a tela que foi arrastada.</summary>
    private static bool RefazerEComparar(Repositorio repo, ModelosViewModel tela)
    {
        var nova = new ModelosViewModel(repo);
        string Resumir(ModelosViewModel t) =>
            string.Join("|", t.Grupos.Select(g => g.Nome + "=" + string.Join(",", g.Modelos.Select(m => m.Nome))));
        return Resumir(nova) == Resumir(tela);
    }

    private static void Foto(string pasta, string nome, Control conteudo, int largura, int altura)
    {
        var janela = new Window { Width = largura, Height = altura, Background = Avalonia.Media.Brushes.WhiteSmoke, Content = conteudo };
        janela.Show();
        janela.CaptureRenderedFrame()?.Save(Path.Combine(pasta, nome + ".png"), new PngBitmapEncoderOptions());
        janela.Close();
    }

    public static bool Rodar(string pastaCapturas)
    {
        _falhas = 0;

        // ------------------------------------------------------- a regra do estado
        Confere("1  fase não contratada e sem tarefa: não contratada", Fases.Estado(false, 0, 0) == EstadoDaFase.NaoContratada);
        Confere("1b contratada e sem tarefa: falta", Fases.Estado(true, 0, 0) == EstadoDaFase.Falta);
        Confere("1c com tarefa aberta: em andamento", Fases.Estado(true, 5, 2) == EstadoDaFase.EmAndamento);
        Confere("1d todas concluídas: executada", Fases.Estado(true, 5, 5) == EstadoDaFase.Executada);
        Confere("1e tem tarefa mesmo sem estar contratada (foi desmarcada depois): o trabalho aparece",
                Fases.Estado(false, 3, 3) == EstadoDaFase.Executada && Fases.Estado(false, 3, 1) == EstadoDaFase.EmAndamento);

        // ------------------------------------------------------------ repositório
        var banco = new Banco(Path.Combine(Path.GetTempPath(), $"gea-previa-{Guid.NewGuid():N}.db"));
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);
        var repo = new Repositorio(banco);

        // O quadro precisa de colunas (AplicarModelo cria as tarefas na primeira) e de uma que conclui.
        repo.CriarColuna("A fazer");
        var feito = repo.CriarColuna("Concluído");
        using (var con = banco.Abrir()) { using var cmd = con.CreateCommand(); cmd.CommandText = $"update coluna set conclui = 1 where id = '{feito}'"; cmd.ExecuteNonQuery(); }

        var fase1 = repo.CriarGrupoDeModelo("Fase 1 — Estudo");
        var fase3 = repo.CriarGrupoDeModelo("Fase 3 — Executivo");

        var estudo = repo.CriarModelo("Estudo preliminar");
        repo.CriarTarefaDoModelo(estudo, "Levantamento");
        repo.CriarTarefaDoModelo(estudo, "Estudo de volumetria");
        var executivo = repo.CriarModelo("Projeto executivo");
        repo.CriarTarefaDoModelo(executivo, "Detalhamento");
        var solto = repo.CriarModelo("Checklist de entrega");
        repo.CriarTarefaDoModelo(solto, "Revisão final");

        repo.DefinirGrupoDoModelo(estudo, fase1);
        repo.DefinirGrupoDoModelo(executivo, fase3);

        Confere("2  a fase do template é guardada", repo.ObterGrupoDoModelo(estudo) == fase1 && repo.ObterGrupoDoModelo(solto) is null);
        Confere("2b ModelosPorGrupo agrupa certo", repo.ModelosPorGrupo()[fase1].SequenceEqual([estudo]) && repo.ModelosPorGrupo()[fase3].SequenceEqual([executivo]));

        var projetoId = repo.CriarProjeto("Residência Vila Nova", "RVN", "Família Duarte");
        using (var con = banco.Abrir()) { using var cmd = con.CreateCommand(); cmd.CommandText = "delete from pendente"; cmd.ExecuteNonQuery(); }

        repo.FasesContratadas(projetoId);
        repo.ContarTarefasPorFase(projetoId);
        repo.PodeAplicarModelo(projetoId, estudo);
        repo.ListarGruposDeModelo();
        Confere("3  ler as fases NÃO grava nada", Contar(banco, "select count(*) from pendente") == 0);

        Confere("3b projeto sem fase contratada: template de fase NÃO pode ser aplicado", !repo.PodeAplicarModelo(projetoId, estudo));
        Confere("3c template sem fase sempre pode", repo.PodeAplicarModelo(projetoId, solto));

        var recusou = false;
        try { repo.AplicarModelo(estudo, projetoId, new DateOnly(2026, 11, 1)); } catch (InvalidOperationException) { recusou = true; }
        Confere("3d o repositório recusa aplicar template de fase não contratada (a regra não depende da tela)",
                recusou && Contar(banco, $"select count(*) from tarefa where projeto_id = '{projetoId}'") == 0);

        repo.DefinirFaseContratada(projetoId, fase1, true);
        repo.DefinirFaseContratada(projetoId, fase1, true);
        Confere("4  contratar duas vezes dá UMA linha, com o id fixo",
                Contar(banco, "select count(*) from projeto_fase") == 1
                && Contar(banco, $"select count(*) from projeto_fase where id = '{Repositorio.IdDaFaseContratada(projetoId, fase1)}'") == 1);
        Confere("4b agora o template da Fase 1 pode, o da Fase 3 continua não",
                repo.PodeAplicarModelo(projetoId, estudo) && !repo.PodeAplicarModelo(projetoId, executivo));

        var r = repo.AplicarModelo(estudo, projetoId, new DateOnly(2026, 11, 1));
        Confere("4c aplicar o da Fase 1 cria as 2 tarefas", r.Tarefas == 2);
        var contagem = repo.ContarTarefasPorFase(projetoId);
        Confere("4d a contagem por fase vê 2 tarefas, 0 concluídas", contagem[fase1] == (2, 0) && !contagem.ContainsKey(fase3));

        // conclui as tarefas: a fase vira executada
        var colunaQueConclui = repo.ListarColunas().FirstOrDefault(c => c.Conclui);
        if (colunaQueConclui is not null)
        {
            foreach (var t in repo.ListarTarefasParaCronograma().Where(t => t.ProjetoId == projetoId))
                repo.MoverTarefa(t.Id, colunaQueConclui.Id, true);
            var c2 = repo.ContarTarefasPorFase(projetoId);
            Confere("4e concluídas todas, a fase vira executada",
                    c2[fase1] == (2, 2) && Fases.Estado(true, c2[fase1].Tarefas, c2[fase1].Concluidas) == EstadoDaFase.Executada);
        }
        else Confere("4e (sem coluna que conclui no quadro de prévia: caso não aplicável)", true);

        repo.DefinirFaseContratada(projetoId, fase1, false);
        Confere("4f desmarcar a fase NÃO apaga as tarefas que já existem",
                Contar(banco, $"select count(*) from tarefa where projeto_id = '{projetoId}'") == 2
                && Contar(banco, "select count(*) from projeto_fase") == 0);
        repo.DefinirFaseContratada(projetoId, fase1, true);

        // ------------------------------------------------- apagar a fase
        repo.ExcluirGrupoDeModelo(fase3);
        Confere("5  apagar a fase NÃO apaga o template: ele fica sem fase",
                repo.ObterModelo(executivo) is not null && repo.ObterGrupoDoModelo(executivo) is null);
        Confere("5b e agora o template pode ser aplicado (já não tem fase)", repo.PodeAplicarModelo(projetoId, executivo));
        Confere("5c a outra fase não foi tocada", repo.ObterGrupoDoModelo(estudo) == fase1 && repo.ListarGruposDeModelo().Count == 1);

        // recria a Fase 3 para as telas
        fase3 = repo.CriarGrupoDeModelo("Fase 3 — Executivo");
        repo.DefinirGrupoDoModelo(executivo, fase3);

        // ------------------------------------------------ a aba Templates do projeto
        var projetos = new ProjetosViewModel(repo);
        projetos.Abrir(projetos.Projetos.First(p => p.Id == projetoId));
        var e = projetos.Edicao!;

        using (var con = banco.Abrir()) { using var cmd = con.CreateCommand(); cmd.CommandText = "delete from pendente"; cmd.ExecuteNonQuery(); }
        _ = new EdicaoProjetoViewModel(repo.ObterProjeto(projetoId)!, repo, () => { });
        Confere("6  abrir a aba NÃO grava nada", Contar(banco, "select count(*) from pendente") == 0);

        var fases = e.Fases.ToList();
        Confere("6b os grupos aparecem: Fase 1, Fase 3 e Sem fase", fases.Select(f => f.Nome).SequenceEqual(["Fase 1 — Estudo", "Fase 3 — Executivo", "Sem fase"]),
                string.Join(" | ", fases.Select(f => f.Nome)));

        var f1 = fases[0]; var f3 = fases[1]; var semFase = fases[2];
        Confere("6c a Fase 1 vem contratada, a 3 não", f1.Contratada && !f3.Contratada);
        Confere("6d template de fase não contratada fica apagado; os outros liberados",
                !f3.Modelos[0].Habilitado && f1.Modelos[0].Habilitado && semFase.Modelos.All(m => m.Habilitado));
        Confere("6e o estado da Fase 1 vem das tarefas (executada)", f1.Estado is EstadoDaFase.Executada or EstadoDaFase.EmAndamento, f1.EstadoTexto);

        var itemF3 = f3.Modelos[0];
        itemF3.Aplicado = true;   // tenta aplicar o template da Fase 3 sem ter contratado
        Confere("7  aplicar template de fase não contratada: a caixa volta e explica",
                !itemF3.Aplicado && e.RecadoModelo.Contains("não contratou")
                && Contar(banco, $"select count(*) from tarefa where projeto_id = '{projetoId}' and modelo_origem_id = '{executivo}'") == 0,
                e.RecadoModelo);

        f3.Contratada = true;
        Confere("7b contratar a Fase 3 grava, libera o template e avisa",
                repo.FasesContratadas(projetoId).Contains(fase3) && itemF3.Habilitado && e.RecadoModelo.Contains("contratada"));
        Confere("7c o estado da Fase 3 vira 'falta' (contratada, sem tarefa)", f3.Estado == EstadoDaFase.Falta);

        itemF3.Aplicado = true;
        Confere("7d agora o template da Fase 3 é aplicado", itemF3.Aplicado
                && Contar(banco, $"select count(*) from tarefa where projeto_id = '{projetoId}' and modelo_origem_id = '{executivo}'") == 1);
        Confere("7e e o estado da Fase 3 vira 'em andamento'", f3.Estado == EstadoDaFase.EmAndamento, f3.EstadoTexto);

        f3.Contratada = false;
        Confere("7f desmarcar a fase: as tarefas ficam e o estado segue pelo trabalho",
                Contar(banco, $"select count(*) from tarefa where projeto_id = '{projetoId}' and modelo_origem_id = '{executivo}'") == 1
                && f3.Estado == EstadoDaFase.EmAndamento && !f3.Modelos[0].Habilitado);
        f3.Contratada = true;

        e.SelecionarAbaCommand.Execute("templates");
        Foto(pastaCapturas, "fases-aba-templates-grande", new ProjetosView { DataContext = projetos }, 1280, 900);
        Foto(pastaCapturas, "fases-aba-templates-pequeno", new ProjetosView { DataContext = projetos }, 900, 700);

        // ------------------------------------------------ a tela Templates
        var tela = new ModelosViewModel(repo);
        Confere("8  a tela lista as fases", tela.Fases.Select(f => f.Nome).SequenceEqual(["Fase 1 — Estudo", "Fase 3 — Executivo"]));
        Foto(pastaCapturas, "fases-tela-templates", new ModelosView { DataContext = tela }, 1280, 700);

        tela.NovaFaseCommand.Execute(null);
        Confere("8b '+ fase' cria uma fase", tela.Fases.Any(f => f.Nome == "Nova fase") && repo.ListarGruposDeModelo().Count == 3);

        var nova = tela.Fases.First(f => f.Nome == "Nova fase");
        nova.Nome = "Fase 2 — Anteprojeto";
        nova.ConfirmarNome();
        Confere("8c renomear grava", repo.ListarGruposDeModelo().Any(g => g.Nome == "Fase 2 — Anteprojeto"));

        nova = tela.Fases.First(f => f.Nome == "Fase 2 — Anteprojeto");
        nova.Nome = "   ";
        nova.ConfirmarNome();
        Confere("8d nome em branco volta ao que era (não apaga o nome)", nova.Nome == "Fase 2 — Anteprojeto"
                && repo.ListarGruposDeModelo().Any(g => g.Nome == "Fase 2 — Anteprojeto"));

        tela.Abrir(solto);
        var opcao = tela.OpcoesDeFase.First(o => o.Id == fase1);
        tela.FaseDoAberto = opcao;
        Confere("8e escolher a fase no template aberto grava", repo.ObterGrupoDoModelo(solto) == fase1);
        tela.FaseDoAberto = tela.OpcoesDeFase.First(o => o.Id is null);
        Confere("8f escolher 'Sem fase' tira a fase", repo.ObterGrupoDoModelo(solto) is null);

        tela.Abrir(estudo);
        Confere("8g ao abrir um template, a caixa mostra a fase dele", tela.FaseDoAberto?.Id == fase1);
        using (var con = banco.Abrir()) { using var cmd = con.CreateCommand(); cmd.CommandText = "delete from pendente"; cmd.ExecuteNonQuery(); }
        tela.Abrir(executivo);
        tela.Abrir(estudo);
        Confere("8h só abrir e trocar de template NÃO grava a fase", Contar(banco, "select count(*) from pendente") == 0);
        Foto(pastaCapturas, "fases-template-aberto", new ModelosView { DataContext = tela }, 1280, 700);

        tela.FecharCommand.Execute(null);
        var excluir = tela.Fases.First(f => f.Nome == "Fase 2 — Anteprojeto");
        excluir.ExcluirCommand.Execute(null);
        Confere("8i apagar a fase da tela: sai da lista e os templates ficam", repo.ListarGruposDeModelo().Count == 2 && repo.ListarModelos().Count == 3);

        // ------------------------------------------------ 9. a hierarquia: fases com os templates dentro, e arrastar
        {
            var faseUm = tela.Fases.First(f => f.Id == fase1);
            var semFaseG = tela.Grupos[^1];
            Confere("9a a tela é uma hierarquia: cada fase com os seus templates, e 'Sem fase' por último",
                tela.Grupos.Count == tela.Fases.Count + 1 && semFaseG.EhSemFase && tela.Grupos.Take(tela.Fases.Count).All(g => !g.EhSemFase));
            Confere("9b cada template vem DENTRO da fase certa",
                faseUm.Modelos.Select(m => m.Id).SequenceEqual([estudo]) && semFaseG.Modelos.Any(m => m.Id == solto) && !semFaseG.Modelos.Any(m => m.Id == estudo));
            Confere("9c 'Sem fase' ganha título porque existe fase; só a fase se renomeia e se apaga",
                semFaseG.CabecalhoVisivel && faseUm.CabecalhoVisivel && faseUm.PodeEditar && !semFaseG.PodeEditar);

            using (var con = banco.Abrir()) { using var cmd = con.CreateCommand(); cmd.CommandText = "delete from pendente"; cmd.ExecuteNonQuery(); }
            Confere("9d arrastar o template solto para a Fase 1 grava a fase", tela.MoverModeloParaFase(solto, faseUm) && repo.ObterGrupoDoModelo(solto) == fase1);
            Confere("9e a lista muda NO LUGAR: sai de 'Sem fase', entra na fase em ordem alfabética, com o resumo certo",
                !semFaseG.Modelos.Any(m => m.Id == solto) && faseUm.Modelos.Count == 2 && faseUm.Modelos[0].Id == solto && faseUm.Modelos[1].Id == estudo
                && faseUm.Resumo == "2 templates" && tela.Recado.Contains("Fase 1 — Estudo"));
            Confere("9f as fases e as linhas continuam as mesmas (nada foi refeito no meio do arrastar)",
                ReferenceEquals(faseUm, tela.Grupos.First(g => !g.EhSemFase && g.Id == fase1)));

            var pendentes = Contar(banco, "select count(*) from pendente");
            Confere("9g soltar onde já está não muda nada e não grava", !tela.MoverModeloParaFase(solto, faseUm) && Contar(banco, "select count(*) from pendente") == pendentes);

            Confere("9h arrastar para 'Sem fase' tira a fase", tela.MoverModeloParaFase(solto, semFaseG) && repo.ObterGrupoDoModelo(solto) is null && semFaseG.Modelos.Any(m => m.Id == solto));
            Confere("9i arrastar de uma fase para a outra", tela.MoverModeloParaFase(estudo, tela.Fases.First(f => f.Id == fase3)) && repo.ObterGrupoDoModelo(estudo) == fase3);
            Confere("9j a fase que ficou sem templates diz isso (e a tela mostra o convite para arrastar)",
                faseUm.Vazia && faseUm.Resumo == "nenhum template");
            Foto(pastaCapturas, "fases-fase-vazia", new ModelosView { DataContext = tela }, 1280, 700);
            Confere("9k um template que não existe na tela não move nada", !tela.MoverModeloParaFase(Guid.NewGuid(), faseUm));

            // volta ao estado de antes, para as imagens e para o resto da prova
            tela.MoverModeloParaFase(estudo, faseUm);
            Confere("9l o recarregar do banco mostra a mesma coisa que a tela mostrava (o que se arrastou ficou gravado)",
                RefazerEComparar(repo, tela));

            // a fase acesa durante o arrastar
            tela.Grupos.First(g => g.Id == fase3).Destacada = true;
            Foto(pastaCapturas, "fases-arrastando", new ModelosView { DataContext = tela }, 1280, 700);
            tela.Grupos.First(g => g.Id == fase3).Destacada = false;
        }

        // 8j-8l O caso REAL: criar a fase e renomear digitando e apertando Enter NA TELA. Os casos 8a a 8d chamavam
        // ConfirmarNome direto, sem a tela, e por isso não viram o Verão fechar: refazer a lista de fases no meio do
        // KeyDown da caixa que acabou de ser digitada derrubava o aplicativo (NullReferenceException do Avalonia).
        {
            var vm = new ModelosViewModel(repo);
            var janela = new Window { Width = 1280, Height = 800, Content = new ModelosView { DataContext = vm } };
            janela.Show();
            vm.NovaFaseCommand.Execute(null);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            TextBox Caixa(string texto) => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(janela)
                .OfType<TextBox>().First(t => t.Text == texto);

            var caixa = Caixa("Nova fase");
            caixa.Focus();
            caixa.Text = "Fase 9 — Teste do Enter";
            var estourou = false;
            try
            {
                janela.KeyPress(Avalonia.Input.Key.Enter, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Enter, "\r");
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            }
            catch (Exception ex)
            {
                estourou = true;
                Console.WriteLine("      " + ex.GetType().Name + ": " + ex.Message);
            }
            Confere("8j renomear a fase com Enter na tela NÃO derruba o aplicativo", !estourou);
            Confere("8k o novo nome foi gravado, uma vez só, e a lista mostra o nome novo",
                repo.ListarGruposDeModelo().Count(g => g.Nome == "Fase 9 — Teste do Enter") == 1
                && vm.Fases.Count(f => f.Nome == "Fase 9 — Teste do Enter") == 1
                && !vm.Fases.Any(f => f.Nome == "Nova fase"));
            Confere("8l a caixa de escolha de fase do template (as opções) também mostra o nome novo",
                vm.OpcoesDeFase.Any(o => o.Nome == "Fase 9 — Teste do Enter"));

            // Sair do campo (clicar em outro lugar) também grava, sem derrubar.
            vm.NovaFaseCommand.Execute(null);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var outra = Caixa("Nova fase");
            outra.Focus();
            outra.Text = "Fase 10 — Saindo do campo";
            var estourou2 = false;
            try
            {
                var qualquer = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(janela).OfType<TextBox>().First(t => t.Text == "Fase 9 — Teste do Enter");
                qualquer.Focus();   // tira o foco da outra: dispara o LostFocus dela
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            }
            catch (Exception ex)
            {
                estourou2 = true;
                Console.WriteLine("      " + ex.GetType().Name + ": " + ex.Message);
            }
            Confere("8m sair do campo grava o nome e não derruba o aplicativo",
                !estourou2 && repo.ListarGruposDeModelo().Any(g => g.Nome == "Fase 10 — Saindo do campo"));
            janela.Close();
        }

        Console.WriteLine(_falhas == 0 ? "TODOS OS CASOS PASSARAM" : $"{_falhas} CASO(S) FALHARAM");
        return _falhas == 0;
    }
}
