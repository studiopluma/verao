using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Geracao;
using Verao.Core.Modelos;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>Um arquivo que a pessoa escolheu no disco.</summary>
public sealed record ArquivoEscolhido(string Nome, byte[] Bytes);

/// <summary>Um modelo na lista da esquerda.</summary>
public sealed partial class ModeloDocumentoItem : ObservableObject
{
    public ModeloDocumentoItem(DocumentoModelo m)
    {
        Id = m.Id;
        Nome = m.Nome;
        Categoria = m.Categoria;
        Descricao = m.Descricao;
        NomeArquivo = m.NomeArquivo;
        TamanhoTexto = m.TamanhoEmBytes >= 1024 * 1024
            ? $"{m.TamanhoEmBytes / 1024.0 / 1024.0:0.0} MB"
            : $"{Math.Max(1, m.TamanhoEmBytes / 1024)} KB";
    }

    public Guid Id { get; }
    public string Nome { get; }
    public string Categoria { get; }
    public string Descricao { get; }
    public string NomeArquivo { get; }
    public string TamanhoTexto { get; }
    public bool TemDescricao => Descricao.Length > 0;

    [ObservableProperty] public partial bool Selecionado { get; set; }
}

/// <summary>Um campo que o aplicativo preenche sozinho, com o valor que vai entrar.</summary>
public sealed record CampoAutomatico(string Descricao, string Marcador, string Valor)
{
    public bool SemDado => string.IsNullOrWhiteSpace(Valor);
    public string ValorExibido => SemDado ? "sem dado" : Valor;
}

/// <summary>Um campo que a pessoa digita na hora de gerar.</summary>
public sealed partial class CampoManualItem : ObservableObject
{
    public CampoManualItem(string chave, string rotulo, bool temExtenso)
    {
        Chave = chave;
        Rotulo = rotulo;
        Dica = temExtenso ? "Digite só o número (ex.: 1.500,00). O valor por extenso sai sozinho." : "";
    }

    public string Chave { get; }
    public string Rotulo { get; }
    public string Dica { get; }
    public bool TemDica => Dica.Length > 0;

    [ObservableProperty] public partial string Valor { get; set; } = "";
}

/// <summary>Uma linha do histórico.</summary>
public sealed record DocumentoGeradoItem(
    Guid Id, string NomeArquivo, string ModeloNome, string QuandoTexto, string ProjetoNome, string? Caminho)
{
    public bool PodeAbrir => Caminho is not null;
}

/// <summary>Um campo do catálogo, para a pessoa copiar o marcador e colar no Word.</summary>
public sealed record CampoDoCatalogoItem(string Grupo, string Marcador, string Descricao);

