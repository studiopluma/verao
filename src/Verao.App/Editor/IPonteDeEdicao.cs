namespace Verao.App.Editor;

/// <summary>
/// O que o aplicativo precisa do editor de documentos, sem saber que ele mora num navegador embutido.
/// <see cref="PonteDoEditor"/> é a de verdade; os testes usam uma de mentira que guarda os bytes.
/// </summary>
public interface IPonteDeEdicao
{
    /// <summary>O documento aberto foi mexido desde que abriu (ou desde o último salvar).</summary>
    bool Alterado { get; }

    /// <summary>Primeira alteração do documento (para a tela acender o aviso de "não salvo").</summary>
    event Action? FoiAlterado;

    /// <summary>A pessoa pediu para salvar de dentro do editor (Ctrl+S).</summary>
    event Action? PediuSalvar;

    /// <summary>
    /// A pessoa abriu OUTRO arquivo pelo menu Arquivo do próprio editor (traz o nome do arquivo). O documento
    /// na tela já não é o modelo de onde a edição começou.
    /// </summary>
    event Action<string>? AbriuOutroArquivo;

    /// <summary>
    /// Uma cópia automática do documento, mandada pelo editor alguns segundos depois de cada
    /// alteração. Serve para as edições não se perderem se a janela do editor for refeita
    /// (a pessoa trocou de tela no menu e voltou).
    /// </summary>
    event Action<byte[]>? Rascunho;

    Task AbrirAsync(byte[] docx);
    Task<byte[]> SalvarAsync();

    /// <summary>Insere texto no ponto do cursor (ou no lugar da seleção). Como campo, sai realçado.</summary>
    Task InserirAsync(string texto, bool comoCampo);

    /// <summary>O texto selecionado ("" se nada).</summary>
    Task<string> TextoSelecionadoAsync();
}
