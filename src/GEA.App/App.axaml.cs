using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using GEA.App.ViewModels;
using GEA.App.Views;

namespace GEA.App;

public partial class App : Application
{
    private Abertura? _abertura;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // A janela de entrada some quando dá certo. Sem isto, fechá-la
            // encerraria o aplicativo antes de a janela principal existir.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            _abertura = new Abertura();
            desktop.Exit += (_, _) => _abertura?.Dispose();

            var entrada = new EntradaViewModel(_abertura.Sessao);
            var janela = new JanelaEntrada { DataContext = entrada };

            entrada.Concluiu += () => _ = AbrirAplicativoAsync(desktop, janela);

            janela.Show();

            // Quem já entrou ontem não vê esta tela: ela some sozinha.
            _ = Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (await entrada.TentarEntrarSozinhoAsync())
                    await AbrirAplicativoAsync(desktop, janela);
            });

            // Fechar a entrada no X encerra de verdade.
            janela.Closed += (_, _) =>
            {
                if (desktop.MainWindow is null) desktop.Shutdown();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Sair não fecha o aplicativo: volta para a tela de entrada, como quem
    /// troca de conta. O espelho do escritório anterior fica no disco — quem
    /// voltar a entrar nele encontra tudo onde deixou.
    /// </summary>
    private void Reiniciar(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var anterior = desktop.MainWindow;
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        desktop.MainWindow = null;

        _abertura?.Dispose();
        _abertura = new Abertura();

        var entrada = new EntradaViewModel(_abertura.Sessao);
        var janela = new JanelaEntrada { DataContext = entrada };
        entrada.Concluiu += () => _ = AbrirAplicativoAsync(desktop, janela);

        janela.Closed += (_, _) =>
        {
            if (desktop.MainWindow is null) desktop.Shutdown();
        };

        janela.Show();
        anterior?.Close();
    }

    private static string Contar(int quantos, string singular, string plural) =>
        $"{quantos} {(quantos == 1 ? singular : plural)}";

    private async Task AbrirAplicativoAsync(
        IClassicDesktopStyleApplicationLifetime desktop, JanelaEntrada entrada)
    {
        if (_abertura is null || desktop.MainWindow is not null) return;

        await _abertura.PrepararEscritorioAsync();

        var principal = new MainWindow
        {
            DataContext = new MainViewModel(_abertura.Repositorio!, _abertura.Sessao,
                                            aoSair: () => Reiniciar(desktop))
        };

        desktop.MainWindow = principal;
        desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;

        principal.Closing += (_, _) => _ = _abertura.DespedirAsync();

        principal.Show();
        entrada.Close();

        if (_abertura.Importado is { } veio)
            await AvisoDialog.Informar(principal, "Seus dados vieram junto",
                "Encontrei o cadastro que você já tinha neste computador e trouxe " +
                "para o escritório: " +
                string.Join(", ",
                [
                    Contar(veio.Projetos, "projeto", "projetos"),
                    Contar(veio.Tarefas, "tarefa", "tarefas"),
                    Contar(veio.Contatos, "contato", "contatos"),
                    Contar(veio.Membros, "integrante", "integrantes")
                ]) +
                ". O arquivo antigo continua no lugar, intacto.");
    }
}
