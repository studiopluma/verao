namespace Verao.Data;

/// <summary>
/// A pasta onde esta máquina guarda o espelho do escritório, a sessão e o
/// banco de antes do servidor.
///
/// Existe por dois motivos. O primeiro é que o nome da pasta aparecia em três
/// lugares diferentes, e três cópias de um caminho é uma a caminho de ficar
/// para trás. O segundo é a mudança de nome: o aplicativo se chamava GEA e
/// gravava em <c>%APPDATA%\GEA</c>. Quem já usava tem a sessão e o espelho lá.
/// Se a pasta nova nascesse vazia, cada pessoa teria de entrar de novo e
/// esperar o espelho ser refeito do zero — sem perder nada, porque os dados
/// moram no servidor, mas com um susto que ninguém pediu.
/// </summary>
public static class PastaDoAplicativo
{
    private const string Nome = "Verao";
    private const string NomeAntigo = "GEA";

    private static readonly object _tranca = new();
    private static bool _conferida;

    /// <summary>
    /// O caminho da pasta, criando-a se preciso. Na primeira chamada de cada
    /// execução, confere se há uma pasta antiga para trazer.
    /// </summary>
    public static string Raiz()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var nova = Path.Combine(appData, Nome);

        lock (_tranca)
        {
            if (!_conferida)
            {
                _conferida = true;
                TrazerPastaAntiga(Path.Combine(appData, NomeAntigo), nova);
            }
        }

        Directory.CreateDirectory(nova);
        return nova;
    }

    /// <summary>
    /// Move a pasta antiga inteira, de uma vez. Mover é preferível a copiar:
    /// dentro do mesmo volume o sistema só troca o nome, então ou tudo chega
    /// ou nada se mexe — não existe estado pela metade, com metade do espelho
    /// aqui e metade lá.
    ///
    /// Se a pasta nova já existir, não faz nada: quem manda é ela. Isso cobre
    /// o caso de alguém voltar para uma versão antiga do aplicativo, usá-la um
    /// dia, e depois voltar para esta.
    /// </summary>
    private static void TrazerPastaAntiga(string antiga, string nova)
    {
        try
        {
            if (Directory.Exists(nova) || !Directory.Exists(antiga)) return;
            Directory.Move(antiga, nova);
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("PastaDoAplicativo", ex_);
            // Falhar aqui custa uma entrada de senha e um espelho refeito, não
            // dados: eles estão no servidor. Interromper a abertura do
            // aplicativo por causa disso seria trocar um aborrecimento por um
            // impedimento.
        }
    }
}