/// <summary>
/// A tela de Documentos: a biblioteca de modelos .docx do escritório e a
/// geração de um documento a partir de um deles.
///
/// O administrador cuida dos modelos (importar, trocar o arquivo, apagar); todo
/// mundo gera. Gerar é: escolher o modelo, o projeto (e daí o cliente), digitar
/// o que o aplicativo não sabe, e receber um .docx na pasta do projeto — sem
/// nunca sobrescrever um arquivo que já exista.
///
/// Esta classe não abre janelas nem sabe de caixas de arquivo: quem fala com o
/// sistema (escolher arquivo, onde salvar, confirmar, copiar) são os delegates
/// que a tela liga, e que os testes trocam por respostas prontas.
/// </summary>
public partial class DocumentosViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly Sessao? _sessao;
    private readonly Guid _usuarioId;
    private readonly Guid? _empresaId;

    public bool EhAdministrador { get; }

    /// <summary>O editor de documentos de dentro do Verão (abre um modelo ou um .docx do computador).</summary>
    public EdicaoDeDocumentoViewModel Edicao { get; }

    // ----------------------------------------------------------- ligações com a tela

    public Func<Task<ArquivoEscolhido?>>? EscolherDocx { get; set; }
    public Func<string, Task<string?>>? EscolherOndeSalvar { get; set; }
    public Func<string, string, string, Task<bool>>? Confirmar { get; set; }
    public Func<string, Task>? CopiarTexto { get; set; }

    /// <summary>Abre um arquivo ou pasta com o programa padrão do sistema. Trocável nos testes.</summary>
    public Action<string> AbrirNoSistema { get; set; } = caminho =>
    {
        try { Process.Start(new ProcessStartInfo(caminho) { UseShellExecute = true }); }
        catch (Exception ex) { Registro.Erro("Documentos: abrir arquivo", ex); }
    };

    /// <summary>Os dados do escritório (nome, cnpj, endereço...). Vêm do servidor; trocável nos testes.</summary>
    public IReadOnlyDictionary<string, string> DadosDoEscritorio { get; set; } = new Dictionary<string, string>();

    // ------------------------------------------------------------------ estado

    public ObservableCollection<ModeloDocumentoItem> Modelos { get; } = [];
    public ObservableCollection<OpcaoTempo> Projetos { get; } = [];
    public ObservableCollection<OpcaoTempo> Contatos { get; } = [];
    public ObservableCollection<CampoManualItem> CamposManuais { get; } = [];
    public ObservableCollection<DocumentoGeradoItem> Gerados { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResumoDosAutomaticos), nameof(TemAutomaticoSemDado), nameof(ResumoSemDado))]
    public partial IReadOnlyList<CampoAutomatico> CamposAutomaticos { get; set; } = [];

    /// <summary>
    /// A lista do que o Verão preenche sozinho é longa e é CONFERÊNCIA, não ação: fica recolhida (o botão de gerar tem de estar
    /// à vista), com um resumo e o aviso de quantos ficaram sem dado. Gerar com campo sem dado ainda pergunta antes.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoDosAutomaticos))]
    public partial bool AutomaticosAbertos { get; set; }

    public string TextoDosAutomaticos => AutomaticosAbertos ? "Esconder" : "Conferir";

    public string ResumoDosAutomaticos => CamposAutomaticos.Count == 1 ? "1 campo" : $"{CamposAutomaticos.Count} campos";
    public bool TemAutomaticoSemDado => CamposAutomaticos.Any(c => c.SemDado);
    public string ResumoSemDado
    {
        get
        {
            var n = CamposAutomaticos.Count(c => c.SemDado);
            return n == 1 ? "1 sem dado: vai em branco" : $"{n} sem dado: vão em branco";
        }
    }

    [RelayCommand]
    private void AlternarAutomaticos() => AutomaticosAbertos = !AutomaticosAbertos;

    public IReadOnlyList<CampoDoCatalogoItem> Catalogo { get; } =
        [.. CatalogoDeCampos.Todos.Select(c => new CampoDoCatalogoItem(c.Grupo, "{{" + c.Chave + "}}", c.Descricao))];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemModelo), nameof(PodeGerar))]
    public partial ModeloDocumentoItem? ModeloEscolhido { get; set; }

    public bool TemModelo => ModeloEscolhido is not null;
    public bool TemModelos => Modelos.Count > 0;
    public bool SemModelos => Modelos.Count == 0;

    /// <summary>
    /// Sem modelo nenhum (e sem o formulário de importar aberto), a tela é UM convite grande com o caminho em destaque, e não
    /// uma grade de painéis vazios. Com modelos, ou com o formulário aberto, volta a grade dos passos.
    /// </summary>
    public bool MostrarConvite => SemModelos && !FormularioAberto;
    public bool MostrarGrade => !MostrarConvite;

    /// <summary>"Modelos de exemplo" no alto só quando já há modelos: sem nenhum, o botão grande do convite é o caminho.</summary>
    public bool MostrarExemplosNoCabecalho => EhAdministrador && TemModelos;

    /// <summary>
    /// O catálogo de campos é referência de quem ESCREVE modelos (administrador), não de quem gera documentos: fica recolhido,
    /// para não disputar a atenção com o que a pessoa veio fazer.
    /// </summary>
    public bool PodeVerCatalogo => EhAdministrador;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoDoCatalogo))]
    public partial bool CatalogoAberto { get; set; }

    public string TextoDoCatalogo => CatalogoAberto ? "Esconder os campos" : "Ver os campos";

    [RelayCommand]
    private void AlternarCatalogo() => CatalogoAberto = !CatalogoAberto;

    [ObservableProperty] public partial OpcaoTempo? ProjetoEscolhido { get; set; }
    [ObservableProperty] public partial OpcaoTempo? ContatoEscolhido { get; set; }

    /// <summary>Quer dizer: o modelo foi lido e está sem campo nenhum (vale gerar, mas é estranho).</summary>
    [ObservableProperty] public partial bool ModeloSemCampos { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemRecado))]
    public partial string Recado { get; set; } = "";

    public bool TemRecado => Recado.Length > 0;

    /// <summary>O último arquivo gerado nesta sessão, para o botão "Abrir".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemUltimoArquivo))]
    public partial string UltimoArquivo { get; set; } = "";

    public bool TemUltimoArquivo => UltimoArquivo.Length > 0;

    [ObservableProperty] public partial bool Ocupado { get; set; }

    public bool PodeGerar => ModeloEscolhido is not null && !Ocupado;

    partial void OnOcupadoChanged(bool value) => OnPropertyChanged(nameof(PodeGerar));

    // -------------------------------------------------------- formulário de modelo

    public IReadOnlyList<string> Categorias => CategoriasDeDocumento.Todas;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrarConvite), nameof(MostrarGrade))]
    public partial bool FormularioAberto { get; set; }
    [ObservableProperty] public partial string TituloDoFormulario { get; set; } = "";
    [ObservableProperty] public partial string NomeDoForm { get; set; } = "";
    [ObservableProperty] public partial string CategoriaDoForm { get; set; } = CategoriasDeDocumento.Padrao;
    [ObservableProperty] public partial string DescricaoDoForm { get; set; } = "";
    [ObservableProperty] public partial string ArquivoDoForm { get; set; } = "";

    private ArquivoEscolhido? _arquivoDoForm;
    private Guid? _modeloEmEdicao;

    // ------------------------------------------------------------------- criação

    public DocumentosViewModel(Repositorio repo, Sessao? sessao = null, bool? administrador = null)
    {
        _repo = repo;
        _sessao = sessao;
        _usuarioId = sessao?.Usuario?.Id ?? Guid.Empty;
        _empresaId = sessao?.EmpresaId;
        EhAdministrador = administrador ?? sessao?.EhAdministrador ?? false;

        Edicao = new EdicaoDeDocumentoViewModel(repo, EhAdministrador)
        {
            // As caixas de pergunta e de "onde salvar" são as mesmas da tela: a tela as liga uma vez só.
            Confirmar = (titulo, mensagem, confirmar) => Confirmar?.Invoke(titulo, mensagem, confirmar) ?? Task.FromResult(true),
            EscolherOndeSalvar = nome => EscolherOndeSalvar?.Invoke(nome) ?? Task.FromResult<string?>(null),
            AoSalvarModelo = id =>
            {
                Carregar();
                Escolher(Modelos.FirstOrDefault(m => m.Id == id));
            },
        };

        Carregar();
        _ = CarregarDadosDoEscritorioAsync();
    }

    // ------------------------------------------------------------ editor de documentos

    /// <summary>Abre o modelo escolhido no editor (só administrador: mexer num modelo vale para o escritório todo).</summary>
    [RelayCommand]
    private async Task EditarNoVeraoAsync()
    {
        if (!EhAdministrador || ModeloEscolhido is not { } m) return;
        Recado = "";
        await Edicao.AbrirModeloAsync(m.Id, m.Nome, m.NomeArquivo);
    }

    /// <summary>
    /// Abre um .docx qualquer do computador no editor. Vale para todos: dá para editar o que quiser e
    /// exportar uma cópia; só o administrador pode guardar o resultado como modelo do escritório.
    /// </summary>
    [RelayCommand]
    private async Task AbrirArquivoParaEditarAsync()
    {
        if (EscolherDocx is null) return;
        Recado = "";

        var arquivo = await EscolherDocx();
        if (arquivo is null || !ValidarArquivo(arquivo)) return;

        await Edicao.AbrirArquivoAsync(arquivo.Nome, arquivo.Bytes);
    }

    /// <summary>
    /// Os dados do escritório moram no servidor (a tabela empresa não é espelhada).
    /// Busca uma vez em segundo plano; até chegar, o que depende deles aparece
    /// "sem dado". Falhar não é grave: gerar sem eles é possível, e a tela avisa.
    /// </summary>
    private async Task CarregarDadosDoEscritorioAsync()
    {
        if (_sessao is null) return;

        try
        {
            DadosDoEscritorio = await _sessao.LerDadosDoEscritorioAsync();
            Avalonia.Threading.Dispatcher.UIThread.Post(AtualizarPrevia);
        }
        catch (Exception ex)
        {
            Registro.Erro("Documentos: dados do escritório", ex);
        }
    }

    /// <summary>Leitura pura, como todo carregamento de tela.</summary>
    public void Carregar()
    {
        var modeloAntes = ModeloEscolhido?.Id;
        var projetoAntes = ProjetoEscolhido?.Id;
        var contatoAntes = ContatoEscolhido?.Id;

        Modelos.Clear();
        foreach (var m in _repo.ListarModelosDeDocumento())
            Modelos.Add(new ModeloDocumentoItem(m));
        OnPropertyChanged(nameof(TemModelos));
        OnPropertyChanged(nameof(SemModelos));
        OnPropertyChanged(nameof(MostrarConvite));
        OnPropertyChanged(nameof(MostrarGrade));
        OnPropertyChanged(nameof(MostrarExemplosNoCabecalho));

        _montando = true;
        try
        {
            Projetos.Clear();
            Projetos.Add(new OpcaoTempo(null, "Sem projeto"));
            foreach (var p in _repo.ListarProjetos())
                Projetos.Add(new OpcaoTempo(p.Id, p.Codigo.Length > 0 ? $"{p.Codigo} · {p.Nome}" : p.Nome));

            Contatos.Clear();
            Contatos.Add(new OpcaoTempo(null, "Sem cliente"));
            foreach (var c in _repo.ListarContatos())
                Contatos.Add(new OpcaoTempo(c.Id, c.Nome));

            ProjetoEscolhido = Projetos.FirstOrDefault(o => o.Id == projetoAntes) ?? Projetos[0];
            ContatoEscolhido = Contatos.FirstOrDefault(o => o.Id == contatoAntes) ?? Contatos[0];

            var escolhido = Modelos.FirstOrDefault(m => m.Id == modeloAntes);
            ModeloEscolhido = escolhido;
            if (escolhido is not null) escolhido.Selecionado = true;
        }
        finally
        {
            _montando = false;
        }

        LerCamposDoModelo();
        CarregarHistorico();
    }

    private bool _montando;

    /// <summary>
    /// Chega aqui vindo da aba Documentos de um projeto: o modelo e o projeto já escolhidos, e com o
    /// projeto o cliente dele, de modo que só resta conferir os campos e gerar.
    /// </summary>
    public void Preparar(Guid modeloId, Guid projetoId)
    {
        Carregar();

        // Zera o cliente de antes: um projeto SEM cliente não pode herdar o da vez anterior.
        ContatoEscolhido = Contatos[0];

        // O projeto primeiro: escolher o projeto escolhe o cliente (OnProjetoEscolhidoChanged).
        ProjetoEscolhido = Projetos.FirstOrDefault(o => o.Id == projetoId) ?? Projetos[0];

        var modelo = Modelos.FirstOrDefault(m => m.Id == modeloId);
        Escolher(modelo);
        AtualizarPrevia();
    }

    // ---------------------------------------------------------------- seleção

    [RelayCommand]
    private void Escolher(ModeloDocumentoItem? item)
    {
        foreach (var m in Modelos) m.Selecionado = ReferenceEquals(m, item);
        ModeloEscolhido = item;
        Recado = "";
        UltimoArquivo = "";
        LerCamposDoModelo();
    }

    partial void OnProjetoEscolhidoChanged(OpcaoTempo? value)
    {
        if (_montando) return;

        // Escolher o projeto escolhe o cliente dele — o caso de todo dia. A
        // pessoa ainda pode trocar o cliente depois.
        if (value?.Id is { } id && _repo.ObterProjeto(id) is { ContatoId: { } contatoId })
            ContatoEscolhido = Contatos.FirstOrDefault(c => c.Id == contatoId) ?? Contatos[0];

        AtualizarPrevia();
        CarregarHistorico();
    }

    partial void OnContatoEscolhidoChanged(OpcaoTempo? value)
    {
        if (_montando) return;
        AtualizarPrevia();
    }

    // ----------------------------------------------------------- campos do modelo

    private List<CampoDoModelo> _camposDoModelo = [];

    /// <summary>Lê o .docx escolhido e separa o que o aplicativo sabe preencher do que a pessoa vai digitar.</summary>
    private void LerCamposDoModelo()
    {
        var digitadosAntes = CamposManuais.ToDictionary(c => c.Chave, c => c.Valor);

        CamposManuais.Clear();
        _camposDoModelo = [];
        ModeloSemCampos = false;

        if (ModeloEscolhido is { } m && _repo.ObterConteudoDoModelo(m.Id) is { } bytes)
        {
            try
            {
                _camposDoModelo = Docx.Campos(bytes);
            }
            catch (Exception ex)
            {
                Registro.Erro("Documentos: ler campos do modelo", ex);
                Recado = "Não consegui ler este modelo. Troque o arquivo por outro .docx.";
            }

            ModeloSemCampos = _camposDoModelo.Count == 0;

            var chavesComExtenso = _camposDoModelo
                .Where(c => c.Chave.EndsWith(".extenso", StringComparison.Ordinal))
                .Select(c => c.Chave[..^".extenso".Length]).ToHashSet();

            foreach (var c in Gerador.CamposManuais(_camposDoModelo))
                CamposManuais.Add(new CampoManualItem(c.Chave, Maiuscula(c.Rotulo), chavesComExtenso.Contains(c.Chave))
                {
                    Valor = digitadosAntes.GetValueOrDefault(c.Chave, "")
                });
        }

        AtualizarPrevia();
    }

    private static string Maiuscula(string t) => t.Length == 0 ? t : char.ToUpperInvariant(t[0]) + t[1..];

    private ContextoDoDocumento MontarContexto()
    {
        var projeto = ProjetoEscolhido?.Id is { } pid ? _repo.ObterProjeto(pid) : null;
        var contato = ContatoEscolhido?.Id is { } cid ? _repo.ListarContatos().FirstOrDefault(c => c.Id == cid) : null;

        var tipo = projeto?.TipoProjetoId is { } tid
            ? _repo.ListarTiposDeProjeto(incluirInativos: true).FirstOrDefault(t => t.Id == tid)?.Nome ?? ""
            : "";

        return new ContextoDoDocumento
        {
            Escritorio = DadosDoEscritorio,
            Contato = contato,
            Projeto = projeto,
            Equipe = _repo.ListarMembros(),
            Contatos = _repo.ListarContatos(),
            TipoDoProjeto = tipo,
            GeradoPor = _sessao?.NomeUsuario ?? _repo.LerConfig("usuario.nome", ""),
            Hoje = DateTime.Today
        };
    }

    /// <summary>Mostra, antes de gerar, o que vai entrar em cada campo conhecido — e o que ficará em branco.</summary>
    private void AtualizarPrevia()
    {
        if (_camposDoModelo.Count == 0)
        {
            CamposAutomaticos = [];
            return;
        }

        var valores = CatalogoDeCampos.Resolver(MontarContexto());
        var descricoes = CatalogoDeCampos.Todos.ToDictionary(c => c.Chave, c => c.Descricao);

        CamposAutomaticos = [.. _camposDoModelo
            .Where(c => c.Conhecido)
            .Select(c => new CampoAutomatico(descricoes.GetValueOrDefault(c.Chave, c.Rotulo), "{{" + c.Chave + "}}", valores.GetValueOrDefault(c.Chave, "")))];
    }

    // ---------------------------------------------------------------- histórico

    private void CarregarHistorico()
    {
        Gerados.Clear();

        var projetos = _repo.ListarProjetos(incluirArquivados: true).ToDictionary(p => p.Id);
        var raiz = _empresaId is { } e ? ArquivosViewModel.LerRaizLocal(e) : null;

        foreach (var g in _repo.ListarDocumentosGerados(ProjetoEscolhido?.Id, limite: 60))
        {
            var projeto = g.ProjetoId is { } pid && projetos.TryGetValue(pid, out var p) ? p : null;

            string? caminho = null;
            if (projeto is not null && raiz is not null)
            {
                var candidato = Path.Combine(raiz, PastaDoProjeto(projeto), g.NomeArquivo);
                if (File.Exists(candidato)) caminho = candidato;
            }

            Gerados.Add(new DocumentoGeradoItem(
                g.Id, g.NomeArquivo, g.ModeloNome, g.GeradoEm.ToString("dd/MM/yyyy HH:mm"),
                projeto is null ? "" : projeto.Nome, caminho));
        }
    }

    private static string PastaDoProjeto(Projeto p) =>
        string.IsNullOrWhiteSpace(p.PastaDriveId) ? p.Nome : p.PastaDriveId!;

    // ------------------------------------------------------------- gerar documento

    [RelayCommand]
    private async Task GerarAsync()
    {
        Recado = "";
        UltimoArquivo = "";
        if (ModeloEscolhido is not { } modelo) return;

        Ocupado = true;
        try
        {
            var bytes = _repo.ObterConteudoDoModelo(modelo.Id);
            if (bytes is null)
            {
                Recado = "Este modelo está sem arquivo. Peça a um administrador para trocar o arquivo dele.";
                return;
            }

            // O que ficaria em branco: pergunta antes, porque um contrato com o
            // CPF do cliente vazio não deve sair por distração.
            var contexto = MontarContexto();
            var conhecidos = CatalogoDeCampos.Resolver(contexto);
            var semDado = Gerador.ConhecidosSemDado(_camposDoModelo, conhecidos);
            var manuaisVazios = CamposManuais.Where(c => string.IsNullOrWhiteSpace(c.Valor)).ToList();

            if (semDado.Count > 0 || manuaisVazios.Count > 0)
            {
                // Pelo nome que a pessoa entende ("Tipo do projeto"), e não pela chave do campo.
                var descricoes = CatalogoDeCampos.Todos.ToDictionary(c => c.Chave, c => c.Descricao);
                var itens = semDado.Select(c => descricoes.GetValueOrDefault(c.Chave, c.Rotulo))
                                   .Concat(manuaisVazios.Select(c => c.Rotulo)).Take(8).ToList();
                var mais = semDado.Count + manuaisVazios.Count - itens.Count;
                var texto = "Estes campos estão sem dado e ficarão em branco (ou como {{campo}}) no documento:\n\n• "
                            + string.Join("\n• ", itens) + (mais > 0 ? $"\n• … e mais {mais}" : "")
                            + "\n\nGerar mesmo assim?";

                if (Confirmar is not null && !await Confirmar("Há campos sem dado", texto, "Gerar mesmo assim"))
                    return;
            }

            var digitados = CamposManuais
                .Where(c => !string.IsNullOrWhiteSpace(c.Valor))
                .ToDictionary(c => c.Chave, c => c.Valor.Trim());

            var pronto = Docx.Preencher(bytes, Gerador.Montar(conhecidos, digitados));

            var cliente = conhecidos.GetValueOrDefault("contato.nome");
            var nomeArquivo = Gerador.NomeDoArquivo(modelo.Nome, cliente, DateTime.Now);

            var destino = ResolverDestino(contexto.Projeto, nomeArquivo);
            if (destino is null)
            {
                // Sem pasta de projeto para guardar: a pessoa escolhe onde.
                if (EscolherOndeSalvar is null) { Recado = "Escolha uma pasta de projetos em Arquivos para salvar os documentos."; return; }
                destino = await EscolherOndeSalvar(nomeArquivo);
                if (destino is null) return;   // cancelou
            }

            File.WriteAllBytes(destino, pronto);

            _repo.RegistrarDocumentoGerado(new DocumentoGerado
            {
                ModeloId = modelo.Id,
                ModeloNome = modelo.Nome,
                ProjetoId = ProjetoEscolhido?.Id,
                ContatoId = ContatoEscolhido?.Id,
                NomeArquivo = Path.GetFileName(destino),
                GeradoPor = _usuarioId == Guid.Empty ? null : _usuarioId,
                GeradoEm = DateTime.Now
            });

            UltimoArquivo = destino;
            Recado = $"Documento gerado: {Path.GetFileName(destino)}";
            CarregarHistorico();
        }
        catch (Exception ex)
        {
            Registro.Erro("Documentos: gerar", ex);
            Recado = "Não consegui gerar o documento: " + ex.Message;
        }
        finally
        {
            Ocupado = false;
        }
    }

    /// <summary>
    /// A pasta do projeto, dentro da pasta de projetos escolhida em Arquivos. O
    /// arquivo NUNCA sobrescreve outro: se o nome já existe, vira "nome (2)".
    /// Nulo quando não há onde guardar (sem projeto, ou sem pasta de projetos).
    /// </summary>
    private string? ResolverDestino(Projeto? projeto, string nomeArquivo)
    {
        if (projeto is null || _empresaId is not { } empresa) return null;
        if (ArquivosViewModel.LerRaizLocal(empresa) is not { } raiz) return null;

        var pasta = Path.Combine(raiz, PastaDoProjeto(projeto));
        Directory.CreateDirectory(pasta);
        return CaminhoLivre(pasta, nomeArquivo);
    }

    /// <summary>"Contrato.docx", se já existe "Contrato (2).docx", depois "Contrato (3).docx"...</summary>
    public static string CaminhoLivre(string pasta, string nomeArquivo)
    {
        var caminho = Path.Combine(pasta, nomeArquivo);
        if (!File.Exists(caminho)) return caminho;

        var nome = Path.GetFileNameWithoutExtension(nomeArquivo);
        var extensao = Path.GetExtension(nomeArquivo);
        for (var i = 2; ; i++)
        {
            caminho = Path.Combine(pasta, $"{nome} ({i}){extensao}");
            if (!File.Exists(caminho)) return caminho;
        }
    }

    [RelayCommand]
    private void AbrirUltimo()
    {
        if (TemUltimoArquivo) AbrirNoSistema(UltimoArquivo);
    }

    [RelayCommand]
    private void AbrirPastaDoUltimo()
    {
        if (TemUltimoArquivo && Path.GetDirectoryName(UltimoArquivo) is { } pasta) AbrirNoSistema(pasta);
    }

    [RelayCommand]
    private void AbrirGerado(DocumentoGeradoItem? item)
    {
        if (item?.Caminho is { } caminho) AbrirNoSistema(caminho);
    }

    [RelayCommand]
    private async Task CopiarCampoAsync(CampoDoCatalogoItem? campo)
    {
        if (campo is null || CopiarTexto is null) return;
        await CopiarTexto(campo.Marcador);
        Recado = $"Copiado: {campo.Marcador}. Cole no Word, no lugar onde o dado deve entrar.";
    }

    // ----------------------------------------------------- administrar os modelos

    /// <summary>Escolhe um .docx e abre o formulário para dar nome, categoria e descrição a ele.</summary>
    [RelayCommand]
    private async Task ImportarAsync()
    {
        if (!EhAdministrador || EscolherDocx is null) return;
        Recado = "";

        var arquivo = await EscolherDocx();
        if (arquivo is null) return;

        if (!ValidarArquivo(arquivo)) return;

        _arquivoDoForm = arquivo;
        _modeloEmEdicao = null;
        TituloDoFormulario = "NOVO MODELO";
        NomeDoForm = Path.GetFileNameWithoutExtension(arquivo.Nome);
        CategoriaDoForm = CategoriasDeDocumento.Padrao;
        DescricaoDoForm = "";
        ArquivoDoForm = arquivo.Nome;
        FormularioAberto = true;
    }

    [RelayCommand]
    private void EditarDados()
    {
        if (!EhAdministrador || ModeloEscolhido is not { } m) return;

        _arquivoDoForm = null;
        _modeloEmEdicao = m.Id;
        TituloDoFormulario = "DADOS DO MODELO";
        NomeDoForm = m.Nome;
        CategoriaDoForm = m.Categoria;
        DescricaoDoForm = m.Descricao;
        ArquivoDoForm = m.NomeArquivo;
        Recado = "";
        FormularioAberto = true;
    }

    [RelayCommand]
    private void CancelarFormulario()
    {
        FormularioAberto = false;
        _arquivoDoForm = null;
        _modeloEmEdicao = null;
    }

    [RelayCommand]
    private void SalvarFormulario()
    {
        if (!EhAdministrador) return;

        if (string.IsNullOrWhiteSpace(NomeDoForm))
        {
            Recado = "Dê um nome ao modelo.";
            return;
        }

        Guid id;
        if (_modeloEmEdicao is { } existente)
        {
            _repo.SalvarDadosDoModelo(existente, NomeDoForm, CategoriaDoForm, DescricaoDoForm);
            id = existente;
        }
        else if (_arquivoDoForm is { } arquivo)
        {
            id = _repo.CriarModeloDeDocumento(NomeDoForm, CategoriaDoForm, DescricaoDoForm, arquivo.Nome, arquivo.Bytes);
        }
        else return;

        FormularioAberto = false;
        _arquivoDoForm = null;
        _modeloEmEdicao = null;
        Recado = "Modelo salvo.";

        Carregar();
        Escolher(Modelos.FirstOrDefault(m => m.Id == id));
        Recado = "Modelo salvo.";
    }

    /// <summary>Troca o arquivo do modelo escolhido, mantendo nome, categoria e descrição. Os documentos já gerados não mudam.</summary>
    [RelayCommand]
    private async Task SubstituirArquivoAsync()
    {
        if (!EhAdministrador || EscolherDocx is null || ModeloEscolhido is not { } m) return;
        Recado = "";

        var arquivo = await EscolherDocx();
        if (arquivo is null || !ValidarArquivo(arquivo)) return;

        _repo.SubstituirArquivoDoModelo(m.Id, arquivo.Nome, arquivo.Bytes);
        Carregar();
        Escolher(Modelos.FirstOrDefault(x => x.Id == m.Id));
        Recado = "Arquivo do modelo trocado. Os documentos já gerados não mudam.";
    }

    /// <summary>Grava uma cópia do .docx do modelo no disco, para editar no Word.</summary>
    [RelayCommand]
    private async Task BaixarAsync()
    {
        if (ModeloEscolhido is not { } m || EscolherOndeSalvar is null) return;
        Recado = "";

        var bytes = _repo.ObterConteudoDoModelo(m.Id);
        if (bytes is null) { Recado = "Este modelo está sem arquivo."; return; }

        var destino = await EscolherOndeSalvar(m.NomeArquivo);
        if (destino is null) return;

        try
        {
            File.WriteAllBytes(destino, bytes);
            Recado = $"Modelo salvo em {destino}. Edite no Word e use \"Trocar arquivo\" para devolvê-lo.";
        }
        catch (Exception ex)
        {
            Registro.Erro("Documentos: baixar modelo", ex);
            Recado = "Não consegui salvar o arquivo: " + ex.Message;
        }
    }

    [RelayCommand]
    private async Task ExcluirAsync()
    {
        if (!EhAdministrador || ModeloEscolhido is not { } m) return;

        if (Confirmar is not null
            && !await Confirmar("Excluir o modelo?",
                   $"“{m.Nome}” será apagado para todo o escritório. Os documentos já gerados com ele continuam no histórico e nas pastas dos projetos.",
                   "Excluir"))
            return;

        _repo.ExcluirModeloDeDocumento(m.Id);
        ModeloEscolhido = null;
        Carregar();
        Recado = "Modelo excluído.";
    }

    /// <summary>Cria os quatro modelos de partida que ainda não existem (pelo nome). Nunca troca nem apaga um modelo do escritório.</summary>
    [RelayCommand]
    private void CriarExemplos()
    {
        if (!EhAdministrador) return;

        var existentes = Modelos.Select(m => m.Nome).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var criados = 0;

        foreach (var e in ModelosDeExemplo.Todos().Where(e => !existentes.Contains(e.Nome)))
        {
            _repo.CriarModeloDeDocumento(e.Nome, e.Categoria, e.Descricao, e.Nome + ".docx", e.Docx);
            criados++;
        }

        Carregar();
        Recado = criados == 0
            ? "Os modelos de exemplo já estão na lista."
            : $"{criados} modelo(s) de exemplo criado(s). São um ponto de partida: baixe, ajuste no Word e revise o texto com seu advogado.";
    }

    private bool ValidarArquivo(ArquivoEscolhido arquivo)
    {
        if (arquivo.Bytes.Length > DocumentoModelo.TamanhoMaximoEmBytes)
        {
            Recado = $"O arquivo tem {arquivo.Bytes.Length / 1024 / 1024.0:0.0} MB; o limite é {DocumentoModelo.TamanhoMaximoEmBytes / 1024 / 1024} MB. Reduza as imagens do documento.";
            return false;
        }

        if (!Docx.EhValido(arquivo.Bytes, out var motivo))
        {
            Recado = motivo;
            return false;
        }

        return true;
    }
}
