using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.App.Editor;
using Verao.Core.Geracao;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>De onde veio o documento que está no editor.</summary>
public enum OrigemDoDocumento
{
    /// <summary>De um modelo do escritório: "Salvar" grava de volta no modelo.</summary>
    Modelo,

    /// <summary>De um .docx do computador: dá para exportar uma cópia, ou guardar como modelo novo.</summary>
    Arquivo,
}

public sealed record CampoParaInserir(string Chave, string Descricao)
{
    /// <summary>Como a pessoa vê: {{contato.nome}}.</summary>
    public string Marcador => "{{" + Chave + "}}";
}

public sealed record GrupoDeCampos(string Titulo, IReadOnlyList<CampoParaInserir> Campos);

public sealed record PessoaOpcao(string Nome, string Detalhe);

/// <summary>
/// O editor de documentos de dentro do Verão: abre um modelo (ou um .docx do computador), deixa a
/// pessoa editar à vontade, insere CAMPOS no texto e salva.
///
/// Um campo é um comando do editor, em qualquer lugar do texto: dados do cliente do projeto, do
/// escritório, do projeto, da data, de QUALQUER pessoa da equipe, de QUALQUER contato do cadastro, ou um
/// campo digitado na hora. Quem gera o documento (a tela Documentos de sempre) troca cada campo pelo valor.
///
/// A conversa com o navegador embutido é a <see cref="Ponte"/> (<see cref="IPonteDeEdicao"/>), que os testes
/// trocam por uma de mentira. Esta classe não abre janelas: confirmar e escolher onde salvar são ligações
/// que a tela faz.
/// </summary>
public sealed partial class EdicaoDeDocumentoViewModel : ViewModelBase
{
    private readonly Repositorio _repo;

    public EdicaoDeDocumentoViewModel(Repositorio repo, bool administrador)
    {
        _repo = repo;
        EhAdministrador = administrador;
        GruposDeCampos = [.. CatalogoDeCampos.Todos
            .GroupBy(c => c.Grupo)
            .Select(g => new GrupoDeCampos(g.Key, [.. g.Select(c => new CampoParaInserir(c.Chave, c.Descricao))]))];
    }

    public bool EhAdministrador { get; }

    // ----------------------------------------------------------- ligações com a tela

    public Func<string, string, string, Task<bool>>? Confirmar { get; set; }
    public Func<string, Task<string?>>? EscolherOndeSalvar { get; set; }

    /// <summary>A lista de modelos da tela mãe precisa se refazer depois de salvar.</summary>
    public Action<Guid>? AoSalvarModelo { get; set; }

    // --------------------------------------------------------------------- a ponte

    private IPonteDeEdicao? _ponte;

    /// <summary>
    /// A ponte com o editor de verdade. A tela a cria quando o navegador embutido existe; ao receber uma,
    /// o que estava esperando para abrir (ou o rascunho de uma janela anterior) é aberto.
    /// </summary>
    public IPonteDeEdicao? Ponte
    {
        get => _ponte;
        set
        {
            if (_ponte is { } antiga)
            {
                antiga.FoiAlterado -= AoAlterar;
                antiga.Rascunho -= AoReceberRascunho;
                antiga.PediuSalvar -= AoPedirSalvar;
                antiga.AbriuOutroArquivo -= AoAbrirOutroArquivo;
            }

            _ponte = value;

            if (value is null) return;
            value.FoiAlterado += AoAlterar;
            value.Rascunho += AoReceberRascunho;
            value.PediuSalvar += AoPedirSalvar;
            value.AbriuOutroArquivo += AoAbrirOutroArquivo;

            if (Aberta) _ = AbrirNaPonteAsync();
        }
    }

    private void AoAlterar() => NaoSalvo = true;

    /// <summary>Ctrl+S (ou Arquivo > Salvar) de dentro do editor: grava no modelo, se for um modelo; senão orienta.</summary>
    private void AoPedirSalvar()
    {
        if (PodeSalvarNoModelo) _ = SalvarNoModeloAsync();
        else Recado = EhAdministrador
            ? "Para guardar, use “Salvar como modelo” ou “Exportar cópia (.docx)”."
            : "Para guardar, use “Exportar cópia (.docx)”.";
    }

