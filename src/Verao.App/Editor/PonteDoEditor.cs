using System.Text.Json;
using Avalonia.Controls;

namespace Verao.App.Editor;

/// <summary>
/// A conversa entre o Verão e a página do editor de documentos (que roda dentro de um
/// <see cref="NativeWebView"/>). Esconde os detalhes: quem usa só pede "abra este .docx", "me dê o
/// arquivo" e "insira este campo aqui".
///
/// A página manda mensagens JSON (<c>carregada</c>, <c>pronto</c>, <c>alterado</c>, <c>salvo</c>,
/// <c>pedidoSalvar</c>, <c>erro</c>); o aplicativo chama funções da página por <c>InvokeScript</c>.
/// Os arquivos viajam como base64.
/// </summary>
public sealed class PonteDoEditor : IPonteDeEdicao
{
    private static readonly TimeSpan EsperaPadrao = TimeSpan.FromSeconds(45);

    private readonly NativeWebView _web;
    private readonly TaskCompletionSource _carregada = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource? _pronto;
    private readonly Dictionary<string, TaskCompletionSource<byte[]>> _salvando = [];

    public PonteDoEditor(NativeWebView web)
    {
        _web = web;
        _web.WebMessageReceived += (_, e) => Tratar(e.Body);
    }

    public bool Alterado { get; private set; }

    public event Action? PediuSalvar;

    public event Action? FoiAlterado;

    public event Action<byte[]>? Rascunho;

    /// <summary>Navega a janela para a página servida por <see cref="ServidorDoEditor"/>.</summary>
    public void Iniciar(Uri endereco) => _web.Navigate(endereco);

    private void Tratar(string? corpo)
    {
        if (string.IsNullOrWhiteSpace(corpo)) return;

        try
        {
            using var json = JsonDocument.Parse(corpo);
            var raiz = json.RootElement;
            var tipo = raiz.TryGetProperty("t", out var t) ? t.GetString() : null;

            switch (tipo)
            {
                case "carregada":
                    _carregada.TrySetResult();
                    break;

                case "pronto":
                    _pronto?.TrySetResult();
                    break;

                case "alterado":
                    Alterado = true;
                    FoiAlterado?.Invoke();
                    break;

                case "pedidoSalvar":
                    PediuSalvar?.Invoke();
                    break;

                case "rascunho":
                    Rascunho?.Invoke(Convert.FromBase64String(raiz.GetProperty("dados").GetString() ?? ""));
                    break;

                case "salvo":
                {
                    var id = raiz.GetProperty("id").GetString() ?? "";
                    if (_salvando.Remove(id, out var espera))
                        espera.TrySetResult(Convert.FromBase64String(raiz.GetProperty("dados").GetString() ?? ""));
                    Alterado = false;
                    break;
                }

                case "erro":
                {
                    var id = raiz.TryGetProperty("id", out var i) ? i.GetString() ?? "" : "";
                    var mensagem = raiz.TryGetProperty("mensagem", out var m) ? m.GetString() ?? "erro" : "erro";
                    if (_salvando.Remove(id, out var espera))
                        espera.TrySetException(new InvalidOperationException(mensagem));
                    else
                        global::Verao.Data.Registro.Aviso("editor", mensagem);
                    break;
                }
            }
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("PonteDoEditor", ex_);
        }
    }

    private static async Task EsperarAsync(Task tarefa, string oQue)
    {
        if (await Task.WhenAny(tarefa, Task.Delay(EsperaPadrao)) != tarefa)
            throw new TimeoutException($"O editor não respondeu a tempo ({oQue}).");
        await tarefa;
    }

    /// <summary>Abre o .docx no editor e espera ele terminar de montar as páginas.</summary>
    public async Task AbrirAsync(byte[] docx)
    {
        await EsperarAsync(_carregada.Task, "carregar a página");

        Alterado = false;
        _pronto = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await _web.InvokeScript($"window.verao.abrir('{Convert.ToBase64String(docx)}')");
        await EsperarAsync(_pronto.Task, "abrir o documento");
    }

    /// <summary>Pede ao editor o arquivo como está agora.</summary>
    public async Task<byte[]> SalvarAsync()
    {
        var id = Guid.NewGuid().ToString("N");
        var espera = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        _salvando[id] = espera;

        await _web.InvokeScript($"window.verao.salvar('{id}')");

        if (await Task.WhenAny(espera.Task, Task.Delay(EsperaPadrao)) != espera.Task)
        {
            _salvando.Remove(id);
            throw new TimeoutException("O editor não devolveu o arquivo a tempo.");
        }
        return await espera.Task;
    }

    /// <summary>Insere texto no ponto do cursor (ou no lugar da seleção). Com <paramref name="comoCampo"/> sai destacado.</summary>
    public async Task InserirAsync(string texto, bool comoCampo)
    {
        // JSON serve de literal de texto seguro para o JavaScript (aspas, barras e acentos).
        var literal = JsonSerializer.Serialize(texto);
        await _web.InvokeScript($"window.verao.inserir({literal}, {(comoCampo ? "true" : "false")})");
    }

    /// <summary>O texto que a pessoa selecionou no editor ("" se nada).</summary>
    public async Task<string> TextoSelecionadoAsync()
    {
        var bruto = await _web.InvokeScript("JSON.stringify(window.verao.selecionado())");
        try { return JsonSerializer.Deserialize<string>(bruto ?? "\"\"") ?? ""; }
        catch { return ""; }
    }
}
