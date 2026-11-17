using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Verao.App.Tema;
using Verao.App.ViewModels;
using Verao.App.Views;
using Verao.Data.Servidor;

namespace Verao.App;

public partial class App : Application
{
    private Abertura? _abertura;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);

        // Antes de qualquer janela existir: as cores do App.axaml são o
        // fim de tarde, e valem só até o relógio dizer que horas são.
        Luz.Comecar();

        ConfigurarSelecaoAoFocar();
    }

    /// <summary>
    /// Em todo campo de texto do aplicativo — de qualquer tela, presente ou
    /// futura, sem precisar repetir nada em cada uma —, entrar no campo já
    /// seleciona o texto inteiro. Digitar na sequência substitui na hora, em
    /// vez de exigir apagar o valor anterior à mão primeiro.
    ///
    /// Clicar com o mouse não bastaria sozinho: o clique já posiciona o
    /// cursor no ponto clicado antes deste evento dessa disparar, e chamar
    /// SelectAll ali na hora seria desfeito pelo próprio clique logo em
    /// seguida. Por isso o SelectAll roda adiado (Dispatcher.UIThread.Post),
    /// depois que o clique já terminou de mexer no cursor — aí vale por
    /// último. Tabular até o campo não tem esse problema, mas o adiamento
    /// não atrapalha esse caminho.
    /// </summary>
    private static void ConfigurarSelecaoAoFocar()
    {
        TextBox.GotFocusEvent.AddClassHandler<TextBox>((caixa, _) =>
            Dispatcher.UIThread.Post(caixa.SelectAll, DispatcherPriority.Input));
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // A janela de entrada some quando dá certo. Sem isto, fechá-la
            // encerraria o aplicativo antes de a janela principal existir.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            Tema.Sons.LigarAosBotoes();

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

        // O vigia mede se a tela responde e deixa no registro o que a travou.
        Vigia.Iniciar();
        Dispatcher.UIThread.UnhandledException += (_, e) => Verao.Data.Registro.Erro("interface", e.Exception);

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Sair não fecha o aplicativo: volta para a tela de entrada, como quem
    /// troca de conta. O espelho do escritório anterior fica no disco — quem
    /// voltar a entrar nele encontra tudo onde deixou.
    /// </summary>
    private void Reiniciar(IClassicDesktopStyleApplicationLifetime desktop, bool manterLogin = false, bool mostrarLista = false)
    {
        var anterior = desktop.MainWindow;
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        desktop.MainWindow = null;

        _abertura?.Dispose();
        _abertura = new Abertura();
        _abertura.Sessao.EscolhaPedida = mostrarLista;

        var entrada = new EntradaViewModel(_abertura.Sessao);
        var janela = new JanelaEntrada { DataContext = entrada };
        entrada.Concluiu += () => _ = AbrirAplicativoAsync(desktop, janela);

        janela.Closed += (_, _) =>
        {
            if (desktop.MainWindow is null) desktop.Shutdown();
        };

        janela.Show();
        anterior?.Close();

        // Trocar de escritório não é sair da conta: a sessão guardada é retomada e a pessoa cai direto na
        // lista "Qual escritório?" (a conta tem mais de um), sem digitar a senha de novo.
        if (manterLogin)
        {
            _ = Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (await entrada.TentarEntrarSozinhoAsync())
                    await AbrirAplicativoAsync(desktop, janela);
            });
        }
    }

    private static string Contar(int quantos, string singular, string plural) =>
        $"{quantos} {(quantos == 1 ? singular : plural)}";

    private async Task AbrirAplicativoAsync(
        IClassicDesktopStyleApplicationLifetime desktop, JanelaEntrada entrada)
    {
        if (_abertura is null || desktop.MainWindow is not null) return;

        // Este método sempre roda sem "await" no chamador (entra em resposta a
        // um evento, ou depois de tentar entrar sozinho) — sem este catch, uma
        // falha aqui vira uma exceção que ninguém observa: a tela de login
        // fica parada, sem mensagem nenhuma, como se o clique não tivesse
        // feito nada. Foi assim que uma tabela nova no espelho, sem a
        // migração correspondente ainda aplicada no servidor, travou a
        // entrada em silêncio.
        try
        {
            await AbrirJanelaPrincipalAsync(desktop, entrada);
        }
        catch (Exception e)
        {
            if (entrada.DataContext is EntradaViewModel vm)
                vm.FalharAbertura(e is ErroServidor s ? s.Message
                    : "Não consegui abrir o aplicativo: " + e.Message);
        }
    }

    private async Task AbrirJanelaPrincipalAsync(
        IClassicDesktopStyleApplicationLifetime desktop, JanelaEntrada entrada)
    {
        var passos = entrada.DataContext as EntradaViewModel;
        passos?.ComecarEtapa(1);

        // Os emojis usados por último, guardados neste computador (as provas não definem isto: nada é gravado em disco).
        ConversaViewModel.RecentesDoAplicativo ??= EmojisRecentes.Padrao();
        await _abertura!.PrepararEscritorioAsync();
        passos?.ComecarEtapa(2);

        // O espelho guarda só os últimos 90 dias de conversa; o resto o servidor entrega quando a pessoa pede.
        // Lê o espelho na hora da chamada: ao trocar de escritório a janela é refeita e o espelho muda.
        ConversaViewModel.BuscadorDeAntigas = (conversa, antes) =>
            _abertura?.Espelho is { } espelho ? espelho.BaixarMensagensAntigasAsync(conversa, antes) : Task.FromResult(0);

        var modelo = new MainViewModel(_abertura.Repositorio!, _abertura.Sessao,
                                       aoSair: () => Reiniciar(desktop), espelho: _abertura.Espelho,
                                       aoTrocarDeEscritorio: () => Reiniciar(desktop, manterLogin: true, mostrarLista: true));

        var principal = new MainWindow { DataContext = modelo };

        // O ciclo roda fora da linha da tela, para não travá-la enquanto espera
        // o servidor. Refazer as listas, porém, só pode acontecer nela.
        _abertura.Sincronizou += (r, queixa) =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                modelo.RecadoSincronismo = queixa ?? "";

                // Junta rajadas de avisos numa só atualização (ver SolicitarRecarga).
                if (r.MudouAlgo)
                    modelo.SolicitarRecarga();
            });

            // Fora da linha da tela de propósito: baixar arquivo é rede, e
            // isto roda sempre, mesmo com o Acompanhamento fechado — é o
            // pedido de a pasta nascer e os arquivos descerem sozinhos assim
            // que o Briefing chega, sem esperar alguém abrir o lead.
            if (r.MudouAlgo)
                _ = AcompanhamentoBriefingViewModel.ProcessarLeadsAutomaticamenteAsync(
                    _abertura.Repositorio!, _abertura.Sessao);
        };

        _abertura.Conexao += (ligado, pendentes) =>
            Dispatcher.UIThread.Post(() => modelo.MostrarConexao(ligado, pendentes));

        _abertura.ComecarCiclo();

        // Procura versão nova em segundo plano. Não interrompe nada: o que
        // for baixado entra em vigor na próxima abertura.
        Atualizador.VersaoPronta += v =>
            Dispatcher.UIThread.Post(() =>
                modelo.TextoAtualizacao = $"Versão {v} pronta. Clique para instalar.");
        modelo.FecharParaAtualizar = () => principal.Close();
        _ = Atualizador.VigiarAsync();

        desktop.MainWindow = principal;
        desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;

        principal.Closing += (_, _) => _ = _abertura.DespedirAsync();

        // Avisos do Windows da conversa. A janela diz ao modelo se está em uso (sem aviso do que a pessoa já está lendo),
        // e o clique no aviso traz a janela de volta, na conversa certa.
        modelo.Mostrador = new MostradorDeAvisosDoWindows();
        principal.Activated += (_, _) => modelo.JanelaAtiva = true;
        principal.Deactivated += (_, _) => modelo.JanelaAtiva = false;
        modelo.TrazerJanela += () => Dispatcher.UIThread.Post(() =>
        {
            if (principal.WindowState == WindowState.Minimized) principal.WindowState = WindowState.Normal;
            principal.Activate();
        });
        MostradorDeAvisosDoWindows.AoClicar = chave => Dispatcher.UIThread.Post(() => modelo.AbrirConversa(chave));
        principal.Closed += (_, _) => MostradorDeAvisosDoWindows.AoClicar = null;

        principal.Show();
        entrada.Close();

        // O aviso foi clicado com o Verão FECHADO: o Windows o abriu, e o clique esperou a janela existir.
        if (MostradorDeAvisosDoWindows.ChaveDoCliquePendente is { } clicada)
        {
            MostradorDeAvisosDoWindows.ChaveDoCliquePendente = null;
            modelo.AbrirConversa(clicada);
        }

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

        // Sobras de antes (internet caiu, programa fechado no meio): a abertura não
        // trava mais por causa delas; a pergunta vem agora, com o app já aberto.
        if (_abertura.SobrasDeAntes > 0 && _abertura.Espelho is { } espelho)
            await DecidirSobrasAsync(principal, espelho, modelo);
    }

    /// <summary>
    /// Pergunta o que fazer com o que ficou na fila da vez anterior e executa a
    /// escolha. "Decidir depois" (e Esc, e fechar a janela) não muda nada: as
    /// alterações continuam retidas e a pergunta volta na próxima abertura.
    /// </summary>
    private static async Task DecidirSobrasAsync(Window principal, Espelho espelho, MainViewModel modelo)
    {
        var escolha = await SobrasDialog.Perguntar(principal, espelho.SobrasParaDecidir);

        try
        {
            if (escolha == SobrasDialog.Enviar)
            {
                // Passam a valer como qualquer outra alteração; o vigia da fila as leva.
                espelho.LiberarSobras();
            }
            else if (escolha == SobrasDialog.Descartar)
            {
                await espelho.DescartarSobrasAsync();
                modelo.SolicitarRecarga();   // as telas ainda mostram o que acabou de sair
            }
        }
        catch (Exception e)
        {
            global::Verao.Data.Registro.Erro("App", e);
            await AvisoDialog.Informar(principal, "Não consegui descartar agora",
                (e is ErroServidor s ? s.Message : "Algo falhou no meio do caminho.")
                + " Nada foi perdido além do que já tinha sido descartado; o Verão pergunta "
                + "de novo na próxima abertura.");
        }
    }
}
