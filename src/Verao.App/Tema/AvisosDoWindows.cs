using Microsoft.Toolkit.Uwp.Notifications;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.Tema;

/// <summary>
/// As escolhas da pessoa sobre os avisos do Windows da conversa. Só neste computador (como os sons e a aparência):
/// quem quer silêncio no notebook de casa pode manter os avisos ligados no do escritório.
/// </summary>
public static class PreferenciasDeAvisos
{
    private static string Arquivo = Path.Combine(PastaDoAplicativo.Raiz(), "avisos.txt");

    private static NivelDeAviso? _nivel;
    private static bool? _mostrarTexto;

    /// <summary>Quanto avisar. Padrão: todas (menções, e a conversa da equipe quando não está à vista).</summary>
    public static NivelDeAviso Nivel
    {
        get { Ler(); return _nivel!.Value; }
        set { Ler(); _nivel = value; Gravar(); }
    }

    /// <summary>Se o aviso mostra o texto da mensagem. Padrão: sim.</summary>
    public static bool MostrarTexto
    {
        get { Ler(); return _mostrarTexto!.Value; }
        set { Ler(); _mostrarTexto = value; Gravar(); }
    }

    /// <summary>Só para provas: guarda num arquivo descartável e relê.</summary>
    public static void UsarArquivo(string caminho)
    {
        Arquivo = caminho;
        _nivel = null;
        _mostrarTexto = null;
    }

    private static void Ler()
    {
        if (_nivel is not null && _mostrarTexto is not null) return;

        var nivel = NivelDeAviso.Todas;
        var texto = true;
        try
        {
            if (File.Exists(Arquivo))
                foreach (var linha in File.ReadAllLines(Arquivo))
                {
                    var partes = linha.Split('=', 2, StringSplitOptions.TrimEntries);
                    if (partes.Length != 2) continue;
                    if (partes[0] == "nivel")
                        nivel = partes[1] switch
                        {
                            "mencoes" => NivelDeAviso.SoMencoes,
                            "desligado" => NivelDeAviso.Desligado,
                            _ => NivelDeAviso.Todas,
                        };
                    else if (partes[0] == "texto")
                        texto = partes[1] != "nao";
                }
        }
        catch
        {
            // Arquivo ilegível: valem os padrões.
        }

        _nivel = nivel;
        _mostrarTexto = texto;
    }

    private static void Gravar()
    {
        try
        {
            var nivel = _nivel switch
            {
                NivelDeAviso.SoMencoes => "mencoes",
                NivelDeAviso.Desligado => "desligado",
                _ => "todas",
            };
            File.WriteAllText(Arquivo, $"nivel={nivel}\ntexto={(_mostrarTexto == false ? "nao" : "sim")}\n");
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("Avisos", ex_);
        }
    }
}

/// <summary>Quem põe um aviso na tela. As provas trocam por um de mentira: o Avalonia sem janela não tem aviso do Windows.</summary>
public interface IMostradorDeAvisos
{
    void Mostrar(AvisoDeConversa aviso);
}

/// <summary>
/// O aviso do Windows de verdade, com a identidade do Verão (o Velopack dá ao atalho e ao processo a identidade
/// <c>velopack.StudioPluma.Verao</c>; instalado pela Loja vale a do pacote). Nunca lança: aviso não pode derrubar nada.
///
/// O que não se enxerga:
///  * O Windows só entrega aviso a quem tem um atalho no menu Iniciar com identidade. Rodando por "dotnet run" não há
///    atalho, e o pacote cuida disso por conta própria (grava a identidade no registro do usuário); por isso o aviso
///    pode aparecer com o nome do executável de desenvolvimento. Instalado, aparece como "Verao".
///  * O som é do próprio Verão (<see cref="Sons"/>), então o aviso do Windows é mudo, para não tocar duas vezes.
///  * Clicar no aviso com o Verão aberto traz a janela à frente na conversa certa. Com o Verão FECHADO, o Windows abre o
///    executável; o clique chega por <see cref="AoClicar"/> assim que o aplicativo se inscreve (ver
///    <see cref="ChaveDoCliquePendente"/>), então a inscrição acontece cedo, antes de qualquer janela.
///  * Cada conversa tem o seu aviso (a etiqueta é a chave da conversa): um aviso novo da mesma conversa SUBSTITUI o antigo
///    na Central de Ações, em vez de empilhar.
/// </summary>
public sealed class MostradorDeAvisosDoWindows : IMostradorDeAvisos
{
    private const string Argumento = "conversa";

    /// <summary>
    /// Quem leva a pessoa à conversa quando ela clica num aviso (a chave da conversa). Só a janela principal de agora
    /// escuta, por isso é uma propriedade e não um evento: com um evento, cada janela refeita (trocar de escritório)
    /// deixaria a antiga escutando. Pode ser chamada fora da linha da tela.
    /// </summary>
    public static Action<string>? AoClicar { get; set; }

    /// <summary>
    /// O clique que abriu o aplicativo (aviso clicado com o Verão fechado), enquanto a janela principal não existe.
    /// A janela o lê e o zera ao ficar pronta.
    /// </summary>
    public static string? ChaveDoCliquePendente { get; set; }

    private static bool _inscrito;

    /// <summary>Escuta os cliques. Deve ser chamado cedo, uma vez: um clique que abriu o aplicativo chega logo depois.</summary>
    public static void Inscrever()
    {
        if (_inscrito) return;
        _inscrito = true;

        try
        {
            ToastNotificationManagerCompat.OnActivated += e =>
            {
                try
                {
                    var argumentos = ToastArguments.Parse(e.Argument);
                    if (!argumentos.TryGetValue(Argumento, out var chave)) return;

                    if (AoClicar is { } alguem) alguem(chave);
                    else ChaveDoCliquePendente = chave;
                }
                catch (Exception ex_)
                {
                    global::Verao.Data.Registro.Erro("Avisos", ex_);
                }
            };
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("Avisos", ex_);
        }
    }

    /// <summary>Tira do Windows o que os avisos gravaram no registro (ao desinstalar).</summary>
    public static void Desinstalar()
    {
        try { ToastNotificationManagerCompat.Uninstall(); }
        catch { /* desinstalar não pode falhar por causa disto */ }
    }

    public void Mostrar(AvisoDeConversa aviso)
    {
        try
        {
            var construtor = new ToastContentBuilder()
                .AddArgument(Argumento, aviso.Chave)
                .AddText(aviso.Titulo);

            if (aviso.Texto.Length > 0) construtor.AddText(aviso.Texto);
            if (aviso.Contexto.Length > 0) construtor.AddAttributionText(aviso.Contexto);

            construtor
                .AddAudio(new ToastAudio { Silent = true })
                .Show(aviso_ =>
                {
                    aviso_.Tag = aviso.Chave.Length <= 64 ? aviso.Chave : aviso.Chave[..64];
                    aviso_.Group = "conversa";
                    aviso_.ExpirationTime = DateTimeOffset.Now.AddDays(1);
                });
        }
        catch (Exception ex_)
        {
            UltimaFalha = ex_;
            global::Verao.Data.Registro.Erro("Avisos", ex_);
        }
    }

    /// <summary>A última falha ao mostrar um aviso (nunca sobe como exceção; para provas e diagnóstico).</summary>
    public static Exception? UltimaFalha { get; private set; }
}
