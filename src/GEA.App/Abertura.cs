using GEA.Data;
using GEA.Data.Servidor;

namespace GEA.App;

/// <summary>
/// O caminho entre "clicou no atalho" e "a janela abriu". Fica separado da
/// App porque tem passo demais para caber num método de inicialização:
/// retomar a sessão, achar o arquivo do escritório certo, baixar o que mudou.
/// </summary>
public sealed class Abertura(TimeSpan? intervalo = null) : IDisposable
{
    public Sessao Sessao { get; } = new();

    public Repositorio? Repositorio { get; private set; }
    public Espelho? Espelho { get; private set; }

    /// <summary>
    /// O que veio do banco de antes do login, quando veio. A janela usa isto
    /// para contar à pessoa o que entrou — importação silenciosa assusta.
    /// </summary>
    public ResumoImportacao? Importado { get; private set; }

    /// <summary>
    /// Prepara o escritório de quem acabou de entrar: cada um tem o seu
    /// arquivo local, para que duas contas na mesma máquina não se misturem.
    /// </summary>
    public async Task PrepararEscritorioAsync()
    {
        if (Sessao.EmpresaId is not { } empresa)
            throw new InvalidOperationException("Não há escritório aberto.");

        var banco = new Banco(Banco.CaminhoDoEspelho(empresa));
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);

        Repositorio = new Repositorio(banco);
        Espelho = new Espelho(banco, Sessao);

        // A primeira carga é a que traz tudo; nas seguintes, o mesmo caminho
        // sobe o que ficou pendente antes de baixar.
        await Espelho.BaixarTudoAsync();

        // Escritório recém-criado e ainda vazio, com um banco de antes do
        // login no disco: é o caso de quem já usava o GEA sozinho. Os gatilhos
        // do espelho anotam tudo que entra, e o envio seguinte leva ao servidor.
        if (Importacao.PodeImportar(banco))
        {
            var resumo = Importacao.Importar(banco);
            if (!resumo.Vazio) Importado = resumo;

            await Espelho.EnviarPendentesAsync();
        }
    }

    // ------------------------------------------------------- ciclo automático

    /// <summary>
    /// De quanto em quanto tempo o aplicativo conversa com o servidor. Um
    /// minuto é o meio-termo entre "o colega aparece rápido" e "não fica
    /// batendo no servidor à toa" — e o plano gratuito tem limite de tráfego.
    ///
    /// É parâmetro para que o teste possa encurtá-lo. Esperar um minuto de
    /// verdade a cada volta faria o teste demorar tanto que ninguém o rodaria,
    /// e teste que ninguém roda não protege nada.
    /// </summary>
    private readonly TimeSpan _intervalo = intervalo ?? TimeSpan.FromMinutes(1);

    private CancellationTokenSource? _ciclo;

    /// <summary>Depois de cada volta: o que aconteceu, e se houve queixa.</summary>
    public event Action<Espelho.Resultado, string?>? Sincronizou;

    /// <summary>
    /// Começa a sincronizar sozinho, até o aplicativo fechar. Cada volta sobe o
    /// que ficou pendente e traz o que mudou.
    /// </summary>
    public void ComecarCiclo()
    {
        if (Espelho is null || _ciclo is not null) return;

        _ciclo = new CancellationTokenSource();
        var ct = _ciclo.Token;

        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(_intervalo, ct);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                if (ct.IsCancellationRequested) return;

                try
                {
                    var r = await Espelho.AtualizarAsync(ct);

                    var queixa = Espelho.Falhas.Count > 0
                        ? string.Join(" · ", Espelho.Falhas)
                        : null;

                    Sincronizou?.Invoke(r, queixa);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception e)
                {
                    // Queda de rede é rotina, não acidente: avisa e tenta de
                    // novo na volta seguinte. O que foi feito continua na fila.
                    Sincronizou?.Invoke(default, Recado(e));
                }
            }
        }, ct);
    }

    private static string Recado(Exception e) => e is ErroServidor s
        ? s.Message
        : "Sem conexão com o servidor.";

    /// <summary>
    /// Ao fechar, o que foi feito e ainda não subiu sobe. Se falhar, a fila
    /// continua no arquivo local e vai junto na próxima abertura — por isso
    /// aqui não se levanta erro: fechar o aplicativo nunca pode travar.
    /// </summary>
    public async Task DespedirAsync()
    {
        _ciclo?.Cancel();

        if (Espelho is null) return;
        try
        {
            await Espelho.EnviarPendentesAsync();
        }
        catch
        {
            // Fica para a próxima abertura.
        }
    }

    public void Dispose()
    {
        _ciclo?.Cancel();
        _ciclo?.Dispose();
        _ciclo = null;
        Sessao.Dispose();
    }
}
