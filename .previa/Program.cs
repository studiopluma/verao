using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Verao.App.ViewModels;
using Verao.App.Views;
using Verao.Data;
using Verao.Data.Servidor;

if (args.Contains("teste"))
{
    Teste.Cronometro();
    return;
}

// Banco descartável, com o mesmo formato do espelho — nunca o do escritório.
var caminho = Path.Combine(Path.GetTempPath(), $"gea-previa-{Guid.NewGuid():N}.db");
var banco = new Banco(caminho);
using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);

var repo = new Repositorio(banco);
repo.SemearSePrimeiraVez();

AppBuilder.Configure<Verao.App.App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();

// As capturas ficam ao lado do programa, não dentro de "bin": é lá que quem
// for olhar vai procurar, e o que fica em "bin" some no primeiro "dotnet
// clean" — junto com a prova de que a tela foi conferida.
var raiz = AppContext.BaseDirectory;
while (raiz is not null && !File.Exists(Path.Combine(raiz, "Previa.csproj")))
    raiz = Path.GetDirectoryName(raiz.TrimEnd(Path.DirectorySeparatorChar));

var pasta = Path.Combine(raiz ?? AppContext.BaseDirectory, "capturas");
Directory.CreateDirectory(pasta);

if (args.Contains("template"))
{
    Template();
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("cronograma"))
{
    Cronograma(args.Contains("depois") ? "depois" : "antes");
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

Tempo();
Console.WriteLine($"Capturas em {pasta}");

// ------------------------------------------------------------- cronograma

// A tela de Cronograma antes e depois da extração do Gantt, para provar que
// ela não mudou de aparência. O banco semeado nasce sem início nem corrente:
// sem isso, todas as barras cairiam empilhadas no dia de hoje.
void Cronograma(string marca)
{
    var duracoes = new[] { 5, 8, 3, 10, 4, 6, 2 };

    foreach (var projeto in repo.ListarCronograma().Select(r => r.Tarefa)
                                .Where(t => t.ProjetoId is not null)
                                .GroupBy(t => t.ProjetoId!.Value))
    {
        Guid? anterior = null;
        var i = 0;

        foreach (var t in projeto)
        {
            t.Inicio = anterior is null
                ? DateOnly.FromDateTime(DateTime.Today.AddDays(-4))
                : null;
            t.DuracaoDias = duracoes[i % duracoes.Length];
            t.FolgaDias = i == 2 ? 2 : 0;
            t.DependeDe = anterior;
            repo.SalvarTarefa(t);
            anterior = t.Id;
            i++;
        }
    }

    var vm = new CronogramaViewModel(repo);
    vm.DefinirLarguraDisponivel(1180);
    vm.Periodo = PeriodoVisivel.Projeto;
    vm.Carregar();

    Capturar($"cronograma-{marca}", new CronogramaView { DataContext = vm });
}

// --------------------------------------------------------------- template

void Template()
{
    // A janela inteira, que é onde se vê a barra lateral com fundo.
    var janela = new MainWindow { DataContext = new MainViewModel(repo) };
    janela.Show();
    janela.CaptureRenderedFrame()?.Save(Path.Combine(pasta, "app-janela.png"), new PngBitmapEncoderOptions());
    janela.Close();

    // Sem template nenhum, o estado vazio.
    Capturar("template-vazio", new ModelosView { DataContext = new ModelosViewModel(repo) });

    // Um template de verdade: três etapas, quinze tarefas, corrente montada.
    var id = repo.CriarModelo("Residencial completo",
                              "Do levantamento à entrega do executivo");

    Guid? anterior = null;
    foreach (var (etapa, titulo, dias) in new (string, string, int)[]
    {
        ("Levantamento", "Visita ao terreno", 1),
        ("Levantamento", "Levantamento topográfico", 3),
        ("Levantamento", "Consulta à prefeitura", 5),
        ("Levantamento", "Programa de necessidades", 2),
        ("Estudo preliminar", "Partido e implantação", 5),
        ("Estudo preliminar", "Plantas do estudo", 8),
        ("Estudo preliminar", "Volumetria e imagens", 4),
        ("Estudo preliminar", "Apresentação ao cliente", 1),
        ("Estudo preliminar", "Ajustes do estudo", 3),
        ("Anteprojeto", "Plantas, cortes e fachadas", 10),
        ("Anteprojeto", "Detalhamento das esquadrias", 4),
        ("Anteprojeto", "Compatibilização com estrutura", 5),
        ("Anteprojeto", "Memorial descritivo", 3),
        ("Anteprojeto", "Aprovação na prefeitura", 20),
        ("Anteprojeto", "Entrega do pacote", 1)
    })
    {
        var t = repo.CriarTarefaDoModelo(id, titulo, etapa);
        var tarefa = repo.ListarTarefasDoModelo(id).First(x => x.Id == t);
        tarefa.DuracaoDias = dias;
        tarefa.DependeDe = anterior;
        repo.SalvarTarefaDoModelo(tarefa);
        anterior = t;
    }

    var lista = new ModelosViewModel(repo);
    Capturar("template-lista-de-templates",
             new ModelosView { DataContext = lista });

    var aberto = new ModelosViewModel(repo);
    aberto.Abrir(id);
    Capturar("template-aberto", new ModelosView { DataContext = aberto });

    var dobrado = new ModelosViewModel(repo);
    dobrado.Abrir(id);
    dobrado.Etapas[0].Recolhida = true;
    dobrado.Etapas[1].Recolhida = true;
    Capturar("template-etapa-dobrada", new ModelosView { DataContext = dobrado });

    var cronograma = new ModelosViewModel(repo);
    cronograma.Abrir(id);
    cronograma.Visao = VisaoModelo.Cronograma;
    Capturar("template-cronograma", new ModelosView { DataContext = cronograma });
}

// ------------------------------------------------------------------ tempo

void Tempo()
{
    var tarefas = repo.ListarTarefasDoQuadro();

    // Sem sessão, o identificador de quem usa é o vazio — o mesmo que a tela
    // vai consultar aqui dentro.
    var usuario = Guid.Empty;

    Capturar("tempo-vazio", new TempoView { DataContext = new TempoViewModel(repo) });

    var hoje = DateTime.Today;
    repo.LancarTempo(tarefas[0].Tarefa.Id, usuario, hoje.AddDays(-1).AddHours(9),
                     hoje.AddDays(-1).AddHours(11).AddMinutes(40), "ajustes no corte AA");
    repo.LancarTempo(tarefas[1].Tarefa.Id, usuario, hoje.AddDays(-1).AddHours(14),
                     hoje.AddDays(-1).AddHours(17), "");
    repo.LancarTempo(tarefas[2].Tarefa.Id, usuario, hoje.AddHours(8).AddMinutes(30),
                     hoje.AddHours(12), "revisão do memorial descritivo");

    Capturar("tempo-lista", new TempoView { DataContext = new TempoViewModel(repo) });

    var comForm = new TempoViewModel(repo);
    comForm.NovoLancamentoCommand.Execute(null);
    Capturar("tempo-formulario", new TempoView { DataContext = comForm });

    // Cronômetro correndo há duas horas, para o relógio aparecer com número em
    // todas as casas
    var correndo = repo.IniciarTempo(tarefas[0].Tarefa.Id, usuario);
    repo.AtualizarTempo(correndo, tarefas[0].Tarefa.Id,
                        DateTime.Now.AddHours(-2).AddMinutes(-13).AddSeconds(-42), null, "");
    Capturar("tempo-rodando", new TempoView { DataContext = new TempoViewModel(repo) });
}

void Capturar(string nome, Control conteudo)
{
    var janela = new Window
    {
        Width = 1280,
        Height = 820,
        Background = Avalonia.Media.Brushes.WhiteSmoke,
        Content = conteudo
    };

    janela.Show();
    janela.CaptureRenderedFrame()?.Save(Path.Combine(pasta, nome + ".png"), new PngBitmapEncoderOptions());
    janela.Close();
}
