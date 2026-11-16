using Velopack;
using Velopack.Sources;

namespace Verao.App;

/// <summary>
/// O aplicativo se atualizando sozinho.
///
/// Antes disto, cada versão nova era uma mensagem no WhatsApp: baixe, apague o
/// antigo, ponha o novo. Não escala nem para quatro pessoas — e o que
/// acontece de verdade é que metade da equipe fica numa versão velha e ninguém
/// sabe qual.
///
/// **A atualização não interrompe ninguém.** Ela é baixada em segundo plano e
/// só entra em vigor na próxima abertura. Trocar o programa embaixo de quem
/// está trabalhando seria o oposto do que o Verão promete.
///
/// **Na Microsoft Store quem atualiza é a Store.** O pacote MSIX fica numa
/// pasta que só o Windows pode alterar, então o Velopack não tem como trocar os
/// arquivos dali — e tentar seria falhar em silêncio. Nesse caso este arquivo
/// não procura nada e o botão apenas abre a página de atualizações da Store.
/// </summary>
public enum ResultadoAtualizacao { Pronta, JaAtualizado, NaoInstalado, Falhou, AbriuLoja }

public static class Atualizador
{
    /// <summary>
    /// Verdadeiro quando o programa foi instalado pela Microsoft Store (pacote
    /// MSIX). A pergunta ao Windows é "este processo tem identidade de
    /// pacote?": fora da Store a resposta é o erro 15700, "sem pacote".
    /// </summary>
    public static bool EmPacoteDaLoja { get; } = DetectarPacote();

    private static bool DetectarPacote()
    {
        if (!OperatingSystem.IsWindows()) return false;

        try
        {
            var tamanho = 0;
            return GetCurrentPackageFullName(ref tamanho, null) != ErroSemPacote;
        }
        catch (EntryPointNotFoundException)
        {
            // Windows anterior ao 8: não existe pacote, e portanto não é da Loja.
            return false;
        }
    }

    private const int ErroSemPacote = 15700;

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref int tamanho, System.Text.StringBuilder? nome);

    /// <summary>
    /// Onde moram as versões.
    ///
    /// É um subdomínio, e não uma pasta em studiopluma.org, por três razões:
    /// os arquivos ficam na raiz do site (que é como a hospedagem recebe uma
    /// pasta arrastada), a raiz do domínio continua livre para o site do
    /// estúdio, e o registro de DNS vira um CNAME simples em "verao" — que
    /// não encosta no e-mail do Google nem nos registros de envio do Resend
    /// que moram no mesmo domínio.
    /// </summary>
    public const string Endereco = "https://verao.studiopluma.org/";

    /// <summary>
    /// Roda antes de qualquer janela existir.
    ///
    /// O Velopack usa esta chamada para os momentos em que o executável é
    /// aberto por ele mesmo — logo depois de instalar, de atualizar, de
    /// desinstalar. Nesses casos ele faz o que precisa e encerra o processo,
    /// sem nunca chegar na tela. Por isso é a PRIMEIRA linha do Main: qualquer
    /// coisa antes dela roda nessas horas invisíveis, à toa.
    /// </summary>
    public static void Preparar()
    {
        // Instalado pela Store não há Update.exe nem os momentos "logo depois
        // de instalar" que o Velopack trata: não há o que preparar.
        if (EmPacoteDaLoja) return;

        // Ao desinstalar, tira do registro do Windows o que os avisos da conversa gravaram para ter identidade.
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => Tema.MostradorDeAvisosDoWindows.Desinstalar())
            .Run();
    }

    /// <summary>
    /// Procura versão nova e deixa pronta para a próxima abertura. Falhar aqui
    /// não é erro que se mostre: sem internet, ou com o endereço fora do ar, o
    /// aplicativo continua o dele.
    /// </summary>
    public static async Task ProcurarAsync()
    {
        if (EmPacoteDaLoja) return;

        try
        {
            _gerente ??= new UpdateManager(new SimpleWebSource(Endereco));

            // Rodando de "dotnet run", não há instalação para atualizar.
            if (!_gerente.IsInstalled) return;

            var nova = await _gerente.CheckForUpdatesAsync();
            if (nova is null) return;

            await _gerente.DownloadUpdatesAsync(nova);

            // Sem ApplyUpdatesAndRestart de propósito: reiniciar o aplicativo
            // no meio do dia de alguém, sem avisar, é pior do que ficar um dia
            // atrás. O Velopack aplica o que já está baixado na próxima vez
            // que o programa abrir — ou agora, se a pessoa clicar no aviso.
            _pronta = nova;
            VersaoPronta?.Invoke(nova.TargetFullRelease.Version.ToString());
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("Atualizador", ex_);
            // Sem internet, servidor fora, disco cheio: nada disso justifica
            // atrapalhar quem só quer trabalhar.
        }
    }

    /// <summary>
    /// Procura uma vez ao abrir e depois de tempos em tempos. Sem isso, quem
    /// deixa o Verão aberto a semana toda (o normal num escritório) nunca
    /// descobriria a versão nova — só procuraria ao abrir.
    /// </summary>
    public static async Task VigiarAsync()
    {
        while (_pronta is null)
        {
            await ProcurarAsync();
            if (_pronta is not null) return;
            await Task.Delay(TimeSpan.FromHours(4));
        }
    }

    /// <summary>
    /// Avisa que há versão baixada e pronta (número da versão). Chega de fora
    /// da linha da tela: quem escuta precisa postar para ela.
    /// </summary>
    public static event Action<string>? VersaoPronta;

    /// <summary>
    /// O botão "Atualizar app": procura (se ainda não achou), baixa e deixa
    /// agendada a troca. Se devolver Pronta, quem chamou precisa fechar a
    /// janela em seguida, pelo caminho normal — o Velopack espera o processo
    /// terminar, e é o fechamento normal que despede o servidor e grava o que
    /// estiver pendente antes de trocar o programa.
    /// </summary>
    public static async Task<ResultadoAtualizacao> AtualizarAgoraAsync(Action? baixando = null)
    {
        if (EmPacoteDaLoja)
        {
            AbrirAtualizacoesDaLoja();
            return ResultadoAtualizacao.AbriuLoja;
        }

        try
        {
            _gerente ??= new UpdateManager(new SimpleWebSource(Endereco));
            if (!_gerente.IsInstalled) return ResultadoAtualizacao.NaoInstalado;

            if (_pronta is null)
            {
                var nova = await _gerente.CheckForUpdatesAsync();
                if (nova is null) return ResultadoAtualizacao.JaAtualizado;

                baixando?.Invoke();
                await _gerente.DownloadUpdatesAsync(nova);
                _pronta = nova;
            }

            _gerente.WaitExitThenApplyUpdates(_pronta.TargetFullRelease, silent: false, restart: true);
            return ResultadoAtualizacao.Pronta;
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("Atualizador", ex_);
            return ResultadoAtualizacao.Falhou;
        }
    }

    /// <summary>
    /// Abre, na própria Store, a lista de atualizações pendentes. A Store já
    /// atualiza sozinha em segundo plano; isto é só para quem quer apressar.
    /// </summary>
    private static void AbrirAtualizacoesDaLoja()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "ms-windows-store://downloadsandupdates",
                UseShellExecute = true
            });
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("Atualizador", ex_);
            // Sem a Store disponível não há o que abrir; a atualização
            // automática dela continua valendo.
        }
    }

    private static UpdateManager? _gerente;
    private static UpdateInfo? _pronta;
}
