using GEA.Data;
using GEA.Data.Servidor;

namespace GEA.App;

/// <summary>
/// O caminho entre "clicou no atalho" e "a janela abriu". Fica separado da
/// App porque tem passo demais para caber num método de inicialização:
/// retomar a sessão, achar o arquivo do escritório certo, baixar o que mudou.
/// </summary>
public sealed class Abertura : IDisposable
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
    /// Prepara o escritório de quem acabou de entrar: cada um tem o seu
    /// arquivo local, para que duas contas na mesma máquina não se misturem.
    /// </summary>
    public async Task PrepararEscritorioAsync()
    {
        if (Sessao.EmpresaId is not { } empresa)
            throw new InvalidOperationException("Não há escritório aberto.");

        var banco = new Banco(Banco.CaminhoDoEspelho(empresa));
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);

        Repositorio = new Repositorio(banco);
        Espelho = new Espelho(banco, Sessao);

        // A primeira carga é a que traz tudo; nas seguintes, o mesmo caminho
        // sobe o que ficou pendente antes de baixar.
        await Espelho.BaixarTudoAsync();

        // Escritório recém-criado e ainda vazio, com um banco de antes do
        // login no disco: é o caso de quem já usava o GEA sozinho. Os gatilhos
        // do espelho anotam tudo que entra, e o envio seguinte leva ao servidor.
        if (Importacao.PodeImportar(banco))
        {
            var resumo = Importacao.Importar(banco);
            if (!resumo.Vazio) Importado = resumo;

            await Espelho.EnviarPendentesAsync();
        }
    }

    /// <summary>
    /// Ao fechar, o que foi feito e ainda não subiu sobe. Se falhar, a fila
    /// continua no arquivo local e vai junto na próxima abertura — por isso
    /// aqui não se levanta erro: fechar o aplicativo nunca pode travar.
    /// </summary>
    public async Task DespedirAsync()
    {
        if (Espelho is null) return;
        try
        {
            await Espelho.EnviarPendentesAsync();
        }
        catch
        {
            // Fica para a próxima abertura.
        }
    }

    public void Dispose() => Sessao.Dispose();
}
