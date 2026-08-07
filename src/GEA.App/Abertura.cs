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
    /// De quanto em quanto tempo o aplicativo conversa com o servidor mesmo
    /// sem ninguém avisar. Quem faz a tela andar em segundos é a escuta; este
    /// ciclo é a rede de segurança, porque conexão caída não avisa que caiu.
    ///
    /// É parâmetro para que o teste possa encurtá-lo. Esperar cinco minutos de
    /// verdade a cada volta faria o teste demorar tanto que ninguém o rodaria,
    /// e teste que ninguém roda não protege nada.
    /// </summary>
    private readonly TimeSpan _intervalo = intervalo ?? TimeSpan.FromMinutes(5);

    private CancellationTokenSource? _ciclo;

    /// <summary>Uma sincronização por vez: duas ao mesmo tempo se atropelam.</summary>
    private readonly SemaphoreSlim _vez = new(1, 1);

    public TempoReal? Escuta { get; private set; }

    /// <summary>Depois de cada volta: o que aconteceu, e se houve queixa.</summary>
    public event Action<Espelho.Resultado, string?>? Sincronizou;

    /// <summary>
    /// Mudou o estado da conexão: ligado, e quantas alterações estão à espera.
    ///
    /// Só a queda importa avisar depressa; a volta é confirmada por uma
    /// sincronização que deu certo — dizer "voltou" sem ter conseguido falar
    /// com o servidor seria mentir para quem está esperando.
    /// </summary>
    public event Action<bool, int>? Conexao;

    private bool _online = true;
    private CancellationTokenSource? _carencia;

    /// <summary>
    /// Quanto se espera antes de dizer que caiu. Wi-Fi oscila o tempo todo, e
    /// bloquear a tela a cada piscada seria pior que o problema. Oito segundos
    /// separam a oscilação da queda.
    /// </summary>
    private static readonly TimeSpan Carencia = TimeSpan.FromSeconds(8);

    private void Anunciar(bool online)
    {
        if (online)
        {
            _carencia?.Cancel();
            _carencia?.Dispose();
            _carencia = null;

            if (_online) return;

            _online = true;
            Conexao?.Invoke(true, 0);
            return;
        }

        // Já avisado, ou já contando os oito segundos.
        if (!_online || _carencia is not null) return;

        _carencia = new CancellationTokenSource();
        var meu = _carencia.Token;

        _ = Task.Run(async () =>
        {
            try { await Task.Delay(Carencia, meu); }
            catch (OperationCanceledException) { return; }

            if (meu.IsCancellationRequested) return;

            _online = false;
            Conexao?.Invoke(false, 0);
        }, meu);
    }

    /// <summary>
    /// Começa a ouvir o servidor e a sincronizar sozinho, até o aplicativo
    /// fechar. Cada volta sobe o que ficou pendente e traz o que mudou.
    /// </summary>
    public void ComecarCiclo()
    {
        if (Espelho is null || _ciclo is not null) return;

        _ciclo = new CancellationTokenSource();
        var ct = _ciclo.Token;

        LigarEscuta(ct);

        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                // Fora do ar, tenta de novo bem mais cedo: é assim que a tela
                // descobre que a internet voltou, e que a contagem do que está
                // à espera continua verdadeira.
                var espera = _online ? _intervalo : TimeSpan.FromSeconds(20);

                try { await Task.Delay(espera, ct); }
                catch (OperationCanceledException) { return; }

                if (ct.IsCancellationRequested) return;
                await SincronizarAsync(ct);
            }
        }, ct);
    }

    private void LigarEscuta(CancellationToken ct)
    {
        Escuta = new TempoReal(ConfigServidor.Carregar(), Sessao);

        // Um aviso raramente vem sozinho: salvar uma tarefa mexe na tarefa e
        // nos itens do checklist. Esperar o silêncio evita quatro consultas
        // onde uma resolve.
        Escuta.Mudou += _ => Adiar(ct);

        // Reconectou. Enquanto esteve fora — e durante o instante em que o
        // servidor ainda registrava a inscrição — os avisos não chegaram.
        // Sincronizar aqui fecha essa janela sem depender de sorte.
        Escuta.Conexao += ligado =>
        {
            // Cair é notícia na hora. Subir ainda não prova nada: quem prova é
            // a sincronização logo em seguida.
            if (ligado) Adiar(ct, TimeSpan.FromMilliseconds(200));
            else Anunciar(false);
        };

        Escuta.Comecar();
    }

    private CancellationTokenSource? _espera;

    private void Adiar(CancellationToken ct, TimeSpan? quanto = null)
    {
        _espera?.Cancel();
        _espera?.Dispose();
        _espera = CancellationTokenSource.CreateLinkedTokenSource(ct);

        var meu = _espera.Token;

        _ = Task.Run(async () =>
        {
            try { await Task.Delay(quanto ?? TimeSpan.FromMilliseconds(400), meu); }
            catch (OperationCanceledException) { return; }

            await SincronizarAsync(meu);
        }, meu);
    }

    private async Task SincronizarAsync(CancellationToken ct)
    {
        if (Espelho is null) return;
        if (!await _vez.WaitAsync(0, CancellationToken.None)) return;

        try
        {
            var r = await Espelho.AtualizarAsync(ct);

            var queixa = Espelho.Falhas.Count > 0
                ? string.Join(" · ", Espelho.Falhas)
                : null;

            Anunciar(true);
            Sincronizou?.Invoke(r, queixa);
        }
        catch (OperationCanceledException)
        {
            // O aplicativo está fechando, ou outro aviso chegou antes.
        }
        catch (ErroServidor e) when (e.SemConexao)
        {
            Anunciar(false);
        }
        catch (Exception e)
        {
            // Recusa do servidor é outra coisa: a rede está de pé, e o problema
            // é o que foi enviado. Vira queixa, não queda.
            Sincronizou?.Invoke(default, Recado(e));
        }
        finally
        {
            _vez.Release();
        }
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
        Escuta?.Dispose();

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

        _espera?.Cancel();
        _espera?.Dispose();
        _espera = null;

        _carencia?.Cancel();
        _carencia?.Dispose();
        _carencia = null;

        Escuta?.Dispose();
        Escuta = null;

        _vez.Dispose();
        Sessao.Dispose();
    }
}
