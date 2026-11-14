using System.Diagnostics;
using System.Text;

namespace Verao.Data;

/// <summary>
/// O arquivo de registro do aplicativo: onde ficam, com data e hora, os erros
/// que antes sumiam em silêncio e as operações que demoraram demais. Existe
/// para o próximo travamento deixar rastro — sem ele, "o aplicativo travou" é
/// uma frase sem ponto de partida.
///
/// Fica em <c>%APPDATA%\Verao\logs\verao-AAAA-MM-DD.log</c>, um arquivo por dia.
/// O que se escreve é só o que aconteceu (qual operação, qual erro, quanto
/// demorou) e nunca o CONTEÚDO do trabalho: nomes de cliente, valores e textos
/// de tarefa não entram aqui. A mensagem de uma exceção, porém, é do sistema e
/// pode citar um trecho de comando ou caminho de arquivo — por isso o arquivo é
/// do usuário, local, e nunca sobe para o servidor.
///
/// Só escreve depois de <see cref="Iniciar"/>, que o aplicativo chama ao abrir:
/// o pré-visualizador e os testes usam as mesmas classes e não podem sujar a
/// pasta de quem os roda. Nada aqui pode lançar exceção — registrar um erro não
/// pode ser o erro.
/// </summary>
public static class Registro
{
    private static readonly object Trava = new();
    private static string? _pasta;

    /// <summary>O mesmo erro repetido (um laço que falha toda hora) vale uma linha por este intervalo.</summary>
    private static readonly TimeSpan Silencio = TimeSpan.FromSeconds(30);
    private static readonly Dictionary<string, (DateTime Quando, int Suprimidas)> Vistas = [];

    /// <summary>Teto de um arquivo do dia; passado isto, para de escrever (e avisa uma vez).</summary>
    private const long TetoDoArquivo = 4 * 1024 * 1024;

    /// <summary>Dias de registro guardados. Os mais antigos saem sozinhos: o arquivo é do próprio aplicativo.</summary>
    private const int DiasGuardados = 30;

    /// <summary>O que o aplicativo está fazendo AGORA na linha da tela (para o vigia dizer o que travou).</summary>
    public static volatile string Atual = "";

    /// <param name="pasta">Só para testes: uma pasta à parte. Normalmente a pasta do aplicativo.</param>
    public static void Iniciar(string? pasta = null)
    {
        try
        {
            _pasta = pasta ?? Path.Combine(PastaDoAplicativo.Raiz(), "logs");
            Directory.CreateDirectory(_pasta);

            foreach (var velho in Directory.EnumerateFiles(_pasta, "verao-*.log"))
                if (File.GetLastWriteTime(velho) < DateTime.Now.AddDays(-DiasGuardados))
                    File.Delete(velho);

            Info("aplicativo", $"aberto (versão {typeof(Registro).Assembly.GetName().Version})");
        }
        catch
        {
            _pasta = null;   // sem pasta gravável, o aplicativo segue sem registro
        }
    }

    /// <summary>Só para testes: volta ao estado de antes de <see cref="Iniciar"/>.</summary>
    public static void Parar()
    {
        lock (Trava)
        {
            _pasta = null;
            Vistas.Clear();
        }
    }

    public static void Info(string onde, string mensagem) => Escrever("INFO", onde, mensagem, null);

    public static void Aviso(string onde, string mensagem) => Escrever("AVISO", onde, mensagem, null);

    public static void Erro(string onde, Exception e) => Escrever("ERRO", onde, e.Message, e);

    private static void Escrever(string nivel, string onde, string mensagem, Exception? e)
    {
        if (_pasta is null) return;

        try
        {
            var chave = $"{nivel}|{onde}|{mensagem}";
            var agora = DateTime.Now;
            int suprimidas;

            lock (Trava)
            {
                if (Vistas.TryGetValue(chave, out var vista) && agora - vista.Quando < Silencio)
                {
                    Vistas[chave] = (vista.Quando, vista.Suprimidas + 1);
                    return;
                }

                suprimidas = Vistas.TryGetValue(chave, out var anterior) ? anterior.Suprimidas : 0;
                Vistas[chave] = (agora, 0);
                if (Vistas.Count > 500) Vistas.Clear();   // nunca cresce sem limite

                var arquivo = Path.Combine(_pasta, $"verao-{agora:yyyy-MM-dd}.log");
                if (File.Exists(arquivo) && new FileInfo(arquivo).Length > TetoDoArquivo) return;

                var linha = new StringBuilder();
                linha.Append(agora.ToString("HH:mm:ss.fff")).Append(' ').Append(nivel.PadRight(5)).Append(' ')
                     .Append('[').Append(onde).Append("] ").Append(mensagem);
                if (suprimidas > 0) linha.Append($"  (+{suprimidas} iguais nos últimos instantes)");
                linha.AppendLine();
                if (e is not null) linha.AppendLine(e.ToString());

                File.AppendAllText(arquivo, linha.ToString(), Encoding.UTF8);
            }
        }
        catch
        {
            // registrar não pode ser o problema
        }
    }

    /// <summary>
    /// Marca uma operação: enquanto dura, <see cref="Atual"/> diz qual é; ao
    /// terminar, se passou do limite, vira uma linha de AVISO. É assim que um
    /// travamento deixa de ser "demorou" e passa a ter nome e duração.
    /// </summary>
    public static IDisposable Fazendo(string operacao, int limiteMs = 250) => new Medida(operacao, limiteMs);

    private sealed class Medida : IDisposable
    {
        private readonly string _operacao;
        private readonly int _limite;
        private readonly string _antes;
        private readonly long _inicio = Stopwatch.GetTimestamp();

        public Medida(string operacao, int limite)
        {
            _operacao = operacao;
            _limite = limite;
            _antes = Atual;
            Atual = operacao;
        }

        public void Dispose()
        {
            Atual = _antes;
            var ms = (long)Stopwatch.GetElapsedTime(_inicio).TotalMilliseconds;
            if (ms >= _limite) Aviso("lento", $"{_operacao} levou {ms} ms");
        }
    }
}
