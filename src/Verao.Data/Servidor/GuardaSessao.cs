using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Verao.Data;

namespace Verao.Data.Servidor;

/// <summary>
/// Guarda a sessão entre aberturas do aplicativo, para não pedir senha todo dia.
///
/// O que fica guardado é o "refresh token" — a credencial que renova o acesso.
/// Quem o tiver entra na conta. Por isso ele nunca é escrito em texto puro: no
/// Windows é cifrado com a proteção do próprio sistema, amarrada à conta de
/// usuário da máquina. Copiar o arquivo para outro computador não adianta.
/// </summary>
public sealed class GuardaSessao
{
    private readonly string _caminho;

    public GuardaSessao(string? caminho = null)
    {
        _caminho = caminho ?? Path.Combine(PastaDoAplicativo.Raiz(), "sessao.dat");

        Directory.CreateDirectory(Path.GetDirectoryName(_caminho)!);
    }

    private sealed record Guardado(string RefreshToken, string Email);

    public void Salvar(string refreshToken, string email)
    {
        try
        {
            var claro = JsonSerializer.SerializeToUtf8Bytes(new Guardado(refreshToken, email));
            File.WriteAllBytes(_caminho, Cifrar(claro));
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("GuardaSessao", ex_);
            // Não conseguir lembrar a sessão é incômodo, não é falha de uso.
        }
    }

    public (string RefreshToken, string Email)? Ler()
    {
        try
        {
            if (!File.Exists(_caminho))
                return null;

            var claro = Decifrar(File.ReadAllBytes(_caminho));
            var lido = JsonSerializer.Deserialize<Guardado>(claro);

            return lido is null || string.IsNullOrWhiteSpace(lido.RefreshToken)
                ? null
                : (lido.RefreshToken, lido.Email);
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("GuardaSessao", ex_);
            // Arquivo de outra máquina, de outro usuário ou corrompido:
            // trata como "não há sessão guardada" e pede login.
            Apagar();
            return null;
        }
    }

    public void Apagar()
    {
        try
        {
            if (File.Exists(_caminho))
                File.Delete(_caminho);
        }
        catch { }
    }

    // ------------------------------------------------------------------------

    private static readonly byte[] Tempero = Encoding.UTF8.GetBytes("Verão.sessao.v1");

    private static byte[] Cifrar(byte[] claro)
    {
        if (OperatingSystem.IsWindows())
            return ProtectedData.Protect(claro, Tempero, DataProtectionScope.CurrentUser);

        // Fora do Windows não existe proteção equivalente pronta. Em vez de
        // fingir que protege, o arquivo é marcado como não cifrado — e o
        // aplicativo é para Windows.
        var marcado = new byte[claro.Length + 1];
        marcado[0] = 0;
        claro.CopyTo(marcado, 1);
        return marcado;
    }

    private static byte[] Decifrar(byte[] guardado)
    {
        if (OperatingSystem.IsWindows())
            return ProtectedData.Unprotect(guardado, Tempero, DataProtectionScope.CurrentUser);

        return guardado[1..];
    }
}
