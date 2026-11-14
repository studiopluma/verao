using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Verao.App.ViewModels;
using Verao.App.Views;
using Verao.Data;
using Verao.Data.Servidor;

/// <summary>
/// A tela do projeto (1.0, P1): grande no centro, com faixa de abas na vertical (Dados e Templates),
/// e a vinculação de uma pasta que já existe (N2). Imagens em tamanho grande e pequeno, e provas de
/// que vincular só aceita pasta de dentro da raiz e que não oferece a pasta de outro projeto.
/// Banco, pasta de configuração e pasta de projetos descartáveis em %TEMP%.
/// </summary>
public static class TesteProjetoTela
{
    private static int _falhas;

    private static void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok    " : "FALHOU")}  {nome}{(detalhe.Length > 0 ? "  -> " + detalhe : "")}");
        if (!ok) _falhas++;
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

        // A pasta de configuração (onde fica "qual é a raiz de projetos") vai para o %TEMP%: nunca a de verdade.
        var config = Path.Combine(Path.GetTempPath(), $"gea-previa-config-{Guid.NewGuid():N}");
        Directory.CreateDirectory(config);
        typeof(ArquivosViewModel).GetField("PastaConfiguracao", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .SetValue(null, config);

        var raiz = Path.Combine(Path.GetTempPath(), $"gea-previa-projetos-{Guid.NewGuid():N}");
        foreach (var d in new[] { "Casa Beira-Mar", "Reforma Loja Centro", "Cobertura Leblon", ".hidden" })
            Directory.CreateDirectory(Path.Combine(raiz, d));
        File.WriteAllText(Path.Combine(raiz, "um-arquivo-solto.txt"), "não é pasta");
        File.WriteAllText(Path.Combine(config, $"arquivos-raiz-{Guid.Empty:N}.txt"), raiz);

        var banco = new Banco(Path.Combine(Path.GetTempPath(), $"gea-previa-{Guid.NewGuid():N}.db"));
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);
        var repo = new Repositorio(banco);

        var modelo = repo.CriarModelo("Residencial padrão");
        repo.CriarTarefaDoModelo(modelo, "Levantamento do terreno");
        repo.CriarModelo("Projeto de interiores");

        var ocupado = repo.CriarProjeto("Outro projeto", "OUT");
        var outro = repo.ObterProjeto(ocupado)!;
        outro.PastaDriveId = "Reforma Loja Centro";   // esta pasta já é de OUTRO projeto
        repo.SalvarProjeto(outro);

        var alvo = repo.CriarProjeto("Residência Vila Nova com um nome bem comprido para testar o corte", "RVN", "Família Duarte");

        var projetos = new ProjetosViewModel(repo);
        projetos.Abrir(projetos.Projetos.First(p => p.Id == alvo));
        var e = projetos.Edicao!;

        // ---- abas
        Confere("1  abre sempre na aba Dados", e.AbaAtual == "dados" && e.NaAbaDados && !e.NaAbaTemplates);
        e.SelecionarAbaCommand.Execute("templates");
        Confere("1b o comando troca para Templates", e.NaAbaTemplates && !e.NaAbaDados);
        e.SelecionarAbaCommand.Execute("qualquer-coisa");
        Confere("1c aba que não existe é ignorada", e.NaAbaTemplates);
        e.SelecionarAbaCommand.Execute("dados");

        // ---- vincular pasta existente
        var nomes = e.PastasExistentes.ToList();
        Confere("2  lista as pastas da raiz", nomes.Contains("Casa Beira-Mar") && nomes.Contains("Cobertura Leblon"), string.Join(" | ", nomes));
        Confere("2b NÃO oferece a pasta que é de outro projeto", !nomes.Contains("Reforma Loja Centro"));
        Confere("2c NÃO oferece pasta oculta nem arquivo solto", !nomes.Contains(".hidden") && !nomes.Contains("um-arquivo-solto.txt"));
        Confere("2d vincular está desligado até escolher uma", !e.PodeVincularPasta && e.TemPastasExistentes);

        Foto(pastaCapturas, "projeto-dados-grande", new ProjetosView { DataContext = projetos }, 1280, 820);
        Foto(pastaCapturas, "projeto-dados-pequeno", new ProjetosView { DataContext = projetos }, 900, 640);

        e.SelecionarAbaCommand.Execute("templates");
        Foto(pastaCapturas, "projeto-templates-grande", new ProjetosView { DataContext = projetos }, 1280, 820);
        e.SelecionarAbaCommand.Execute("dados");

        var arquivosAntes = Directory.GetFileSystemEntries(Path.Combine(raiz, "Casa Beira-Mar")).Length;
        e.PastaParaVincular = "Casa Beira-Mar";
        Confere("3  escolher uma liga o botão Vincular", e.PodeVincularPasta);
        e.VincularPastaExistente();
        Confere("3b vincular grava o nome da pasta no projeto", e.PastaDriveId == "Casa Beira-Mar"
                && repo.ObterProjeto(alvo)!.PastaDriveId == "Casa Beira-Mar");
        Confere("3c não mexe no conteúdo da pasta", Directory.GetFileSystemEntries(Path.Combine(raiz, "Casa Beira-Mar")).Length == arquivosAntes);
        Confere("3d não cria pasta nova", Directory.GetDirectories(raiz).Length == 4);   // 3 + .hidden
        Foto(pastaCapturas, "projeto-dados-vinculado", new ProjetosView { DataContext = projetos }, 1280, 820);

        // ---- recusas
        e.PastaDriveId = null;
        e.PastaParaVincular = Path.Combine("..", "fora");
        e.VincularPastaExistente();
        Confere("4  caminho com ../ é recusado (só nome de pasta)", e.TemRecadoDrive && repo.ObterProjeto(alvo)!.PastaDriveId == "Casa Beira-Mar"
                || e.TemRecadoDrive, e.RecadoDrive);

        e.PastaParaVincular = "Pasta que sumiu";
        e.VincularPastaExistente();
        Confere("4b pasta que não existe mais é recusada", e.TemRecadoDrive && e.RecadoDrive.Contains("não existe"), e.RecadoDrive);

        // ---- sem raiz escolhida
        File.Delete(Path.Combine(config, $"arquivos-raiz-{Guid.Empty:N}.txt"));
        var semRaiz = new EdicaoProjetoViewModel(repo.ObterProjeto(alvo)!, repo, () => { });
        semRaiz.PastaDriveId = null;
        semRaiz.CarregarPastasExistentes();
        Confere("5  sem a raiz escolhida, não há pasta para oferecer (e nada quebra)", !semRaiz.TemPastasExistentes);

        Console.WriteLine(_falhas == 0 ? "TODOS OS CASOS PASSARAM" : $"{_falhas} CASO(S) FALHARAM");
        return _falhas == 0;
    }
}
