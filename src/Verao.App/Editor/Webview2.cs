using Microsoft.Win32;

namespace Verao.App.Editor;

/// <summary>
/// O editor de documentos roda no WebView2 da Microsoft (o mesmo motor do navegador Edge). Ele já vem no
/// Windows 11 e em quase todo Windows 10 atualizado, mas pode faltar. Sem ele a janela do editor não abre:
/// melhor avisar com clareza do que mostrar uma tela em branco.
/// </summary>
public static class Webview2
{
    /// <summary>O identificador do WebView2 Runtime no registro do Windows (fixo, da Microsoft).</summary>
    private const string Identificador = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";

    public const string Orientacao =
        "O editor de documentos usa o WebView2 da Microsoft, que não foi encontrado neste computador. " +
        "Ele é gratuito: procure por “WebView2 Runtime” no site da Microsoft, instale e abra o Verão de novo. " +
        "Enquanto isso, use “Baixar” para editar o modelo no Word.";

    public static bool Instalado()
    {
        if (!OperatingSystem.IsWindows()) return true;   // nos outros sistemas o motor é o do próprio sistema

        string[] caminhos =
        [
            $@"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{Identificador}",
            $@"SOFTWARE\Microsoft\EdgeUpdate\Clients\{Identificador}",
        ];

        foreach (var raiz in new[] { Registry.LocalMachine, Registry.CurrentUser })
            foreach (var caminho in caminhos)
            {
                try
                {
                    using var chave = raiz.OpenSubKey(caminho);
                    if (chave?.GetValue("pv") is string versao && versao.Length > 0 && versao != "0.0.0.0")
                        return true;
                }
                catch { /* sem permissão para ler esta chave: tenta a próxima */ }
            }

        return false;
    }
}
