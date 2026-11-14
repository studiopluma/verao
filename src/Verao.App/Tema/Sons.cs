using System.Runtime.InteropServices;
using Avalonia.Platform;
using Verao.Data;

namespace Verao.App.Tema;

/// <summary>As ações que fazem som (as 12 aprovadas em 13/11). Abrir e fechar telas NÃO fazem.</summary>
public enum Som
{
    Clique,
    Ligar,
    Desligar,
    TarefaConcluida,
    CronometroIniciar,
    CronometroParar,
    NaoSalvou,            // também usado para "sem internet"
    MensagemNova,
    Mencao,
    PedidoDeCorrecao,
    TutorialAbriu,
    TutorialConcluido,
}

/// <summary>
/// Os sons do aplicativo: ligados por padrão, em volume baixo, com um interruptor em
/// Configurações (guardado neste computador, como a aparência).
///
/// Toca pelo winmm do Windows (PlaySound, de memória): sem pacote novo e sem janela de mídia.
/// O volume é aplicado nas próprias amostras, uma vez, ao carregar: o PlaySound não tem volume.
/// Em qualquer outro sistema, ou em qualquer falha, fica mudo: som nunca pode derrubar nada.
///
/// Os arquivos estão em <c>Assets/Sons</c>. Os da Kenney (CC0) seguem com a licença ao lado;
/// os de mensagem, menção e interruptor foram gerados para o Verão.
/// </summary>
public static class Sons
{
    /// <summary>Quanto das amostras originais (0 a 1). Baixo de propósito: som de fundo, não alerta.</summary>
    public const double Volume = 0.35;

    /// <summary>
    /// O endereço usa o nome do ASSEMBLY (<c>Verao</c>, o do <c>Verao.exe</c>), e não o do projeto
    /// (<c>Verao.App</c>). Com o nome do projeto o arquivo nunca era achado, o erro era engolido de
    /// propósito (som não derruba nada) e nenhum som tocou: a prova passava porque não carregava nada.
    /// </summary>
    public const string Recursos = "avares://Verao/Assets/Sons/";

    private static string Arquivo = Path.Combine(PastaDoAplicativo.Raiz(), "sons.txt");

    private static bool? _ligado;
    /// <summary>
    /// Memória NÃO gerenciada, uma por som, que nunca é liberada: o PlaySound assíncrono lê do
    /// ponteiro depois que a chamada volta, e um vetor comum poderia ser movido pelo coletor.
    /// </summary>
    private static readonly Dictionary<Som, IntPtr> Cache = [];
    private static readonly object Trava = new();

    /// <summary>Para provas: nada toca de verdade, só se conta.</summary>
    public static bool Silenciado { get; set; }

    /// <summary>Quantas vezes <see cref="Tocar"/> pediu um som que não foi barrado (para provas).</summary>
    public static int Pedidos { get; private set; }

    public static Som? UltimoPedido { get; private set; }

    /// <summary>O interruptor da pessoa. Padrão: ligado.</summary>
    public static bool Ligado
    {
        get => _ligado ??= Ler();
        set
        {
            _ligado = value;
            Gravar(value);
        }
    }

    private static bool _botoesLigados;

    /// <summary>
    /// Faz todo botão do aplicativo clicar (e todo interruptor ligar ou desligar), sem que
    /// cada tela precise saber. Chamado uma vez, ao subir o aplicativo.
    /// </summary>
    public static void LigarAosBotoes()
    {
        if (_botoesLigados) return;
        _botoesLigados = true;

        Avalonia.Controls.Button.ClickEvent.AddClassHandler<Avalonia.Controls.Button>((botao, _) =>
        {
            // O Click chega depois de o estado do interruptor mudar.
            if (botao is Avalonia.Controls.Primitives.ToggleButton t && t.IsChecked is { } marcado)
                Tocar(marcado ? Som.Ligar : Som.Desligar);
            else
                Tocar(Som.Clique);
        });
    }

    /// <summary>Só para provas: guarda a preferência num arquivo descartável e a relê.</summary>
    public static void UsarArquivo(string caminho)
    {
        Arquivo = caminho;
        _ligado = null;
    }