    /// <summary>
    /// A pessoa abriu outro arquivo pelo menu do editor: o que está na tela deixa de ser o modelo. Sem isto,
    /// "Salvar no modelo" gravaria um arquivo estranho em cima do modelo do escritório.
    /// </summary>
    private void AoAbrirOutroArquivo(string nome)
    {
        Origem = OrigemDoDocumento.Arquivo;
        ModeloId = null;
        if (nome.Length > 0)
        {
            NomeDoArquivo = nome;
            Titulo = Path.GetFileNameWithoutExtension(nome);
            NomeDoNovoModelo = Titulo;
        }
        NaoSalvo = false;
        Recado = "Você abriu outro arquivo: ele não é mais o modelo de antes. Use “Salvar como modelo” para guardá-lo.";
    }

    private void AoReceberRascunho(byte[] bytes)
    {
        _rascunho = bytes;
        NaoSalvo = true;
    }

    // --------------------------------------------------------------------- estado

    private byte[]? _original;    // o que foi aberto, ou o último salvo
    private byte[]? _rascunho;    // a última cópia automática (edições ainda não salvas)

    [ObservableProperty] public partial bool Aberta { get; set; }
    [ObservableProperty] public partial string Titulo { get; set; } = "";
    [ObservableProperty] public partial string NomeDoArquivo { get; set; } = "";
    [ObservableProperty] public partial OrigemDoDocumento Origem { get; set; }
    [ObservableProperty] public partial Guid? ModeloId { get; set; }
    [ObservableProperty] public partial bool Ocupado { get; set; }

