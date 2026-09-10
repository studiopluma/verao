using Avalonia;
using System;
using System.Globalization;

namespace Verao.App;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        // PRIMEIRA linha, antes de tudo. Quando o Velopack abre o executável
        // para instalar, atualizar ou desinstalar, é aqui que ele faz o
        // serviço e encerra — sem nunca chegar na tela.
        Atualizador.Preparar();

        // Datas e números em português, independente do idioma do Windows.
        var brasil = new CultureInfo("pt-BR");
        CultureInfo.DefaultThreadCurrentCulture = brasil;
        CultureInfo.DefaultThreadCurrentUICulture = brasil;

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
