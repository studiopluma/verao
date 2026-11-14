using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Verao.App.ViewModels;
using Verao.App.Views;
using Verao.Core.Modelos;
using Verao.Data;
using Verao.Data.Servidor;

/// <summary>
/// Acompanhamento por projeto (1.0): numeração das reuniões, propostas de layout com limite, e o
/// e-mail mensal. Prova a lógica pura, o repositório (ler não grava; id fixo; cascata local), a aba
/// e as imagens. Banco descartável em %TEMP%; nada de rede.
/// </summary>
public static class TesteAcompanhamento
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

    private static void Foto(string pasta, string nome, Control conteudo, int largura, int altura)
    {
        var janela = new Window { Width = largura, Height = altura, Background = Avalonia.Media.Brushes.WhiteSmoke, Content = conteudo };
        janela.Show();
        janela.CaptureRenderedFrame()?.Save(Path.Combine(pasta, nome + ".png"), new PngBitmapEncoderOptions());
        janela.Close();
    }

    private static Reuniao R(TipoReuniao tipo, string dia, int segundo = 0, string resumo = "") => new()
    {
        Id = Guid.NewGuid(), Tipo = tipo, RealizadaEm = DateOnly.Parse(dia),
        CriadoEm = new DateTime(2026, 1, 1, 10, 0, segundo), Resumo = resumo,
    };

    public static bool Rodar(string pastaCapturas)
    {
        _falhas = 0;

        // ------------------------------------------------------------ numeração
        {
            var a = R(TipoReuniao.Video, "2026-10-01");
            var b = R(TipoReuniao.Presencial, "2026-10-05");
            var c = R(TipoReuniao.Video, "2026-10-12");
            var d = R(TipoReuniao.Presencial, "2026-10-20");
            var r5 = R(TipoReuniao.Video, "2026-10-30");

            var n = Numeracao.Numerar([c, r5, a, d, b]);   // de propósito fora de ordem
            Confere("1  numera por tipo, na ordem em que aconteceram",
                    string.Join(", ", n.Select(x => x.Rotulo)) == "VÍDEO 1, PRESENCIAL 1, VÍDEO 2, PRESENCIAL 2, VÍDEO 3",
                    string.Join(", ", n.Select(x => x.Rotulo)));

            var misturada = Numeracao.Numerar([d, a, r5, b, c]).ToDictionary(x => x.Reuniao.Id, x => x.Rotulo);
            Confere("1b a ordem de chegada não muda o número", n.All(x => misturada[x.Reuniao.Id] == x.Rotulo));

            var semOMeio = Numeracao.Numerar([a, b, d, r5]);   // apagou a de 12/10
            Confere("1c apagar uma reunião renumera as seguintes (VÍDEO 3 vira VÍDEO 2)",
                    semOMeio.First(x => x.Reuniao.Id == r5.Id).Rotulo == "VÍDEO 2");

            var empate1 = R(TipoReuniao.Video, "2026-11-01", 1);
            var empate2 = R(TipoReuniao.Video, "2026-11-01", 2);
            var par = Numeracao.Numerar([empate2, empate1]);
            Confere("1d no mesmo dia vale a hora do registro", par[0].Reuniao.Id == empate1.Id && par[0].Numero == 1);
            Confere("1e telefone tem o seu próprio contador",
                    Numeracao.Numerar([R(TipoReuniao.Telefone, "2026-10-01"), a])[1].Rotulo.StartsWith("VÍDEO 1")
                    || Numeracao.Numerar([R(TipoReuniao.Telefone, "2026-10-01")])[0].Rotulo == "TELEFONE 1");
        }

        // ------------------------------------------------------------ propostas
        {
            var sem = new AcompanhamentoProjeto { PropostasEnviadas = 8 };
            Confere("2  sem limite definido, nunca passa", !sem.TemLimite && !sem.PassouDoLimite);
            var carol = new AcompanhamentoProjeto { PropostasEnviadas = 8, PropostasContratadas = 4 };
            Confere("2b o caso da Carol: 8 de 4 passou em 4", carol.PassouDoLimite && carol.Excedentes == 4);
            var justo = new AcompanhamentoProjeto { PropostasEnviadas = 4, PropostasContratadas = 4 };
            Confere("2c exatamente no limite NÃO é excesso", !justo.PassouDoLimite && justo.Excedentes == 0);
        }

        // ---------------------------------------------------------- e-mail mensal
        {
            var rs = Numeracao.Numerar([
                R(TipoReuniao.Video, "2026-10-01", 0, "Aprovado o estudo preliminar."),
                R(TipoReuniao.Presencial, "2026-10-12", 0, ""),
            ]);
            var texto = EmailMensal.Montar("Família Duarte", "Residência Vila Nova", rs,
                new AcompanhamentoProjeto { PropostasEnviadas = 8, PropostasContratadas = 4 });

            Confere("3  cumprimenta pelo primeiro nome", texto.StartsWith("Olá, Família!"));
            Confere("3b cita o projeto", texto.Contains("Residência Vila Nova"));
            Confere("3c lista as reuniões com número e data", texto.Contains("VÍDEO 1 (01/10/2026): Aprovado o estudo preliminar.")
                    && texto.Contains("PRESENCIAL 1 (12/10/2026)"));
            Confere("3d reunião sem resumo não deixa dois-pontos solto", !texto.Contains("PRESENCIAL 1 (12/10/2026):"));
            Confere("3e avisa o excesso de propostas e sugere acréscimo",
                    texto.Contains("8 enviadas, de 4 previstas") && texto.Contains("4 propostas além do contratado") && texto.Contains("acréscimo"));

            var tranquilo = EmailMensal.Montar("Maria Souza", "Casa", [],
                new AcompanhamentoProjeto { PropostasEnviadas = 2, PropostasContratadas = 4 });
            Confere("3f dentro do limite não fala em acréscimo", !tranquilo.Contains("acréscimo") && tranquilo.Contains("2 enviadas, de 4"));
            Confere("3g sem reuniões, a seção some", !tranquilo.Contains("Reuniões:"));

            var semNome = EmailMensal.Montar("   ", "Casa", [], new AcompanhamentoProjeto());
            Confere("3h sem nome de cliente, não sai 'Olá, !'", semNome.StartsWith("Olá!") && !semNome.Contains("propostas"));
        }

        // ------------------------------------------------------------ repositório
        var banco = new Banco(Path.Combine(Path.GetTempPath(), $"gea-previa-{Guid.NewGuid():N}.db"));
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);
        var repo = new Repositorio(banco);

        var contato = repo.CriarContato("Família Duarte");
        var ct = repo.ListarContatos().First(c => c.Id == contato);
        ct.Email = "duarte@exemplo.com"; ct.Telefone = "11999998888";
        ct.Logradouro = "Rua das Flores"; ct.Numero = "120"; ct.Bairro = "Jardins"; ct.Cidade = "São Paulo"; ct.Uf = "SP";
        repo.SalvarContato(ct);

        var projetoId = repo.CriarProjeto("Residência Vila Nova", "RVN", "Família Duarte");
        var proj = repo.ObterProjeto(projetoId)!;
        proj.ContatoId = contato;
        repo.SalvarProjeto(proj);

        using (var con = banco.Abrir()) { using var cmd = con.CreateCommand(); cmd.CommandText = "delete from pendente"; cmd.ExecuteNonQuery(); }

        var vazio = repo.ObterAcompanhamento(projetoId);
        repo.ListarReunioes(projetoId);
        repo.ListarAcompanhamentos();
        repo.ContarReunioesPorProjeto();
        Confere("4  ler NÃO grava nada (sem linha, sem fila)",
                vazio.PropostasEnviadas == 0 && Contar(banco, "select count(*) from acompanhamento_projeto") == 0
                && Contar(banco, "select count(*) from pendente") == 0);

        repo.SalvarPropostas(projetoId, 3, 4);
        repo.SalvarPropostas(projetoId, 8, 4);
        Confere("5  salvar propostas cria UMA linha, e repetir atualiza",
                Contar(banco, "select count(*) from acompanhamento_projeto") == 1
                && repo.ObterAcompanhamento(projetoId) is { PropostasEnviadas: 8, PropostasContratadas: 4 });
        Confere("5b a linha tem como id o do próprio projeto",
                Contar(banco, $"select count(*) from acompanhamento_projeto where id = '{projetoId}'") == 1);
        repo.SalvarPropostas(projetoId, -5, -1);
        Confere("5c valor negativo vira zero", repo.ObterAcompanhamento(projetoId) is { PropostasEnviadas: 0, PropostasContratadas: 0 });
        repo.SalvarPropostas(projetoId, 8, 4);

        repo.AdicionarReuniao(projetoId, TipoReuniao.Video, new DateOnly(2026, 10, 1), "Estudo aprovado");
        repo.AdicionarReuniao(projetoId, TipoReuniao.Presencial, new DateOnly(2026, 10, 12), "");
        repo.AdicionarReuniao(projetoId, TipoReuniao.Video, new DateOnly(2026, 10, 30), "Ajustes na fachada");
        var lista = repo.ListarReunioes(projetoId);
        Confere("6  reuniões voltam numeradas", string.Join(", ", lista.Select(x => x.Rotulo)) == "VÍDEO 1, PRESENCIAL 1, VÍDEO 2");
        Confere("6b contagem por projeto", repo.ContarReunioesPorProjeto()[projetoId] == 3);

        var segunda = lista.First(x => x.Rotulo == "PRESENCIAL 1").Reuniao;
        segunda.Resumo = "Definido o paisagismo";
        repo.SalvarReuniao(segunda);
        Confere("6c editar o resumo grava", repo.ListarReunioes(projetoId).First(x => x.Rotulo == "PRESENCIAL 1").Reuniao.Resumo == "Definido o paisagismo");

        // ------------------------------------------------------------ a aba
        var projetos = new ProjetosViewModel(repo);
        projetos.Abrir(projetos.Projetos.First(p => p.Id == projetoId));
        var e = projetos.Edicao!;
        var acomp = e.Acompanhamento;

        Confere("7  a aba lê o cliente de Contatos (não digitado de novo)",
                acomp.TemClienteCadastrado && acomp.ClienteEmail == "duarte@exemplo.com" && acomp.ClienteTelefone == "11999998888"
                && acomp.ClienteEndereco.Contains("Rua das Flores") && acomp.ClienteEndereco.Contains("São Paulo"),
                acomp.ClienteEndereco);
        Confere("7b a reunião mais recente aparece primeiro", acomp.Reunioes.First().Rotulo == "VÍDEO 2");
        Confere("7c propostas e aviso de limite", acomp.PropostasEnviadas == 8 && acomp.PassouDoLimite && acomp.AvisoDeLimite.Contains("4"));
        Confere("7d o e-mail diz para quem é, com cliente e projeto", acomp.Para.Contains("Família Duarte") && acomp.Para.Contains("Residência Vila Nova"));
        Confere("7e o texto do e-mail já traz as reuniões e o excesso",
                acomp.EmailMensal.Contains("VÍDEO 2 (30/10/2026): Ajustes na fachada") && acomp.EmailMensal.Contains("acréscimo"));

        using (var con = banco.Abrir()) { using var cmd = con.CreateCommand(); cmd.CommandText = "delete from pendente"; cmd.ExecuteNonQuery(); }
        var reabre = new EdicaoProjetoViewModel(repo.ObterProjeto(projetoId)!, repo, () => { });
        _ = reabre.Acompanhamento;
        Confere("7f abrir a aba NÃO grava nada (desenhar a tela é leitura)", Contar(banco, "select count(*) from pendente") == 0);

        e.SelecionarAbaCommand.Execute("acompanhamento");
        Confere("8  a aba abre pelo comando", e.NaAbaAcompanhamento && !e.NaAbaDados);

        acomp.ResumoNovo = "Cliente pediu nova cor";
        acomp.TipoNovaIndice = 2;
        acomp.DataNova = new DateTime(2026, 11, 5);
        acomp.AdicionarReuniaoCommand.Execute(null);
        Confere("8b adicionar reunião: entra na lista, numerada, e limpa o campo",
                acomp.Reunioes.Any(r => r.Rotulo == "TELEFONE 1") && acomp.ResumoNovo == "");
        Confere("8c o e-mail já inclui a reunião nova", acomp.EmailMensal.Contains("TELEFONE 1 (05/11/2026): Cliente pediu nova cor"));

        acomp.MenosUmaPropostaCommand.Execute(null);
        Confere("8d botão − grava a nova contagem", repo.ObterAcompanhamento(projetoId).PropostasEnviadas == 7);
        for (var i = 0; i < 4; i++) acomp.MenosUmaPropostaCommand.Execute(null);
        Confere("8e voltou a 3 de 4: some o aviso de limite", acomp.PropostasEnviadas == 3 && !acomp.PassouDoLimite && acomp.AvisoDeLimite.Length == 0);

        var item = acomp.Reunioes.First(r => r.Rotulo == "VÍDEO 1");
        item.Resumo = "Estudo aprovado com ressalvas";
        item.ConfirmarResumo();
        Confere("8f editar o resumo na lista grava e atualiza o e-mail",
                repo.ListarReunioes(projetoId).First(x => x.Rotulo == "VÍDEO 1").Reuniao.Resumo == "Estudo aprovado com ressalvas"
                && acomp.EmailMensal.Contains("Estudo aprovado com ressalvas"));
        using (var con = banco.Abrir()) { using var cmd = con.CreateCommand(); cmd.CommandText = "delete from pendente"; cmd.ExecuteNonQuery(); }
        item.ConfirmarResumo();
        Confere("8g sair do campo sem mudar nada NÃO grava", Contar(banco, "select count(*) from pendente") == 0);

        acomp.ExcluirReuniaoCommand.Execute(acomp.Reunioes.First(r => r.Rotulo == "TELEFONE 1"));
        Confere("8h excluir a reunião tira da lista e do e-mail", acomp.Reunioes.All(r => r.Rotulo != "TELEFONE 1") && !acomp.EmailMensal.Contains("TELEFONE"));

        acomp.PropostasEnviadas = 8;   // de volta ao caso do excesso, para a imagem
        Foto(pastaCapturas, "acompanhamento-grande", new ProjetosView { DataContext = projetos }, 1280, 900);
        Foto(pastaCapturas, "acompanhamento-pequeno", new ProjetosView { DataContext = projetos }, 900, 640);

        // ---------------------------------------------- resumo no cartão do quadro
        projetos.FecharPainel();
        projetos.Carregar();
        var cartao = projetos.Projetos.First(p => p.Id == projetoId);
        Confere("10 o cartão resume o acompanhamento", cartao.AcompanhamentoTexto == "Propostas 8 de 4 · 3 reuniões", cartao.AcompanhamentoTexto);
        Confere("10b passou do limite: o cartão sinaliza", cartao.PropostasAlemDoLimite && cartao.TemAcompanhamento);

        var outroId = repo.CriarProjeto("Sem nada registrado", "SNR", "Fulano");
        projetos.Carregar();
        var limpo = projetos.Projetos.First(p => p.Id == outroId);
        Confere("10c projeto sem registro não ganha linha de zeros", !limpo.TemAcompanhamento && limpo.AcompanhamentoTexto == "");

        repo.SalvarPropostas(outroId, 2, 0);
        projetos.Carregar();
        Confere("10d só propostas, sem limite: 'Propostas 2'", projetos.Projetos.First(p => p.Id == outroId).AcompanhamentoTexto == "Propostas 2");
        Foto(pastaCapturas, "projetos-cartoes-acompanhamento", new ProjetosView { DataContext = projetos }, 1280, 520);

        // ------------------------------------------------- excluir o projeto
        repo.ExcluirProjeto(projetoId);
        Confere("9  excluir o projeto leva reuniões e propostas daqui também",
                Contar(banco, $"select count(*) from reuniao where projeto_id = '{projetoId}'") == 0
                && Contar(banco, $"select count(*) from acompanhamento_projeto where id = '{projetoId}'") == 0
                && Contar(banco, $"select count(*) from acompanhamento_projeto where id = '{outroId}'") == 1);   // o do outro fica

        Console.WriteLine(_falhas == 0 ? "TODOS OS CASOS PASSARAM" : $"{_falhas} CASO(S) FALHARAM");
        return _falhas == 0;
    }
}