    /// <summary>Há edições que ainda não foram salvas.</summary>
    [ObservableProperty] public partial bool NaoSalvo { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemRecado))]
    public partial string Recado { get; set; } = "";

    public bool TemRecado => Recado.Length > 0;

    /// <summary>O editor não pôde abrir (por exemplo, falta o WebView2 da Microsoft): a tela mostra o motivo.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemFalhaDoEditor))]
    public partial string FalhaDoEditor { get; set; } = "";

    public bool TemFalhaDoEditor => FalhaDoEditor.Length > 0;

    /// <summary>Só administrador mexe nos modelos do escritório; a cópia no computador é de todos.</summary>
    public bool PodeSalvarNoModelo => EhAdministrador && Origem == OrigemDoDocumento.Modelo && ModeloId is not null;
    public bool PodeSalvarComoModelo => EhAdministrador;

    partial void OnOrigemChanged(OrigemDoDocumento value) => NotificarPermissoes();
    partial void OnModeloIdChanged(Guid? value) => NotificarPermissoes();

    private void NotificarPermissoes()
    {
        OnPropertyChanged(nameof(PodeSalvarNoModelo));
        OnPropertyChanged(nameof(PodeSalvarComoModelo));
    }

    // ------------------------------------------------------------------- abrir

    public async Task AbrirModeloAsync(Guid modeloId, string nome, string nomeArquivo)
    {
        var bytes = _repo.ObterConteudoDoModelo(modeloId);
        if (bytes is null)
        {
            Recado = "Este modelo está sem arquivo. Troque o arquivo dele antes de editar.";
            return;
        }

        await IniciarAsync(bytes, nome, nomeArquivo, OrigemDoDocumento.Modelo, modeloId);
    }

    public async Task AbrirArquivoAsync(string nomeArquivo, byte[] bytes) =>
        await IniciarAsync(bytes, Path.GetFileNameWithoutExtension(nomeArquivo), nomeArquivo, OrigemDoDocumento.Arquivo, null);

    private async Task IniciarAsync(byte[] bytes, string titulo, string nomeArquivo, OrigemDoDocumento origem, Guid? modeloId)
    {
        Recado = "";
        FalhaDoEditor = "";
        _original = bytes;
        _rascunho = null;
        NaoSalvo = false;
        Titulo = titulo;
        NomeDoArquivo = nomeArquivo;
        Origem = origem;
        ModeloId = modeloId;
        NomeDoNovoModelo = titulo;
        CarregarPessoas();

        Aberta = true;
        if (Ponte is not null) await AbrirNaPonteAsync();
    }

    /// <summary>Abre no editor o rascunho (se uma janela anterior deixou) ou o original.</summary>
    private async Task AbrirNaPonteAsync()
    {
        if (Ponte is not { } ponte || (_rascunho ?? _original) is not { } bytes) return;

        var eraRascunho = _rascunho is not null;
        try
        {
            await ponte.AbrirAsync(bytes);
            NaoSalvo = eraRascunho;   // o rascunho tem edições que o original não tem
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("EdicaoDeDocumento", ex_);
            FalhaDoEditor = "Não consegui abrir o editor: " + ex_.Message;
        }
    }

    // ------------------------------------------------------------------ salvar

    /// <summary>"Salvar": grava de volta no modelo do escritório (só administrador, só se veio de um modelo).</summary>
    [RelayCommand]
    private async Task SalvarNoModeloAsync()
    {
        if (!PodeSalvarNoModelo || Ponte is not { } ponte || ModeloId is not { } id) return;
        Recado = "";
        Ocupado = true;
        try
        {
            var bytes = await ponte.SalvarAsync();
            if (!Docx.EhValido(bytes, out var motivo))
            {
                Recado = "O editor devolveu um arquivo que não parece um .docx válido: " + motivo;
                return;
            }

            _repo.SubstituirArquivoDoModelo(id, NomeDoArquivo, bytes);
            Guardou(bytes);
            Recado = "Modelo salvo.";
            AoSalvarModelo?.Invoke(id);
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("EdicaoDeDocumento", ex_);
            Recado = "Não consegui salvar: " + ex_.Message;
        }
        finally { Ocupado = false; }
    }

    [ObservableProperty] public partial string NomeDoNovoModelo { get; set; } = "";

    /// <summary>Guarda o que está no editor como um modelo NOVO (o de origem, se houver, não muda).</summary>
    [RelayCommand]
    private async Task SalvarComoModeloAsync()
    {
        if (!PodeSalvarComoModelo || Ponte is not { } ponte) return;
        Recado = "";

        var nome = NomeDoNovoModelo.Trim();
        if (nome.Length == 0) { Recado = "Dê um nome ao novo modelo."; return; }

        Ocupado = true;
        try
        {
            var bytes = await ponte.SalvarAsync();
            if (!Docx.EhValido(bytes, out var motivo))
            {
                Recado = "O editor devolveu um arquivo que não parece um .docx válido: " + motivo;
                return;
            }

            var arquivo = Path.GetFileNameWithoutExtension(NomeDoArquivo) + ".docx";
            var id = _repo.CriarModeloDeDocumento(nome, CategoriasDeDocumento.Padrao, "", arquivo, bytes);

            Origem = OrigemDoDocumento.Modelo;
            ModeloId = id;
            Titulo = nome;
            Guardou(bytes);
            Recado = $"Salvo como modelo novo: {nome}.";
            AoSalvarModelo?.Invoke(id);
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("EdicaoDeDocumento", ex_);
            Recado = "Não consegui salvar: " + ex_.Message;
        }
        finally { Ocupado = false; }
    }

    /// <summary>Grava uma cópia do que está no editor num arquivo .docx do computador (qualquer pessoa pode).</summary>
    [RelayCommand]
    private async Task ExportarCopiaAsync()
    {
        if (Ponte is not { } ponte || EscolherOndeSalvar is null) return;
        Recado = "";
        Ocupado = true;
        try
        {
            var bytes = await ponte.SalvarAsync();
            var destino = await EscolherOndeSalvar(Path.GetFileNameWithoutExtension(NomeDoArquivo) + " (editado).docx");
            if (destino is null) return;

            File.WriteAllBytes(destino, bytes);
            Recado = $"Cópia salva em {destino}.";
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("EdicaoDeDocumento", ex_);
            Recado = "Não consegui salvar a cópia: " + ex_.Message;
        }
        finally { Ocupado = false; }
    }

    private void Guardou(byte[] bytes)
    {
        _original = bytes;
        _rascunho = null;
        NaoSalvo = false;
    }

    // ------------------------------------------------------------------ fechar

    /// <summary>Volta para a lista. Se há edições sem salvar, pergunta antes: nada se perde por engano.</summary>
    [RelayCommand]
    private async Task FecharAsync()
    {
        if (NaoSalvo && Confirmar is not null
            && !await Confirmar("Descartar as alterações?", "Este documento tem alterações que não foram salvas. Se fechar agora, elas serão perdidas.", "Descartar"))
            return;

        Aberta = false;
        _original = null;
        _rascunho = null;
        NaoSalvo = false;
        Recado = "";
        FalhaDoEditor = "";
        ModeloId = null;
    }

    // ------------------------------------------------------------------- campos

    /// <summary>Os campos que não dependem de quem: cliente do projeto, escritório, projeto, data, quem gera.</summary>
    public IReadOnlyList<GrupoDeCampos> GruposDeCampos { get; }

    public ObservableCollection<PessoaOpcao> Equipe { get; } = [];
    public ObservableCollection<PessoaOpcao> Contatos { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CamposDaPessoa), nameof(TemPessoaEscolhida))]
    public partial PessoaOpcao? PessoaEscolhida { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CamposDoContato), nameof(TemContatoEscolhido))]
    public partial PessoaOpcao? ContatoEscolhido { get; set; }

    public bool TemPessoaEscolhida => PessoaEscolhida is not null;
    public bool TemContatoEscolhido => ContatoEscolhido is not null;

    /// <summary>Os campos da pessoa da equipe escolhida: o nome dela fica dentro de cada campo.</summary>
    public IReadOnlyList<CampoParaInserir> CamposDaPessoa => PessoaEscolhida is null ? [] :
        [.. CatalogoDeCampos.CamposDaEquipe.Select(c =>
            new CampoParaInserir(CatalogoDeCampos.ChaveDaEquipe(PessoaEscolhida.Nome, c.Campo), c.Descricao))];

    public IReadOnlyList<CampoParaInserir> CamposDoContato => ContatoEscolhido is null ? [] :
        [.. CatalogoDeCampos.CamposDeContato.Select(c =>
            new CampoParaInserir(CatalogoDeCampos.ChaveDeContato(ContatoEscolhido.Nome, c.Campo), c.Descricao))];

    private void CarregarPessoas()
    {
        Equipe.Clear();
        foreach (var m in _repo.ListarMembros().Where(m => !string.IsNullOrWhiteSpace(m.Nome)).OrderBy(m => m.Nome, StringComparer.CurrentCultureIgnoreCase))
            Equipe.Add(new PessoaOpcao(m.Nome.Trim(), m.Cargo));

        Contatos.Clear();
        foreach (var c in _repo.ListarContatos().Where(c => !string.IsNullOrWhiteSpace(c.Nome)).OrderBy(c => c.Nome, StringComparer.CurrentCultureIgnoreCase))
            Contatos.Add(new PessoaOpcao(c.Nome.Trim(), c.Cidade));

        PessoaEscolhida = null;
        ContatoEscolhido = null;
    }

    /// <summary>Insere um campo ({{chave}}) no ponto do cursor, realçado.</summary>
    [RelayCommand]
    private async Task InserirCampoAsync(CampoParaInserir? campo)
    {
        if (campo is null || Ponte is not { } ponte) return;
        Recado = "";
        try { await ponte.InserirAsync(campo.Marcador, comoCampo: true); }
        catch (Exception ex_) { global::Verao.Data.Registro.Erro("EdicaoDeDocumento", ex_); Recado = "Não consegui inserir o campo: " + ex_.Message; }
    }

    [ObservableProperty] public partial string NovoCampoRotulo { get; set; } = "";

    /// <summary>
    /// Um campo digitado na hora: o nome vira a pergunta que o Verão faz ao gerar o documento
    /// ("Valor total do contrato"). Chaves e barras são tiradas: quebrariam o marcador.
    /// </summary>
    [RelayCommand]
    private async Task InserirCampoDigitadoAsync()
    {
        var rotulo = LimparRotulo(NovoCampoRotulo);
        if (rotulo.Length == 0) { Recado = "Escreva o nome do campo (por exemplo, Valor total do contrato)."; return; }
        if (Ponte is not { } ponte) return;

        Recado = "";
        await ponte.InserirAsync("{{" + rotulo + "}}", comoCampo: true);
        NovoCampoRotulo = "";
    }

    /// <summary>
    /// Transforma o texto selecionado num campo digitável: o texto selecionado vira o nome do campo.
    /// Útil para os modelos antigos, em que o espaço a preencher já está escrito (por exemplo, "[Nome]").
    /// </summary>
    [RelayCommand]
    private async Task TransformarSelecaoEmCampoAsync()
    {
        if (Ponte is not { } ponte) return;

        var selecionado = LimparRotulo(await ponte.TextoSelecionadoAsync());
        if (selecionado.Length == 0) { Recado = "Selecione um texto no documento para transformar em campo."; return; }
        if (selecionado.Length > 80) { Recado = "A seleção é longa demais para virar o nome de um campo (máximo 80 letras)."; return; }

        Recado = "";
        await ponte.InserirAsync("{{" + selecionado + "}}", comoCampo: true);
    }

    /// <summary>Tira o que quebraria um marcador {{...}} e o espaço sobrando; colchetes de modelo antigo saem junto.</summary>
    internal static string LimparRotulo(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "";
        var limpo = new string([.. texto.Where(c => c is not ('{' or '}' or '|' or '[' or ']' or '\r' or '\n' or '\t'))]);
        return string.Join(' ', limpo.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
