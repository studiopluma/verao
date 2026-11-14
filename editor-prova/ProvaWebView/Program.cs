using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Verao.App.Editor;

namespace ProvaWebView;

public sealed class App : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new Janela(desktop.Args ?? []);
        base.OnFrameworkInitializationCompleted();
    }
}

/// <summary>
/// Miniaplicativo de PROVA (não faz parte do Verão): hospeda o editor num NativeWebView e testa a
/// ponte de verdade. Com --auto roda um roteiro sozinho, grava o relatório e fecha.
/// </summary>
public sealed class Janela : Window
{
    private readonly NativeWebView _web = new();
    private readonly PonteDoEditor _ponte;
    private readonly ServidorDoEditor _servidor;
    private readonly TextBlock _log = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = 11 };
    private readonly List<string> _relatorio = [];
    private readonly string[] _args;

    public Janela(string[] args)
    {
        _args = args;
        Width = 1100; Height = 800; Title = "Prova do editor no NativeWebView";

        var pasta = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "dist-verao"));
        _servidor = new ServidorDoEditor(ServidorDoEditor.LerDaPasta(pasta));
        _ponte = new PonteDoEditor(_web);
        _ponte.FoiAlterado += () => Anota("evento: documento ALTERADO");
        _ponte.PediuSalvar += () => Anota("evento: pediu salvar (Ctrl+S)");

        var grade = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        var topo = new TextBlock { Text = "Servidor local: " + _servidor.Endereco, Margin = new Thickness(8) };
        Grid.SetRow(topo, 0); grade.Children.Add(topo);
        Grid.SetRow(_web, 1); grade.Children.Add(_web);
        Grid.SetRow(_log, 2); grade.Children.Add(_log);
        Content = grade;

        Opened += async (_, _) => await Executar();
        Closed += (_, _) => _servidor.Dispose();
    }

    private void Anota(string linha)
    {
        _relatorio.Add($"{DateTime.Now:HH:mm:ss.fff}  {linha}");
        Dispatcher.UIThread.Post(() => _log.Text = string.Join("\n", _relatorio.TakeLast(6)));
    }

    private async Task Executar()
    {
        var auto = _args.Contains("--auto");
        var saida = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "saidas"));
        Directory.CreateDirectory(saida);
        try
        {
            Anota("navegando para o servidor local");
            _ponte.Iniciar(_servidor.Endereco);

            var original = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "modelos-docx-reais",
                "01_Contrato_Projeto_Arquitetura_Modelo.docx"));
            Anota("abrindo o contrato (" + new FileInfo(original).Length + " bytes)");
            await _ponte.AbrirAsync(File.ReadAllBytes(original));
            Anota("PRONTO: o editor abriu o documento. Alterado = " + _ponte.Alterado);

            if (!auto) return;

            // 1) um campo do Verão no lugar de um colchete
            var r1 = await _web.InvokeScript("window.verao.selecionarPrimeiro('[Nome completo / Razão social]')");
            await _ponte.InserirAsync("{{contato.nome}}", comoCampo: true);
            await Task.Delay(500);
            Anota("campo 1 inserido (seleção: " + r1 + ")");

            // 2) um campo de pessoa da equipe, em outro lugar
            var r2 = await _web.InvokeScript("window.verao.selecionarPrimeiro('[nome do(a) responsável técnico(a)]')");
            await _ponte.InserirAsync("{{equipe.Ana Exemplo.nome}}", comoCampo: true);
            await Task.Delay(500);
            Anota("campo 2 inserido (seleção: " + r2 + ")");

            // 3) texto comum, sem destaque
            await _web.InvokeScript("window.verao.selecionarPrimeiro('[0000/2026]')");
            await _ponte.InserirAsync("Nº 2026-017", comoCampo: false);
            await Task.Delay(500);

            Anota("alterado depois das edições = " + _ponte.Alterado);

            var bytes = await _ponte.SalvarAsync();
            File.WriteAllBytes(Path.Combine(saida, "integracao-editado-01.docx"), bytes);
            Anota("SALVO: " + bytes.Length + " bytes; alterado depois de salvar = " + _ponte.Alterado);

            // 4) abre o salvo de novo, para provar que o ciclo fecha
            await _ponte.AbrirAsync(bytes);
            var bytes2 = await _ponte.SalvarAsync();
            File.WriteAllBytes(Path.Combine(saida, "integracao-reaberto-01.docx"), bytes2);
            Anota("REABERTO e salvo de novo: " + bytes2.Length + " bytes");
            Anota("RESULTADO: OK");
        }
        catch (Exception e)
        {
            Anota("ERRO: " + e.GetType().Name + ": " + e.Message);
        }
        finally
        {
            File.WriteAllLines(Path.Combine(saida, "relatorio-integracao.txt"), _relatorio);
            if (auto) Close();
        }
    }
}

public static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}
