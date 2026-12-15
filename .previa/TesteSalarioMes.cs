using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Verao.App;
using Verao.App.ViewModels;
using Verao.App.Views;
using Verao.Core;
using Verao.Core.Modelos;
using Verao.Data;
using Verao.Data.Servidor;

/// <summary>
/// A tela de Salário por mês: o total do mês (o que as horas feitas nele valem), o que já foi pago nele e o que falta, com
/// botões para mudar de mês. Datas fixas (o resultado não pode depender do dia em que a prova roda), banco descartável.
/// </summary>
public static class TesteSalarioMes
{
    private static int _falhas;

    private static void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok    " : "FALHOU")}  {nome}{(detalhe.Length > 0 ? "  -> " + detalhe : "")}");
        if (!ok) _falhas++;
    }

    private static void DefinirPrivado(object alvo, string propriedade, object? valor) =>
        alvo.GetType().GetProperty(propriedade)!.GetSetMethod(nonPublic: true)!.Invoke(alvo, [valor]);

    private static void Pagar(Repositorio repo, string nome, double valor, DateTime dia, string descricao = "Salário",
                              TipoLancamento tipo = TipoLancamento.Saida, bool previsto = false) =>
        repo.CriarLancamento(new Lancamento
        {
            Tipo = tipo, Valor = valor, Descricao = descricao, NomeContraparte = nome, DataTransacao = dia, Previsto = previsto
        });

    public static bool Rodar(string pastaCapturas)
    {
        _falhas = 0;
        Directory.CreateDirectory(pastaCapturas);

        // ------------------------------------------------ 1. ligar o nome do lançamento à pessoa (regra pura)
        string[] equipe = ["Maria Eduarda Barbosa Oliveira", "Maria Clara Lima", "Thiago Barbosa", "Ana Carolina Exemplo Moreira"];
        Confere("1a nome igual, sem contar acento, maiúscula e espaço sobrando",
            NomesDePessoa.EhDa("  maria EDUARDA barbosa  oliveira ", equipe[0], equipe) && NomesDePessoa.Compativel("José", "jose"));
        Confere("1b só o primeiro nome vale quando aponta para UMA pessoa ('Thiago' é o Thiago Barbosa)", NomesDePessoa.EhDa("Thiago", equipe[2], equipe));
        Confere("1c nome que serviria para duas não conta para nenhuma ('Maria' é a Eduarda ou a Clara?)",
            !NomesDePessoa.EhDa("Maria", equipe[0], equipe) && !NomesDePessoa.EhDa("Maria", equipe[1], equipe));
        Confere("1d nome e sobrenome do começo valem ('Maria Eduarda' é só a Eduarda)",
            NomesDePessoa.EhDa("Maria Eduarda", equipe[0], equipe) && !NomesDePessoa.EhDa("Maria Eduarda", equipe[1], equipe));
        Confere("1e nome de outra pessoa nunca é desta", !NomesDePessoa.EhDa("Ana Carolina Exemplo Moreira", equipe[0], equipe));
        Confere("1f nome vazio não é de ninguém", !NomesDePessoa.EhDa("", equipe[0], equipe) && !NomesDePessoa.EhDa(null, equipe[0], equipe));
        Confere("1g o começo tem de ser de palavras inteiras ('Mar' não é 'Maria')", !NomesDePessoa.Compativel("Mar", "Maria Eduarda"));

        // ------------------------------------------------ 2. os valores do mês, no repositório
        var banco = new Banco(Path.Combine(Path.GetTempPath(), $"verao-salario-mes-{Guid.NewGuid():N}.db"));
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);
        var repo = new Repositorio(banco);

        var coluna = repo.CriarColuna("A fazer");
        var projeto = repo.CriarProjeto("Casa Teste", "CT");
        var tarefa = repo.CriarTarefa("Medir", coluna, projeto);

        Guid Integrante(string nome, double valorHora, bool ligarUsuario = true)
        {
            var id = repo.CriarMembro(nome, "", "");
            var usuario = Guid.NewGuid();
            if (ligarUsuario)
            {
                using var con = banco.Abrir();
                using var cmd = con.CreateCommand();
                cmd.CommandText = "update membro set usuario_id = $u where id = $id;";
                cmd.Parameters.AddWithValue("$u", usuario.ToString());
                cmd.Parameters.AddWithValue("$id", id.ToString());
                cmd.ExecuteNonQuery();
            }
            var linhaId = repo.AdicionarLinhaProdutividade(nome, id);
            var linha = repo.ListarProdutividade().First(l => l.Id == linhaId);
            linha.RemuneracaoPorHora = true;
            linha.ValorHoraPresencial = valorHora;
            linha.ValorHoraRemoto = valorHora;
            linha.ValorRemuneracao = valorHora;
            linha.JornadaHorasDia = 8;
            linha.DiasSemana = 5;
            linha.MultiplicadorHoraExtra = 1;
            repo.SalvarLinhaProdutividade(linha);
            tarefaDe[id] = usuario;
            return id;
        }

        var maria = Integrante("Maria Eduarda Barbosa Oliveira", 30);
        var clara = Integrante("Maria Clara Lima", 40);
        var thiago = Integrante("Thiago Barbosa", 20);
        var davi = Integrante("Davi Souza", 30);
        var eva = Integrante("Eva Lima", 30);

        void Horas(Guid membro, DateTime dia, int de, int ate) =>
            repo.LancarTempo(tarefa, tarefaDe[membro], dia.AddHours(de), dia.AddHours(ate), presencial: true);

        // Maria Eduarda: outubro 16 h (2 dias de 8), novembro 12 h (8 + 4). Os dias são segunda e terça.
        Horas(maria, new DateTime(2026, 10, 5), 9, 17);
        Horas(maria, new DateTime(2026, 10, 6), 9, 17);
        Horas(maria, new DateTime(2026, 11, 2), 9, 17);
        Horas(maria, new DateTime(2026, 11, 3), 9, 13);
        // Thiago: só novembro, 5 h.
        Horas(thiago, new DateTime(2026, 11, 4), 9, 14);
        // Davi e Eva: as mesmas horas da Maria Eduarda (outubro 16 h = 480, novembro 12 h = 360)
        foreach (var quem in new[] { davi, eva })
        {
            Horas(quem, new DateTime(2026, 10, 5), 9, 17);
            Horas(quem, new DateTime(2026, 10, 6), 9, 17);
            Horas(quem, new DateTime(2026, 11, 2), 9, 17);
            Horas(quem, new DateTime(2026, 11, 3), 9, 13);
        }

        var hoje = new DateOnly(2026, 11, 16);
        Confere("2a total de outubro = horas de outubro × valor (16 h × R$ 30)", Math.Abs(repo.CalcularTotalDoMes(maria, 2026, 10, hoje) - 480) < 0.005,
            repo.CalcularTotalDoMes(maria, 2026, 10, hoje).ToString());
        Confere("2b total de novembro = só as horas de novembro (12 h × R$ 30)", Math.Abs(repo.CalcularTotalDoMes(maria, 2026, 11, hoje) - 360) < 0.005);
        Confere("2c mês sem hora vale zero", repo.CalcularTotalDoMes(maria, 2026, 9, hoje) == 0);

        // Pagamentos de novembro e de outubro, escritos de jeitos diferentes
        Pagar(repo, "Maria Eduarda Barbosa Oliveira", 100, new DateTime(2026, 11, 10), "Salário (pagamento parcial)");
        Pagar(repo, "Maria Eduarda", 50, new DateTime(2026, 11, 12), "Pix para Maria");
        Pagar(repo, "Maria", 77, new DateTime(2026, 11, 13), "Pix sem sobrenome");   // serve para duas: não conta
        Pagar(repo, "Maria Eduarda Barbosa Oliveira", 999, new DateTime(2026, 11, 25), "Salário", previsto: true);   // ainda não saiu
        Pagar(repo, "Maria Eduarda Barbosa Oliveira", 888, new DateTime(2026, 11, 14), "Reembolso", TipoLancamento.Entrada);   // entrou, não saiu
        Pagar(repo, "Thiago Barbosa", 60, new DateTime(2026, 11, 8), "");   // sem descrição
        Pagar(repo, "Thiago", 40, new DateTime(2026, 11, 9), "Adiantamento");   // só o primeiro nome
        Pagar(repo, "Maria Eduarda Barbosa Oliveira", 200, new DateTime(2026, 10, 31), "Salário");
        Pagar(repo, "Maria Eduarda Barbosa Oliveira", 700, new DateTime(2026, 9, 15), "Adiantamento");
        // Davi: 300 em outubro e 400 em novembro (700 no total, para 480 de outubro e 360 de novembro)
        Pagar(repo, "Davi Souza", 300, new DateTime(2026, 10, 31), "Salário (pagamento parcial)");
        Pagar(repo, "Davi Souza", 400, new DateTime(2026, 11, 10), "Salário");
        // Eva: pagamento completo em 31/10 (o que veio antes está quitado) e 150 em novembro
        Pagar(repo, "Eva Lima", 150, new DateTime(2026, 11, 10), "Salário (pagamento parcial)");
        {
            using var con = banco.Abrir();
            using var cmd = con.CreateCommand();
            cmd.CommandText = "insert into pagamento_membro (id, membro_id, ultimo_pagamento_em, parcial_pago) values ($i, $m, '2026-10-31T10:00:00', 0);";
            cmd.Parameters.AddWithValue("$i", Guid.NewGuid().ToString());
            cmd.Parameters.AddWithValue("$m", eva.ToString());
            cmd.ExecuteNonQuery();
        }

        Confere("2d o total de um mês não depende de pagamento nenhum: continua 360 depois de todos os pagamentos acima",
            Math.Abs(repo.CalcularTotalDoMes(maria, 2026, 11, hoje) - 360) < 0.005);
        Confere("2e já pago em novembro = parcial (100) + 'Maria Eduarda' (50); o 'Maria' solto, o previsto e a entrada ficam de fora",
            Math.Abs(repo.ObterPagoNoMes(maria, 2026, 11) - 150) < 0.005, repo.ObterPagoNoMes(maria, 2026, 11).ToString());
        Confere("2f o pago de outubro é só o de outubro (200)", Math.Abs(repo.ObterPagoNoMes(maria, 2026, 10) - 200) < 0.005);
        Confere("2g a conta de cada mês é separada: setembro tem o adiantamento de 700 e mais nada", Math.Abs(repo.ObterPagoNoMes(maria, 2026, 9) - 700) < 0.005);
        Confere("2h qualquer descrição vale, até a vazia; 'Thiago' sozinho é o Thiago Barbosa (60 + 40)",
            Math.Abs(repo.ObterPagoNoMes(thiago, 2026, 11) - 100) < 0.005);
        Confere("2i a outra Maria não herda o pagamento da primeira nem o de 'Maria'", repo.ObterPagoNoMes(clara, 2026, 11) == 0);
        Confere("2j o primeiro mês da lista é o do primeiro registro de horas", repo.PrimeiroMesDoSalario(hoje) == new DateOnly(2026, 10, 1));

        // ------------------------------------------------ 3. a tela: meses, botões e os três valores
        var sessao = new Sessao();
        DefinirPrivado(sessao, "EhAdministrador", true);
        DefinirPrivado(sessao, "Usuario", new UsuarioLogado(Guid.NewGuid(), "admin@escritorio.com"));

        var vm = new SalarioViewModel(repo, sessao, () => hoje);
        Confere("3a a lista de meses vai de outubro a novembro de 2026, o mais novo primeiro",
            vm.Meses.Select(m => m.Texto).SequenceEqual(["novembro de 2026", "outubro de 2026"]), string.Join(" | ", vm.Meses.Select(m => m.Texto)));
        Confere("3b abre no mês atual, que se diz '(este mês)', e não dá para avançar além dele",
            vm.EhMesAtual && vm.TextoDoMes == "novembro de 2026 (este mês)" && !vm.PodeAvancarMes && vm.PodeVoltarMes);

        SalarioLinhaViewModel Linha(Guid id) => vm.Linhas.First(l => l.Id == id);
        string R(double v) => Numeros.FormatarMoeda(v);
        // Os pagamentos abatem o trabalho mais antigo primeiro: Maria Eduarda pagou 1.050 (700 + 200 + 150) para 480 + 360 de trabalho
        Confere("3c em novembro, a Maria Eduarda mostra total 360, já pago 360 (todo o mês), a pagar 0 e 210 de adiantamento",
            Linha(maria).MesTotalTexto == R(360) && Linha(maria).MesPagoTexto == R(360) && Linha(maria).MesAPagarTexto == R(0)
            && Linha(maria).MesPagoAMaisTexto.Contains(R(210)),
            $"{Linha(maria).MesTotalTexto} / {Linha(maria).MesPagoTexto} / {Linha(maria).MesAPagarTexto} / {Linha(maria).MesPagoAMaisTexto}");

        vm.MesAnteriorCommand.Execute(null);
        Confere("3d o botão de mês anterior leva a outubro e TODAS as linhas mudam juntas",
            vm.MesEscolhido!.Mes == 10 && !vm.EhMesAtual && vm.TextoDoMes == "outubro de 2026"
            && Linha(maria).MesTotalTexto == R(480) && Linha(maria).MesPagoTexto == R(480) && Linha(maria).MesAPagarTexto == R(0)
            && !Linha(maria).TemMesPagoAMais
            && Linha(thiago).MesTotalTexto == R(0) && Linha(thiago).MesPagoTexto == R(0));
        Confere("3e em outubro não há mais para onde voltar", !vm.PodeVoltarMes && vm.PodeAvancarMes);
        vm.MesAnteriorCommand.Execute(null);
        Confere("3f voltar além do primeiro mês não faz nada", vm.MesEscolhido!.Mes == 10);

        vm.MesSeguinteCommand.Execute(null);
        Confere("3g o botão de mês seguinte volta a novembro", vm.EhMesAtual && Linha(maria).MesTotalTexto == R(360));

        vm.MesEscolhido = vm.Meses.First(m => m.Mes == 10);
        Confere("3h escolher o mês na lista funciona do mesmo jeito", Linha(maria).MesPagoTexto == R(480));
        vm.IrParaMesAtualCommand.Execute(null);
        Confere("3i 'Mês atual' volta de qualquer mês", vm.EhMesAtual && Linha(maria).MesAPagarTexto == R(0));

        // Antes do primeiro mês com horas não há o que pagar: o adiantamento de setembro (700) abate o trabalho de outubro
        Linha(maria).DefinirMes(2026, 9);
        Confere("3j setembro: sem trabalho, nada pago e nada a pagar (o adiantamento de setembro foi para outubro)",
            Linha(maria).MesTotalTexto == R(0) && Linha(maria).MesPagoTexto == R(0) && Linha(maria).MesAPagarTexto == R(0)
            && !Linha(maria).TemMesPagoAMais);
        Linha(maria).DefinirMes(2026, 11);

        // O "a receber" (o que o QR cobra) continua o de sempre e NÃO muda com o mês
        var receberAntes = Linha(maria).AReceberTexto;
        vm.MesAnteriorCommand.Execute(null);
        Confere("3k o 'a receber' da linha (e o QR) não muda com o mês escolhido", Linha(maria).AReceberTexto == receberAntes);
        vm.IrParaMesAtualCommand.Execute(null);

        // Um pagamento novo aparece no 'pago no mês' na próxima atualização (o que o sincronismo faz)
        Pagar(repo, "Maria Eduarda Barbosa Oliveira", 110, new DateTime(2026, 11, 15));
        vm.Carregar();
        Confere("3l um pagamento novo (110) engorda o adiantamento do mês de hoje (210 + 110 = 320) sem trocar de mês",
            Linha(maria).MesPagoAMaisTexto.Contains(R(320)) && Linha(maria).MesAPagarTexto == R(0) && vm.EhMesAtual);

        Confere("3m recarregar a tela NÃO tira a pessoa do mês em que estava",
            vm.EhMesAtual && vm.Linhas.Count == 5);
        vm.MesAnteriorCommand.Execute(null);
        vm.Carregar();
        Confere("3n nem em outubro", vm.MesEscolhido!.Mes == 10 && Linha(maria).MesTotalTexto == R(480));
        vm.IrParaMesAtualCommand.Execute(null);

        // A regra que o dono pediu: pagamento abate o trabalho mais antigo, mesmo que o dinheiro tenha saído depois
        // Davi: 300 pagos em outubro e 400 em novembro (700) para 480 + 360 de trabalho
        Linha(davi).DefinirMes(2026, 10);
        Confere("3p outubro do Davi: 300 saíram em outubro, mas os 400 de novembro quitam o resto de outubro: já pago 480, a pagar 0",
            Linha(davi).MesTotalTexto == R(480) && Linha(davi).MesPagoTexto == R(480) && Linha(davi).MesAPagarTexto == R(0),
            $"{Linha(davi).MesTotalTexto} / {Linha(davi).MesPagoTexto} / {Linha(davi).MesAPagarTexto}");
        Linha(davi).DefinirMes(2026, 11);
        Confere("3q novembro do Davi: só 220 dos 400 sobraram para novembro (os outros 180 foram para outubro): já pago 220, a pagar 140, sem 'pago a mais'",
            Linha(davi).MesTotalTexto == R(360) && Linha(davi).MesPagoTexto == R(220) && Linha(davi).MesAPagarTexto == R(140)
            && !Linha(davi).TemMesPagoAMais,
            $"{Linha(davi).MesTotalTexto} / {Linha(davi).MesPagoTexto} / {Linha(davi).MesAPagarTexto}");

        // Eva: pagamento completo em 31/10 quita tudo o que veio antes; depois dele só o que saiu abate trabalho novo
        Linha(eva).DefinirMes(2026, 10);
        Confere("3r outubro da Eva: o pagamento completo de 31/10 quitou as horas de outubro",
            Linha(eva).MesTotalTexto == R(480) && Linha(eva).MesPagoTexto == R(480) && Linha(eva).MesAPagarTexto == R(0));
        Linha(eva).DefinirMes(2026, 11);
        Confere("3s novembro da Eva: 150 pagos depois do pagamento completo: já pago 150, a pagar 210",
            Linha(eva).MesTotalTexto == R(360) && Linha(eva).MesPagoTexto == R(150) && Linha(eva).MesAPagarTexto == R(210),
            $"{Linha(eva).MesTotalTexto} / {Linha(eva).MesPagoTexto} / {Linha(eva).MesAPagarTexto}");

        // Quem não tem valor por hora cadastrado não ganha números inventados
        var semValor = repo.CriarMembro("Sem Valor", "", "");
        vm.Carregar();
        Confere("3o integrante sem valor por hora não mostra os três valores", !Linha(semValor).TemResumoDoMes);

        // ------------------------------------------------ 4. imagens
        var janela = new Window { Width = 1500, Height = 860, Background = Avalonia.Media.Brushes.WhiteSmoke, Content = new SalarioView { DataContext = vm } };
        janela.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        janela.CaptureRenderedFrame()?.Save(Path.Combine(pastaCapturas, "salario-mes-atual.png"), new PngBitmapEncoderOptions());

        vm.MesAnteriorCommand.Execute(null);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        janela.CaptureRenderedFrame()?.Save(Path.Combine(pastaCapturas, "salario-mes-anterior.png"), new PngBitmapEncoderOptions());

        // A lista de meses aberta (o contraste do popup é conferido em -- listas-suspensas)
        var combo = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(janela).OfType<ComboBox>().First(c => c.ItemsSource == vm.Meses);
        combo.IsDropDownOpen = true;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        janela.CaptureRenderedFrame()?.Save(Path.Combine(pastaCapturas, "salario-mes-lista.png"), new PngBitmapEncoderOptions());
        janela.Close();

        Console.WriteLine(_falhas == 0 ? "\nTODOS OS CASOS PASSARAM" : $"\n{_falhas} CASO(S) FALHARAM");
        return _falhas == 0;
    }

    private static readonly Dictionary<Guid, Guid> tarefaDe = [];
}
