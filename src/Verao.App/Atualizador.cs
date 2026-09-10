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
/// </summary>
public static class Atualizador
{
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
    public static void Preparar() => VelopackApp.Build().Run();

    /// <summary>
    /// Procura versão nova e deixa pronta para a próxima abertura. Falhar aqui
    /// não é erro que se mostre: sem internet, ou com o endereço fora do ar, o
    /// aplicativo continua o dele.
    /// </summary>
    public static async Task ProcurarAsync()
    {
        try
        {
            var gerente = new UpdateManager(new SimpleWebSource(Endereco));

            // Rodando de "dotnet run", não há instalação para atualizar.
            if (!gerente.IsInstalled) return;

            var nova = await gerente.CheckForUpdatesAsync();
            if (nova is null) return;

            await gerente.DownloadUpdatesAsync(nova);

            // Sem ApplyUpdatesAndRestart de propósito: reiniciar o aplicativo
            // no meio do dia de alguém, sem avisar, é pior do que ficar um dia
            // atrás. O Velopack aplica o que já está baixado na próxima vez
            // que o programa abrir.
        }
        catch
        {
            // Sem internet, servidor fora, disco cheio: nada disso justifica
            // atrapalhar quem só quer trabalhar.
        }
    }
}
