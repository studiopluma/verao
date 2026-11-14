using System.Security.Cryptography;

namespace Verao.Data;

/// <summary>
/// A chave que abre o espelho do escritório.
///
/// O espelho guarda tudo: projetos, contatos, telefones, documentos, horas.
/// Sem chave, ele é um arquivo SQLite comum — qualquer pessoa que alcance o
/// arquivo abre num programa gratuito e lê o escritório inteiro, sem senha.
///
/// A chave é sorteada uma vez por escritório, guardada ao lado do banco e
/// cifrada com a proteção do próprio Windows, amarrada à conta de usuário da
/// máquina. Copiar os dois arquivos para outro computador não adianta: lá a
/// chave não decifra.
///
/// **O que isto protege e o que não protege.** Protege o arquivo que sai da
/// máquina — backup na nuvem, pen drive, disco de computador vendido, outra
/// conta de usuário no mesmo Windows. Não protege contra alguém já dentro da
/// sua conta do Windows, com a máquina ligada: ali a proteção do sistema
/// decifra para quem pedir, porque é exatamente isso que ela existe para
/// fazer. Para esse caso o que vale é o BitLocker e a tela de bloqueio.
/// </summary>
public static class ChaveDoEspelho
{
    /// <summary>Amarra a proteção a este uso. Não é segredo; é rótulo.</summary>
    private static readonly byte[] Tempero = "Verao.espelho.v1"u8.ToArray();

    private static string Arquivo(Guid empresaId)
        => Path.Combine(PastaDoAplicativo.Raiz(), $"chave-{empresaId:N}.dat");

    /// <summary>
    /// A chave deste escritório, criando na primeira vez. Devolve nulo quando
    /// a máquina não oferece a proteção do sistema — aí o banco fica aberto,
    /// como era antes, em vez de o aplicativo deixar de abrir.
    /// </summary>
    public static string? Obter(Guid empresaId)
    {
        var caminho = Arquivo(empresaId);

        try
        {
            if (File.Exists(caminho))
                return Decifrar(File.ReadAllBytes(caminho));
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("ChaveDoEspelho", ex_);
            // Chave de outra máquina, de outro usuário, ou corrompida. Não dá
            // para recuperar, e não precisa: o espelho é cópia do servidor.
            // Apagar os dois faz o aplicativo montar tudo de novo, com chave
            // nova — o que também é o caminho de quem restaurou um backup.
            try { File.Delete(caminho); } catch { /* segue */ }
            try { File.Delete(Banco.CaminhoDoEspelho(empresaId)); } catch { /* segue */ }
        }

        try
        {
            var nova = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            File.WriteAllBytes(caminho, Cifrar(nova));
            return nova;
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("ChaveDoEspelho", ex_);
            return null;
        }
    }

    /// <summary>Some com a chave. Usado ao sair da conta de vez.</summary>
    public static void Esquecer(Guid empresaId)
    {
        try { File.Delete(Arquivo(empresaId)); } catch { /* nada a fazer */ }
    }

    // ----------------------------------------------------------------- cifra
    // Mesma proteção do sessao.dat: DPAPI no escopo do usuário. Fora do
    // Windows não existe equivalente pronto, e o retorno nulo lá em cima já
    // cobre esse caso.

    private static byte[] Cifrar(string claro)
    {
#pragma warning disable CA1416
        return ProtectedData.Protect(System.Text.Encoding.UTF8.GetBytes(claro),
                                     Tempero, DataProtectionScope.CurrentUser);
#pragma warning restore CA1416
    }

    private static string Decifrar(byte[] guardado)
    {
#pragma warning disable CA1416
        return System.Text.Encoding.UTF8.GetString(
            ProtectedData.Unprotect(guardado, Tempero, DataProtectionScope.CurrentUser));
#pragma warning restore CA1416
    }
}
