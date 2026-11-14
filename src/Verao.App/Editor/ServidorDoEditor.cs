using System.Net;
using System.Net.Sockets;

namespace Verao.App.Editor;

/// <summary>
/// Serve a página do editor de documentos (HTML, JavaScript e CSS) para a janela embutida do Verão.
///
/// Por que existe: o WebView2 recusa módulos JavaScript abertos por <c>file://</c>, e a entrega por
/// <c>NavigateToString</c> tem limite de uns 2 MB (o editor tem mais de 7 MB). Um servidor local
/// mínimo resolve os dois, sem pacote novo.
///
/// Segurança, em camadas:
///  * escuta SÓ em 127.0.0.1 (nunca na rede), numa porta livre sorteada a cada execução;
///  * entrega SOMENTE três arquivos fixos (nada de listar pasta, nada de caminho dado pelo pedido,
///    então não há como "subir" diretórios);
///  * só aceita GET, e só com o Host esperado (barra o truque de apontar um nome de site para
///    127.0.0.1 para ler dali);
///  * não recebe nada: os documentos viajam por mensagem entre a página e o aplicativo, nunca por aqui.
/// </summary>
public sealed class ServidorDoEditor : IDisposable
{
    private static readonly Dictionary<string, (string Arquivo, string Tipo)> Permitidos = new(StringComparer.Ordinal)
    {
        ["/"] = ("index.html", "text/html; charset=utf-8"),
        ["/index.html"] = ("index.html", "text/html; charset=utf-8"),
        ["/editor.js"] = ("editor.js", "text/javascript; charset=utf-8"),
        ["/editor.css"] = ("editor.css", "text/css; charset=utf-8"),
    };

    private readonly HttpListener _escuta = new();
    private readonly Func<string, byte[]?> _ler;
    private readonly CancellationTokenSource _parar = new();
    private readonly string _hostEsperado;

    /// <summary>Onde a janela deve navegar.</summary>
    public Uri Endereco { get; }

    /// <summary>Onde o aplicativo guarda a página do editor, embutida no próprio executável.</summary>
    private const string RecursosDoEditor = "avares://Verao/Editor/Pagina/";

    /// <summary>
    /// Lê um dos arquivos permitidos dos recursos EMBUTIDOS no executável (por isso não depende de
    /// nenhuma pasta ao lado do programa, que a publicação em arquivo único não garante).
    /// </summary>
    public static byte[]? LerDosRecursos(string arquivo)
    {
        try
        {
            using var s = Avalonia.Platform.AssetLoader.Open(new Uri(RecursosDoEditor + arquivo));
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }
        catch (FileNotFoundException) { return null; }
    }

    /// <summary>Lê de uma pasta (usado só pela prova, que não tem o executável do Verão).</summary>
    public static Func<string, byte[]?> LerDaPasta(string pasta) =>
        arquivo => File.Exists(Path.Combine(pasta, arquivo)) ? File.ReadAllBytes(Path.Combine(pasta, arquivo)) : null;

    /// <summary>Os três arquivos têm de existir; sem eles não adianta subir o servidor.</summary>
    public static bool Completo(Func<string, byte[]?> ler) =>
        Permitidos.Values.Select(v => v.Arquivo).Distinct().All(a => ler(a) is { Length: > 0 });

    /// <param name="ler">De onde vêm os arquivos: <see cref="LerDosRecursos"/> no Verão.</param>
    public ServidorDoEditor(Func<string, byte[]?> ler)
    {
        if (!Completo(ler))
            throw new FileNotFoundException("Os arquivos do editor de documentos não foram encontrados.");

        _ler = ler;

        var porta = PortaLivre();
        _hostEsperado = $"127.0.0.1:{porta}";
        _escuta.Prefixes.Add($"http://{_hostEsperado}/");
        _escuta.Start();
        Endereco = new Uri($"http://{_hostEsperado}/");

        _ = Task.Run(AtenderAsync);
    }

    private static int PortaLivre()
    {
        var t = new TcpListener(IPAddress.Loopback, 0);
        t.Start();
        var porta = ((IPEndPoint)t.LocalEndpoint).Port;
        t.Stop();
        return porta;
    }

    private async Task AtenderAsync()
    {
        while (!_parar.IsCancellationRequested && _escuta.IsListening)
        {
            HttpListenerContext contexto;
            try { contexto = await _escuta.GetContextAsync(); }
            catch { return; }   // encerrado

            _ = Task.Run(() => Responder(contexto));
        }
    }

    private void Responder(HttpListenerContext contexto)
    {
        try
        {
            var pedido = contexto.Request;
            var resposta = contexto.Response;

            if (pedido.HttpMethod != "GET" || !string.Equals(pedido.Headers["Host"], _hostEsperado, StringComparison.OrdinalIgnoreCase))
            {
                resposta.StatusCode = 403;
                return;
            }

            // O caminho vem do pedido, mas só vale se for EXATAMENTE um dos quatro permitidos.
            if (!Permitidos.TryGetValue(pedido.Url!.AbsolutePath, out var item))
            {
                resposta.StatusCode = 404;
                return;
            }

            var bytes = _ler(item.Arquivo);
            if (bytes is null)
            {
                resposta.StatusCode = 404;
                return;
            }

            resposta.ContentType = item.Tipo;
            resposta.ContentLength64 = bytes.Length;
            resposta.AddHeader("Cache-Control", "no-store");
            resposta.AddHeader("X-Content-Type-Options", "nosniff");
            resposta.OutputStream.Write(bytes, 0, bytes.Length);
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("ServidorDoEditor", ex_);
        }
        finally
        {
            try { contexto.Response.Close(); } catch { /* o cliente já foi embora */ }
        }
    }

    public void Dispose()
    {
        _parar.Cancel();
        try { _escuta.Stop(); _escuta.Close(); } catch { /* já parado */ }
        _parar.Dispose();
    }
}