    private static string NomeBase(Som som) => som switch
    {
        Som.Clique => "click_003",
        Som.Ligar => "toggle_C_ligar",
        Som.Desligar => "toggle_C_desligar",
        Som.TarefaConcluida => "confirmation_001",
        Som.CronometroIniciar => "drop_004",
        Som.CronometroParar => "drop_002",
        Som.NaoSalvou => "error_003",
        Som.MensagemNova => "msg2_D_suave",
        Som.Mencao => "mencao2_A_arpejo",
        Som.PedidoDeCorrecao => "question_002",
        Som.TutorialAbriu => "maximize_008",
        Som.TutorialConcluido => "confirmation_001",
        _ => throw new ArgumentOutOfRangeException(nameof(som)),
    };

    /// <summary>O nome do recurso (para a prova conferir que todos existem).</summary>
    public static string NomeDoArquivo(Som som) => NomeBase(som) + ".wav";

    /// <summary>O arquivo do som está embutido no aplicativo, no endereço que <see cref="Tocar"/> usa? (para a prova)</summary>
    public static bool RecursoExiste(Som som) => AssetLoader.Exists(new Uri($"{Recursos}{NomeDoArquivo(som)}"));

    /// <summary>Toca o som, se estiver ligado. Nunca lança.</summary>
    public static void Tocar(Som som)
    {
        try
        {
            if (!Ligado) return;

            Pedidos++;
            UltimoPedido = som;

            if (Silenciado || !OperatingSystem.IsWindows()) return;

            var ponteiro = Carregar(som);
            if (ponteiro == IntPtr.Zero) return;

            // SND_MEMORY | SND_ASYNC | SND_NODEFAULT.
            PlaySound(ponteiro, IntPtr.Zero, 0x0004 | 0x0001 | 0x0002);
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("Sons", ex_);
        }
    }

    private static IntPtr Carregar(Som som)
    {
        lock (Trava)
        {
            if (Cache.TryGetValue(som, out var pronto)) return pronto;

            using var s = AssetLoader.Open(new Uri($"{Recursos}{NomeDoArquivo(som)}"));
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            var bytes = ms.ToArray();
            EscalarVolume(bytes, Volume);

            var memoria = Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, memoria, bytes.Length);
            Cache[som] = memoria;
            return memoria;
        }
    }

    /// <summary>
    /// Multiplica as amostras PCM de 16 bits de um WAV (no próprio vetor), preservando o
    /// cabeçalho. Procura o bloco "data" em vez de supor onde ele começa, porque alguns WAV
    /// trazem blocos extras antes dele. Público para a prova conferir o resultado.
    /// </summary>
    public static void EscalarVolume(byte[] wav, double fator)
    {
        // "RIFF"...."WAVE" e depois blocos: [4 letras][tamanho de 4 bytes][conteúdo].
        var i = 12;
        while (i + 8 <= wav.Length)
        {
            var tamanho = BitConverter.ToInt32(wav, i + 4);
            if (wav[i] == (byte)'d' && wav[i + 1] == (byte)'a' && wav[i + 2] == (byte)'t' && wav[i + 3] == (byte)'a')
            {
                var inicio = i + 8;
                var fim = Math.Min(wav.Length, inicio + Math.Max(0, tamanho));
                for (var p = inicio; p + 1 < fim; p += 2)
                {
                    var amostra = (short)(wav[p] | (wav[p + 1] << 8));
                    var nova = (short)Math.Clamp(Math.Round(amostra * fator), short.MinValue, short.MaxValue);
                    wav[p] = (byte)(nova & 0xFF);
                    wav[p + 1] = (byte)((nova >> 8) & 0xFF);
                }
                return;
            }
            i += 8 + tamanho + (tamanho & 1);   // blocos têm tamanho par (com preenchimento)
        }
    }

    private static bool Ler()
    {
        try
        {
            return !File.Exists(Arquivo) || File.ReadAllText(Arquivo).Trim() != "nao";
        }
        catch
        {
            return true;
        }
    }

    private static void Gravar(bool ligado)
    {
        try
        {
            File.WriteAllText(Arquivo, ligado ? "sim" : "nao");
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("Sons", ex_);
        }
    }

    [DllImport("winmm.dll", EntryPoint = "PlaySound", SetLastError = false)]
    private static extern bool PlaySound(IntPtr dados, IntPtr modulo, uint flags);
}
