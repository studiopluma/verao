using System.Text.Json;

namespace Verao.Data.Servidor;

/// <summary>
/// Endereço do servidor e chave pública.
///
/// A chave "anon" é pública por natureza: ela viaja dentro do executável e
/// qualquer pessoa consegue extraí-la. Não há segredo a proteger aqui — quem
/// decide o que cada pessoa enxerga são as políticas do banco, em
/// servidor/02_acesso.sql. A chave que precisa ficar em segredo, a de serviço,
/// nunca entra neste aplicativo.
/// </summary>
public sealed class ConfigServidor
{
    public required string Url { get; init; }
    public required string ChavePublica { get; init; }

    public string UrlRest => $"{Url.TrimEnd('/')}/rest/v1";
    public string UrlAuth => $"{Url.TrimEnd('/')}/auth/v1";

    /// <summary>
    /// Canal de tempo real. É o mesmo endereço do projeto, trocando http por
    /// ws: a conexão fica aberta em vez de ser uma pergunta por vez.
    /// </summary>
    public string UrlTempoReal =>
        $"{Url.TrimEnd('/').Replace("https://", "wss://").Replace("http://", "ws://")}"
        + "/realtime/v1/websocket";

    private const string Arquivo = "servidor.json";

    /// <summary>
    /// Lê a configuração de um arquivo ao lado do executável, caindo nos
    /// valores padrão quando ele não existe. O arquivo permite apontar o
    /// aplicativo para outro projeto sem recompilar.
    /// </summary>
    public static ConfigServidor Carregar()
    {
        var caminho = Path.Combine(AppContext.BaseDirectory, Arquivo);

        if (File.Exists(caminho))
        {
            try
            {
                var lido = JsonSerializer.Deserialize<ConfigServidor>(File.ReadAllText(caminho));
                if (lido is not null &&
                    !string.IsNullOrWhiteSpace(lido.Url) &&
                    !string.IsNullOrWhiteSpace(lido.ChavePublica))
                {
                    return lido;
                }
            }
            catch (Exception ex_)
            {
                global::Verao.Data.Registro.Erro("ConfigServidor", ex_);
                // Arquivo corrompido não pode impedir o aplicativo de abrir.
            }
        }

        return Padrao;
    }

    public static readonly ConfigServidor Padrao = new()
    {
        Url = "https://jqxmykamirqlljhpurqf.supabase.co",
        ChavePublica =
            "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9." +
            "eyJpc3MiOiJzdXBhYmFzZSIsInJlZiI6ImpxeG15a2FtaXJxbGxqaHB1cnFmIiwicm9sZSI6ImFub24i" +
            "LCJpYXQiOjE3ODYxMDkyNDcsImV4cCI6MjEwMTY4NTI0N30." +
            "6MPxXDZO3jxrh5Zy0Yfiqgxv8AFAQcBCHJqI-YS8HmM"
    };
}
