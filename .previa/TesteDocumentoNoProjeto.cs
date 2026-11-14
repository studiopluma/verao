using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Verao.App.ViewModels;
using Verao.App.Views;
using Verao.Core.Geracao;
using Verao.Data;
using Verao.Data.Servidor;

/// <summary>
/// A aba Documentos da tela do projeto: lista os modelos do escritório, e "Usar neste projeto" leva à tela
/// Documentos com o modelo, o projeto e o cliente do projeto já escolhidos (e os campos já preenchidos).
/// </summary>
public static class TesteDocumentoNoProjeto
{
    private static int _falhas;

    private static void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok    " : "FALHOU")}  {nome}{(detalhe.Length > 0 ? "  -> " + detalhe : "")}");
        if (!ok) _falhas++;
    }

    public static bool Rodar(string pastaCapturas)
    {
        _falhas = 0;

        var banco = new Banco(Path.Combine(Path.GetTempPath(), $"gea-previa-{Guid.NewGuid():N}.db"));
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);
        var repo = new Repositorio(banco);

        var duarte = repo.CriarContato("Família Duarte");
        var outro = repo.CriarContato("Outro Cliente");

        var exemplos = ModelosDeExemplo.Todos();
        var modeloId = repo.CriarModeloDeDocumento("Contrato de projeto", "Contrato", "", "contrato.docx", exemplos[0].Docx);
        repo.CriarModeloDeDocumento("Recibo de pagamento", "Recibo", "", "recibo.docx", exemplos.Count > 1 ? exemplos[1].Docx : exemplos[0].Docx);

        var projetoId = repo.CriarProjeto("Residência Vila Nova", "RVN");
        var projeto = repo.ObterProjeto(projetoId)!;
        projeto.ContatoId = duarte;
        repo.SalvarProjeto(projeto);
        var sem = repo.CriarProjeto("Projeto sem cliente", "SEM");

        // ---- a aba
        var projetos = new ProjetosViewModel(repo);
        Guid? pedidoModelo = null, pedidoProjeto = null;
        projetos.UsarModeloNoProjeto = (m, p) => { pedidoModelo = m; pedidoProjeto = p; };
        projetos.Abrir(projetos.Projetos.First(p => p.Id == projetoId));
        var e = projetos.Edicao!;

        Confere("1  a aba Documentos ainda não carregou nada ao abrir o projeto", e.ModelosDeDocumento.Count == 0);
        e.SelecionarAbaCommand.Execute("documentos");
        Confere("1b abrir a aba mostra os 2 modelos do escritório", e.NaAbaDocumentos && e.ModelosDeDocumento.Count == 2 && e.TemModelosDeDocumento);

        e.UsarModeloCommand.Execute(e.ModelosDeDocumento.First(m => m.Id == modeloId));
        Confere("2  'Usar neste projeto' pede o modelo certo para o projeto certo", pedidoModelo == modeloId && pedidoProjeto == projetoId);

        // ---- a tela Documentos recebe
        var documentos = new DocumentosViewModel(repo, administrador: true);
        documentos.Preparar(modeloId, projetoId);
        Confere("3  o modelo chega escolhido", documentos.ModeloEscolhido?.Id == modeloId);
        Confere("3b o projeto chega escolhido", documentos.ProjetoEscolhido?.Id == projetoId);
        Confere("3c e com o projeto, o CLIENTE dele", documentos.ContatoEscolhido?.Id == duarte, documentos.ContatoEscolhido?.Rotulo ?? "(nenhum)");
        Confere("3d os campos automáticos já vêm preenchidos (o nome do cliente aparece)",
            documentos.CamposAutomaticos.Any(c => c.Valor.Contains("Família Duarte")),
            string.Join(" | ", documentos.CamposAutomaticos.Select(c => $"{c.Marcador}={c.Valor}")));
        Confere("3e pronto para gerar", documentos.PodeGerar);

        // um projeto sem cliente não inventa cliente
        documentos.Preparar(modeloId, sem);
        Confere("4  projeto sem cliente: o cliente fica em branco, sem inventar", documentos.ContatoEscolhido?.Id is null);

        // modelo que sumiu no meio do caminho
        documentos.Preparar(Guid.NewGuid(), projetoId);
        Confere("5  modelo que não existe mais não escolhe nada nem quebra", documentos.ModeloEscolhido is null);

        // ---- a tela
        e.SelecionarAbaCommand.Execute("documentos");
        var janela = new Window
        {
            Width = 1240, Height = 760, Background = Avalonia.Media.Brushes.WhiteSmoke,
            Content = new ProjetosView { DataContext = projetos }
        };
        janela.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Directory.CreateDirectory(pastaCapturas);
        janela.CaptureRenderedFrame()?.Save(Path.Combine(pastaCapturas, "projeto-aba-documentos.png"), new PngBitmapEncoderOptions());
        janela.Close();

        Console.WriteLine(_falhas == 0 ? "TODOS OS CASOS PASSARAM" : $"HÁ {_falhas} FALHA(S)");
        return _falhas == 0;
    }
}
