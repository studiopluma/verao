using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Verao.App.ViewModels;
using Verao.App.Views;
using Verao.Data;
using Verao.Data.Servidor;

namespace ProvaTelaReal;

/// <summary>
/// PROVA (não é parte do Verão): abre a tela de Documentos DE VERDADE (mesmos estilos, mesmo modelo de tela, mesmo
/// editor) numa janela real, sem passar pelo login, com um banco descartável. Roda um roteiro: abre um modelo no
/// editor, insere campos, salva no modelo. No meio do roteiro espera o arquivo "foto-tirada.txt" para dar tempo de
/// fotografar a tela.
/// </summary>
public static class Program
{
    private static readonly string Pasta = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "saidas"));
    private static readonly List<string> Relatorio = [];

    private static void Anota(string linha)
    {
        Relatorio.Add($"{DateTime.Now:HH:mm:ss.fff}  {linha}");
        File.WriteAllLines(Path.Combine(Pasta, "relatorio-tela-real.txt"), Relatorio);
    }

    /// <summary>Roda na thread da interface e ESPERA terminar (inclusive o que é assíncrono).</summary>
    private static Task Faz(Func<Task> f) => Dispatcher.UIThread.InvokeAsync(f);
    private static Task Faz(Action f) => Dispatcher.UIThread.InvokeAsync(f).GetTask();

    /// <summary>Lê um valor na thread da interface.</summary>
    private static T Le<T>(Func<T> f) => Dispatcher.UIThread.Invoke(f);

    [STAThread]
    public static int Main(string[] args)
    {
        Directory.CreateDirectory(Pasta);
        foreach (var f in new[] { "pronto-para-foto.txt", "foto-tirada.txt" })
            File.Delete(Path.Combine(Pasta, f));

        AppBuilder.Configure<Verao.App.App>().UsePlatformDetect().SetupWithoutStarting();

        // Banco descartável, no formato do espelho.
        var banco = new Banco(Path.Combine(Path.GetTempPath(), $"gea-telareal-{Guid.NewGuid():N}.db"));
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);
        var repo = new Repositorio(banco);
        var ana = repo.CriarMembro("Ana Exemplo", "AP", "ana@exemplo.arq");
        var membro = repo.ObterMembro(ana)!; membro.Cargo = "Arquiteta e Urbanista"; repo.SalvarMembro(membro);
        var duarte = repo.CriarContato("Família Duarte");

        var contrato = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "modelos-docx-reais",
            "01_Contrato_Projeto_Arquitetura_Modelo.docx"));
        var modeloId = repo.CriarModeloDeDocumento("Contrato de projeto de arquitetura", "Contrato", "Modelo do escritório",
            "01_Contrato_Projeto_Arquitetura_Modelo.docx", File.ReadAllBytes(contrato));
        var bytesAntes = repo.ObterConteudoDoModelo(modeloId)!;

        var vm = new DocumentosViewModel(repo, administrador: true);
        var janela = new Window { Width = 1360, Height = 900, Title = "Verão: prova da tela de Documentos", Content = new DocumentosView { DataContext = vm } };
        janela.Show();

        var cts = new CancellationTokenSource();
        _ = Task.Run(async () =>
        {
            try { await Roteiro(vm, repo, modeloId, bytesAntes, duarte); }
            catch (Exception e) { Anota("ERRO: " + e.GetType().Name + ": " + e.Message); }
            finally { Dispatcher.UIThread.Post(() => { janela.Close(); cts.Cancel(); }); }
        });

        Dispatcher.UIThread.MainLoop(cts.Token);
        return 0;
    }

    private static async Task Roteiro(DocumentosViewModel vm, Repositorio repo, Guid modeloId, byte[] bytesAntes, Guid duarte)
    {
        await Task.Delay(1500);
        await Faz(() => vm.EscolherCommand.Execute(vm.Modelos.First(m => m.Id == modeloId)));
        Anota("modelo escolhido na lista");

        await Faz(() => vm.EditarNoVeraoCommand.ExecuteAsync(null));
        Anota("clicou 'Editar aqui': editor aberto = " + Le(() => vm.Edicao.Aberta));

        // espera a ponte existir (a tela cria o navegador embutido) e o documento abrir
        for (var i = 0; i < 40 && Le(() => vm.Edicao.Ponte) is null; i++) await Task.Delay(250);
        Anota("a tela criou a ponte com o navegador embutido = " + (Le(() => vm.Edicao.Ponte) is not null)
              + " | falha do editor: '" + Le(() => vm.Edicao.FalhaDoEditor) + "'");
        await Task.Delay(7000);   // dá tempo de a página carregar e o documento abrir

        // campos de pessoa, contato e cliente do projeto, pelos comandos da própria tela
        await Faz(() => { vm.Edicao.PessoaEscolhida = vm.Edicao.Equipe.First(p => p.Nome == "Ana Exemplo"); });
        await Faz(() => { vm.Edicao.ContatoEscolhido = vm.Edicao.Contatos.First(); });
        await Faz(() => vm.Edicao.InserirCampoCommand.ExecuteAsync(vm.Edicao.CamposDaPessoa.First(c => c.Chave.EndsWith(".nome"))));
        await Task.Delay(600);
        await Faz(() => vm.Edicao.InserirCampoCommand.ExecuteAsync(vm.Edicao.CamposDaPessoa.First(c => c.Chave.EndsWith(".cargo"))));
        await Task.Delay(600);
        await Faz(() => vm.Edicao.InserirCampoCommand.ExecuteAsync(vm.Edicao.GruposDeCampos.SelectMany(g => g.Campos).First(c => c.Chave == "contato.nome")));
        await Task.Delay(600);
        Anota("3 campos inseridos; não salvo = " + Le(() => vm.Edicao.NaoSalvo) + " | recado: " + Le(() => vm.Edicao.Recado));

        // hora de fotografar a tela
        File.WriteAllText(Path.Combine(Pasta, "pronto-para-foto.txt"), "pode fotografar");
        for (var i = 0; i < 120 && !File.Exists(Path.Combine(Pasta, "foto-tirada.txt")); i++) await Task.Delay(500);

        await Faz(() => vm.Edicao.SalvarNoModeloCommand.ExecuteAsync(null));
        var depois = repo.ObterConteudoDoModelo(modeloId)!;
        File.WriteAllBytes(Path.Combine(Pasta, "tela-real-modelo-salvo.docx"), depois);
        Anota($"salvou no modelo: {bytesAntes.Length} -> {depois.Length} bytes | mudou = {!bytesAntes.AsSpan().SequenceEqual(depois)} | recado: " + Le(() => vm.Edicao.Recado));

        await Faz(() => vm.Edicao.FecharCommand.ExecuteAsync(null));
        Anota("fechou o editor; aberta = " + Le(() => vm.Edicao.Aberta));
        Anota("RESULTADO: OK");
    }
}
