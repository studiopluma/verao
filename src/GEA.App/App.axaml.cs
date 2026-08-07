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

    private async Task AbrirAplicativoAsync(
        IClassicDesktopStyleApplicationLifetime desktop, JanelaEntrada entrada)
    {
        if (_abertura is null || desktop.MainWindow is not null) return;

        await _abertura.PrepararEscritorioAsync();

        var principal = new MainWindow
        {
            DataContext = new MainViewModel(_abertura.Repositorio!, _abertura.Sessao)
        };

        desktop.MainWindow = principal;
        desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;

        principal.Closing += (_, _) => _ = _abertura.DespedirAsync();

        principal.Show();
        entrada.Close();
    }
}
