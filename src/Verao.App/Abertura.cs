using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App;

/// <summary>
/// O caminho entre "clicou no atalho" e "a janela abriu". Fica separado da
/// App porque tem passo demais para caber num método de inicialização:
/// retomar a sessão, achar o arquivo do escritório certo, baixar o que mudou.
/// </summary>
/// <param name="arquivoEspelho">
/// Onde guardar o espelho, quando não for o lugar de sempre. Existe para o
/// teste poder simular duas máquinas no mesmo computador: o nome padrão vem do
/// escritório, então dois aplicativos do mesmo escritório abririam o mesmo
/// arquivo e um apagaria o rastro do outro.
/// </param>
public sealed class Abertura(TimeSpan? intervalo = null, string? arquivoEspelho = null)
    : IDisposable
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
    /// Quantas alterações de antes ficaram retidas na abertura, esperando a pessoa
    /// escolher entre enviar e descartar (<see cref="Espelho.LiberarSobras"/> e
    /// <see cref="Espelho.DescartarSobrasAsync"/>). Zero na maioria das aberturas.
    /// </summary>
    public int SobrasDeAntes { get; private set; }

    /// <summary>O servidor recusou de vez uma alteração e ela foi desfeita aqui.</summary>
    public event Action<Espelho.Recusa>? Recusou;

    // A recusa precisa ficar na tela por um tempo: as voltas de sincronismo vêm
    // a cada instante e cada uma reescreve o aviso; sem isto ele sumiria antes de
    // alguém ler.
    private string? _recusaRecente;
    private DateTime _recusaAte;

    private void AnotarRecusa(Espelho.Recusa r)
    {
        _recusaRecente = $"Não foi possível salvar: {r.Motivo} A alteração foi desfeita.";
        _recusaAte = DateTime.UtcNow.AddSeconds(25);
        Recusou?.Invoke(r);
    }

    /// <summary>
    /// Prepara o escritório de quem acabou de entrar: cada um tem o seu
    /// arquivo local, para que duas contas na mesma máquina não se misturem.
    /// </summary>
    public async Task PrepararEscritorioAsync()
    {
        if (Sessao.EmpresaId is not { } empresa)
            throw new InvalidOperationException("Não há escritório aberto.");

        // Banco.DoEscritorio busca a chave desta máquina e converte o arquivo
        // se ele ainda estiver aberto, de uma versão anterior à cifra. O
        // caminho alternativo é dos testes, que usam banco descartável.
        var banco = arquivoEspelho is null
            ? Banco.DoEscritorio(empresa)
            : new Banco(arquivoEspelho);
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);

        Repositorio = new Repositorio(banco);
        Espelho = new Espelho(banco, Sessao);
        Espelho.Recusou += AnotarRecusa;

        // O que ficou na fila da vez anterior (queda de internet, fechou no meio)
        // NÃO sobe sozinho: pode ser trabalho de dias atrás que sobrescreveria o
        // que os colegas fizeram depois. Fica retido até a pessoa escolher, depois
        // de entrar (ver SobrasDeAntes). Antes isto travava o login.
        SobrasDeAntes = Espelho.SegurarSobras();

        if (SobrasDeAntes > 0 && Espelho.TemMarco)
        {
            // Abre sem apagar nada: só traz o que mudou. Recarregar tudo agora
            // destruiria justamente o que está esperando decisão.
            await Espelho.AtualizarAsync();
        }
        else
        {
            // Espelho novo (sem marco): não há o que decidir, segue o caminho de
            // sempre. A primeira carga traz tudo; nas seguintes, o mesmo caminho
            // sobe o que ficou pendente antes de baixar.
            Espelho.LiberarSobras();
            SobrasDeAntes = 0;
            await Espelho.BaixarTudoAsync();
        }

        // Escritório recém-criado e ainda vazio, com um banco de antes do
        // login no disco: é o caso de quem já usava o Verão sozinho. Os gatilhos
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

    /// <summary>Quanto esperar entre uma volta e outra do ciclo de segurança.</summary>
    public static readonly TimeSpan EsperaSemEscuta = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Fora do ar: 20 segundos (é assim que a tela descobre que a internet voltou). Quem está em DOIS ou mais escritórios:
    /// 30 segundos, porque o aviso em tempo real NÃO chega para essas contas (o servidor não sabe de qual escritório elas
    /// são ao decidir quem recebe o aviso), e a volta de segurança passa a ser o que faz a conversa e o resto andarem. Com
    /// um escritório só vale o intervalo normal (5 minutos): a escuta cuida do resto, e cada volta custa uma pergunta ao
    /// servidor, que tem cota.
    /// </summary>
    public static TimeSpan EsperaDoCiclo(bool online, int escritorios, TimeSpan intervalo) =>
        !online ? TimeSpan.FromSeconds(20)
        : escritorios > 1 ? (intervalo < EsperaSemEscuta ? intervalo : EsperaSemEscuta)
        : intervalo;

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
        VigiarOQueFoiFeitoAqui(ct);

        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                // Fora do ar, tenta de novo bem mais cedo: é assim que a tela
                // descobre que a internet voltou, e que a contagem do que está
                // à espera continua verdadeira.
                var espera = EsperaDoCiclo(_online, Sessao.Escritorios.Count, _intervalo);

                try { await Task.Delay(espera, ct); }
                catch (OperationCanceledException) { return; }

                if (ct.IsCancellationRequested) return;
                await SincronizarAsync(ct);
            }
        }, ct);
    }

    /// <summary>
    /// Repara em tudo que é feito nesta máquina e manda subir na hora.
    ///
    /// Sem isto, alteração local só subia de cinco em cinco minutos, ou de
    /// carona quando um aviso chegava de outra pessoa. Quem estava do outro
    /// lado ficava olhando uma tela parada esperando um dado que ainda nem
    /// tinha saído daqui — e o defeito se escondia justamente quando duas
    /// pessoas trabalhavam ao mesmo tempo, porque cada uma empurrava a outra.
    ///
    /// A fila é uma tabela de poucas linhas: contá-la a cada segundo não custa
    /// nada, e pega toda gravação, inclusive as que eu esqueceria de ligar
    /// uma a uma.
    /// </summary>
    private void VigiarOQueFoiFeitoAqui(CancellationToken ct)
    {
        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try { await Task.Delay(TimeSpan.FromMilliseconds(400), ct); }
                catch (OperationCanceledException) { return; }

                if (ct.IsCancellationRequested) return;

                var pendentes = 0;
                try { pendentes = Espelho?.Pendentes() ?? 0; } catch { continue; }

                // Espera meio segundo de silêncio: digitar um nome grava campo
                // a campo, e não vale uma subida por letra.
                if (pendentes > 0) Adiar(ct, TimeSpan.FromMilliseconds(250));
            }
        }, ct);
    }

    private void LigarEscuta(CancellationToken ct)
    {
        Escuta = new TempoReal(ConfigServidor.Carregar(), Sessao);

        // Um aviso raramente vem sozinho: salvar uma tarefa mexe na tarefa e
        // nos itens do checklist. Esperar o silêncio evita quatro consultas
        // onde uma resolve.
        Escuta.Mudou += _ => Adiar(ct, TimeSpan.FromMilliseconds(250));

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

    /// <summary>
    /// Junta avisos que chegam juntos numa sincronização só.
    ///
    /// Marca uma sincronização para daqui a pouco. Se já houver uma marcada,
    /// apenas anota que há mais coisa a fazer — não empurra a hora para
    /// frente.
    ///
    /// Adiar a cada aviso parecia mais econômico e era um defeito grave: com
    /// avisos chegando de tempos em tempos, a hora marcada era empurrada antes
    /// de chegar, e o aplicativo passava a nunca sincronizar. A tela do colega
    /// ficava parada sem nada indicar que algo estava errado. Uma espera que
    /// se renova para sempre é uma espera que nunca termina.
    /// </summary>
    private void Adiar(CancellationToken ct, TimeSpan? quanto = null)
    {
        Interlocked.Exchange(ref _pedido, 1);

        if (Interlocked.Exchange(ref _agendado, 1) == 1)
            return;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(quanto ?? TimeSpan.FromMilliseconds(250), ct);
            }
            catch (OperationCanceledException)
            {
                Interlocked.Exchange(ref _agendado, 0);
                return;
            }

            Interlocked.Exchange(ref _agendado, 0);
            await SincronizarAsync(ct);
        }, ct);
    }

    /// <summary>Já existe uma sincronização marcada e ainda não iniciada.</summary>
    private int _agendado;

    /// <summary>Pedido de sincronização feito enquanto outra estava em curso.</summary>
    private int _pedido;

    private async Task SincronizarAsync(CancellationToken ct)
    {
        if (Espelho is null) return;

        Interlocked.Exchange(ref _pedido, 1);

        // Já há uma rodando: ela vai ver o pedido antes de terminar. Antes isto
        // era um "desiste", e o pedido se perdia.
        if (!await _vez.WaitAsync(0, CancellationToken.None)) return;

        try
        {
            while (Interlocked.Exchange(ref _pedido, 0) == 1 && !ct.IsCancellationRequested)
                await UmaVoltaAsync(ct);
        }
        finally
        {
            _vez.Release();
        }
    }

    private async Task UmaVoltaAsync(CancellationToken ct)
    {
        try
        {
            var r = await Espelho!.AtualizarAsync(ct);

            var partes = new List<string>();
            if (_recusaRecente is not null && DateTime.UtcNow < _recusaAte)
                partes.Add(_recusaRecente);
            partes.AddRange(Espelho.Falhas);
            var queixa = partes.Count > 0 ? string.Join(" · ", partes) : null;

            Anunciar(true);
            Sincronizou?.Invoke(r, queixa);
        }
        catch (OperationCanceledException)
        {
            // O aplicativo está fechando.
        }
        catch (ErroServidor e) when (e.SemConexao)
        {
            global::Verao.Data.Registro.Aviso("sincronismo", "sem conexão com o servidor");
            Anunciar(false);
        }
        catch (Exception e)
        {
            global::Verao.Data.Registro.Erro("sincronismo", e);
            // Recusa do servidor é outra coisa: a rede está de pé, e o problema
            // é o que foi enviado. Vira queixa, não queda.
            Sincronizou?.Invoke(default, Recado(e));
        }
    }

    // Falha que não é do servidor não pode virar "sem conexão": mandaria a
    // pessoa conferir o roteador por causa de um defeito do aplicativo. Um
    // caso desses já se disfarçou de queda de rede aqui, e custou caro para
    // achar.
    private static string Recado(Exception e) => e is ErroServidor s
        ? s.Message
        : "Não consegui sincronizar agora. Vou tentar de novo em instantes.";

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
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("Abertura", ex_);
            // Fica para a próxima abertura.
        }
    }

    public void Dispose()
    {
        _ciclo?.Cancel();
        _ciclo?.Dispose();
        _ciclo = null;

        _carencia?.Cancel();
        _carencia?.Dispose();
        _carencia = null;

        Escuta?.Dispose();
        Escuta = null;

        _vez.Dispose();
        Sessao.Dispose();
    }
}
