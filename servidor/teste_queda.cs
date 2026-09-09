using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Verao.App;
using Verao.App.ViewModels;
using Verao.App.Views;

var falhas = new List<string>();
void Ok(string caso, bool cond, object? det = null)
{
    Console.WriteLine($"  {(cond ? "ok   " : "FALHA")} {caso}{(det is null ? "" : "  -> " + det)}");
    if (!cond) falhas.Add(caso);
}

AppBuilder.Configure<App>().UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();

var m = new MainViewModel();
var j = new MainWindow { DataContext = m };
j.Show();
j.CaptureRenderedFrame();

T Achar<T>(Func<T, bool> criterio) where T : Control =>
    j.GetVisualDescendants().OfType<T>().First(criterio);

Console.WriteLine("\n=== Com internet, tudo funciona ===");
Ok("o aplicativo está utilizável", m.Utilizavel);
Ok("nenhuma janela de bloqueio", !m.SemConexao);
Ok("dá para criar coluna",
   Achar<Button>(b => (b.Content as string) == "+ coluna").IsEffectivelyEnabled);

Console.WriteLine("\n=== Caiu com uma tarefa aberta ===");
var tarefas = (TarefasViewModel)m.Sections.First(s => s.Title == "Tarefas").Conteudo!;
tarefas.AbrirTarefa(tarefas.Colunas.SelectMany(c => c.Tarefas).First());
Ok("o painel estava aberto", tarefas.PainelAberto);

m.MostrarConexao(false, 0);
j.CaptureRenderedFrame();

Ok("a janela de bloqueio apareceu", m.SemConexao);
Ok("o painel foi fechado, sem deixar texto atrás do véu", !tarefas.PainelAberto);

Console.WriteLine("\n=== Nada pode ser alterado ===");
Ok("não dá para criar coluna",
   !Achar<Button>(b => (b.Content as string) == "+ coluna").IsEffectivelyEnabled);
Ok("não dá para trocar de módulo",
   !Achar<ListBox>(l => l.Classes.Contains("nav")).IsEffectivelyEnabled);
Ok("não dá para digitar nova tarefa",
   !Achar<TextBox>(t => t.Classes.Contains("nova")).IsEffectivelyEnabled);

Console.WriteLine("\n=== Mas fechar o aplicativo continua possível ===");
Ok("os botões da janela respondem",
   Achar<Button>(b => b.Classes.Contains("caption")).IsEffectivelyEnabled);

Console.WriteLine("\n=== E some sozinha quando a conexão volta ===");
m.MostrarConexao(true, 0);
j.CaptureRenderedFrame();
Ok("a janela de bloqueio sumiu", !m.SemConexao);
Ok("o aplicativo voltou a funcionar",
   Achar<Button>(b => (b.Content as string) == "+ coluna").IsEffectivelyEnabled);

Console.WriteLine("\n=== E volta a bloquear se cair de novo ===");
m.MostrarConexao(false, 0);
j.CaptureRenderedFrame();
Ok("bloqueou outra vez", m.SemConexao);

Console.WriteLine();
Console.WriteLine(falhas.Count == 0 ? ">>> todos os casos passaram"
                                     : $">>> {falhas.Count} FALHAS: {string.Join(" | ", falhas)}");
