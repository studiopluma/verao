using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.App.Tema;
using Verao.App.Tutoriais;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private readonly Repositorio? _repo;

    /// <summary>
    /// Reconta de tempos em tempos. O cronômetro de quem está aqui avisa na
    /// hora; o de quem está noutra máquina chega pelo espelho, e a recarga
    /// geral não serve para isso — ela não roda enquanto alguém tem uma ficha
    /// aberta. Isto aqui é uma consulta ao banco local, sem rede.
    /// </summary>
    private readonly DispatcherTimer _revoadaRelogio =
        new() { Interval = TimeSpan.FromSeconds(30) };

    private void ContarRevoada()
    {
        try
        {
            var gente = _repo?.ListarTrabalhando() ?? [];

            // A ave é a PESSOA (o id dela), e o texto ao apontar é "nome · tarefa".
            // Duas pessoas com o mesmo nome continuam sendo duas aves, e quem troca de
            // tarefa continua com a mesma. Uma pessoa com dois cronômetros abertos ao
            // mesmo tempo (a troca ainda não chegou ao fim) vira uma ave só.
            Revoada = [.. gente
                .Select(q => new PessoaNoCeu(
                    q.UsuarioId.Length > 0 ? q.UsuarioId : q.Nome,
                    q.Tarefa.Length > 0 ? $"{q.Nome} · {q.Tarefa}" : q.Nome))
                .GroupBy(q => q.Chave)
                .Select(g => g.First())];
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("MainViewModel", ex_);
            Revoada = [];   // céu vazio é melhor que tela quebrada
        }
    }

    public ObservableCollection<NavSection> Sections { get; } = [];

    [ObservableProperty]
    public partial NavSection? SelectedSection { get; set; }

    /// <summary>
    /// Identificação mostrada no topo da barra lateral. Hoje vem fixa do banco;
    /// quando existir login, é aqui que entram o escritório e quem está usando.
    /// </summary>
    public string Escritorio { get; }
    public string Usuario { get; }

    private readonly CronogramaViewModel? _cronograma;
    private readonly TarefasViewModel? _tarefas;

    private readonly Sessao? _sessao;
    private readonly Action? _aoSair;
    private readonly Action? _aoTrocarDeEscritorio;

    /// <summary>Sem servidor não há de onde sair: é o caso do pré-visualizador.</summary>
    public bool PodeSair => _sessao is not null;

    /// <summary>Só aparece para quem tem mais de um escritório (servidor/56).</summary>
    /// <summary>
    /// O "trocar" aparece também para quem tem UM escritório só: é por ele que se chega a "Criar outro escritório" e a "Tenho
    /// um código de convite" (quem entra num segundo escritório começa assim).
    /// </summary>
    public bool PodeTrocarDeEscritorio => _sessao is { Escritorios.Count: >= 1 } && _aoTrocarDeEscritorio is not null;

    /// <summary>
    /// Volta à lista de escritórios SEM sair da conta: a janela é refeita e a pessoa escolhe de novo. Nada do
    /// escritório de agora fica na tela (o banco local de cada escritório já é separado em disco).
    /// </summary>
    [RelayCommand]
    private void TrocarDeEscritorio()
    {
        _sessao?.SairDoEscritorio();
        _aoTrocarDeEscritorio?.Invoke();
    }

    /// <summary>
    /// O mesmo caminho do botão em Configurações. Aqui ele existe porque sair
    /// é a única ação da conta que se procura sem saber onde ela mora.
    /// </summary>
    [RelayCommand]
    private void Sair()
    {
        _sessao?.Sair();
        _aoSair?.Invoke();
    }

    /// <summary>
    /// Clicar numa barra do cronograma leva ao quadro, com a tarefa aberta.
    /// Editar acontece num lugar só; o cronograma apenas mostra o plano.
    /// </summary>
    public void AbrirTarefaNoQuadro(Guid tarefaId)
    {
        if (_tarefas is null) return;

        var cartao = _tarefas.Colunas.SelectMany(c => c.Tarefas).FirstOrDefault(t => t.Id == tarefaId);
        if (cartao is null) return;

        SelectedSection = Sections.FirstOrDefault(s => s.Title == "Tarefas");
        _tarefas.AbrirTarefa(cartao);
    }

    /// <summary>Lida do próprio executável, para não haver dois lugares a atualizar.</summary>
    public static string Versao
    {
        get
        {
            var v = typeof(MainViewModel).Assembly.GetName().Version;
            return v is null ? "v0" : $"v{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    /// <summary>
    /// Quantas pessoas estão trabalhando agora. É o que o céu voa.
    ///
    /// A revoada não é enfeite: é o único lugar do aplicativo onde se vê o
    /// escritório inteiro de uma vez, sem abrir nada. Escritório parado, céu
    /// vazio.
    /// </summary>
    [ObservableProperty] public partial IReadOnlyList<PessoaNoCeu> Revoada { get; set; } = [];

    public MainViewModel() : this(NovoRepositorioPadrao()) { }

    public MainViewModel(Repositorio repo, Sessao? sessao = null, Action? aoSair = null, Espelho? espelho = null,
                         Action? aoTrocarDeEscritorio = null)
    {
        _aoTrocarDeEscritorio = aoTrocarDeEscritorio;
        // O nome do escritório e o de quem está usando vêm do servidor, que é
        // quem sabe a resposta. O banco local só responde no pré-visualizador
        // do editor, que abre sem sessão nenhuma.
        _sessao = sessao;
        _aoSair = aoSair;
        _repo = repo;
        ContarRevoada();
        _revoadaRelogio.Tick += (_, _) => ContarRevoada();
        _revoadaRelogio.Start();

        Escritorio = sessao?.NomeEmpresa
                     ?? repo.LerConfig("escritorio.nome", "Escritório de Exemplo");
        Usuario = sessao?.NomeUsuario
                  ?? repo.LerConfig("usuario.nome", "Mayckon Vares");

        // Os dois módulos conversam: mexer num projeto atualiza o filtro do
        // quadro, e o quadro alimenta a contagem no cartão do projeto.
        var tarefas = new TarefasViewModel(repo, sessao);

        // O play do cartão começa ou para um cronômetro: o céu e a tela de Tempo
        // acompanham na hora, sem esperar o sincronismo.
        tarefas.CronometroMudou = () =>
        {
            ContarRevoada();
            _tempo?.Carregar();
        };
        var projetos = new ProjetosViewModel(repo, () =>
        {
            tarefas.RecarregarProjetos();
            AtualizarCronograma();
        }, sessao);

        _cronograma = new CronogramaViewModel(repo);
        _tarefas = tarefas;
        _projetos = projetos;

        _modelos = new ModelosViewModel(repo);

        // Gestão de Projetos — um grupo só para as quatro telas que giram em
        // torno do projeto em si: o cadastro, o quadro de tarefas, a linha do
        // tempo e os modelos que os dois primeiros reaproveitam.
        var grupoProjetos = new NavSection { Title = "Gestão de Projetos" };
        Sections.Add(grupoProjetos);
        Sections.Add(new NavSection { Title = "Projetos", Conteudo = projetos, Indentado = true, Grupo = grupoProjetos });
        Sections.Add(new NavSection { Title = "Tarefas", Conteudo = tarefas, Indentado = true, Grupo = grupoProjetos });
        Sections.Add(new NavSection { Title = "Cronograma", Conteudo = _cronograma, Indentado = true, Grupo = grupoProjetos });
        // "Templates" na tela, "modelo" no código e no banco: a palavra que o
        // escritório usa é essa, e trocar os identificadores obrigaria a mexer
        // no espelho e no servidor por causa de um rótulo.
        Sections.Add(new NavSection { Title = "Templates", Conteudo = _modelos, Indentado = true, Grupo = grupoProjetos });

        // Gestão de Equipe — quem trabalha no escritório e quanto tempo cada
        // um dedica a cada tarefa.
        var grupoEquipe = new NavSection { Title = "Gestão de Equipe" };
        Sections.Add(grupoEquipe);

        var equipe = new EquipeViewModel(repo, AoMudarEquipe, sessao);
        _equipe = equipe;
        Sections.Add(new NavSection { Title = "Equipe", Conteudo = equipe, Indentado = true, Grupo = grupoEquipe });

        // A conversa da equipe (o mesmo componente servirá aos comentários de projeto e de tarefa).
        // Só existe com alguém logado: mensagem precisa de autor.
        if (sessao?.Usuario is { } eu)
        {
            _conversa = new ConversaViewModel(repo, eu.Id, Verao.Core.Modelos.Conversa.Geral, "Conversa da equipe",
                "Todo o escritório lê. As mensagens são do escritório e de mais ninguém.");
            _secaoConversa = new NavSection { Title = "Conversa", Conteudo = _conversa, Indentado = true, Grupo = grupoEquipe };
            Sections.Add(_secaoConversa);
        }

        _tempo = new TempoViewModel(repo, sessao);
        _tempo.CronometroMudou = ContarRevoada;
        Sections.Add(new NavSection { Title = "Tempo", Conteudo = _tempo, Indentado = true, Grupo = grupoEquipe });

        // Os pedidos de correção de horário: quem não é administrador acompanha os seus,
        // o administrador decide. Aprovar muda uma hora, então a tela de Tempo se refaz.
        _solicitacoes = new SolicitacoesViewModel(repo, sessao);
        _solicitacoes.AoDecidir = () => { _tempo.Carregar(); };
        _tempo.AbrirSolicitacoes = () => SelectedSection = Sections.First(s => s.Title == "Solicitações");
        Sections.Add(new NavSection { Title = "Solicitações", Conteudo = _solicitacoes, Indentado = true, Grupo = grupoEquipe });

        // O cadastro de contatos nasce aqui, mas só entra na barra mais abaixo,
        // dentro de Gestão de Dados (ver lá).
        var contatos = new ContatosViewModel(repo, sessao);

        // Clientes — o relacionamento com quem contrata: o briefing que vira
        // proposta antes de virar projeto, e o acompanhamento de quem já
        // está com projeto ou proposta em andamento.
        var briefing = new BriefingViewModel(repo, sessao);
        _briefing = briefing;
        var grupoClientes = new NavSection { Title = "Clientes" };
        Sections.Add(grupoClientes);
        Sections.Add(new NavSection { Title = "Briefing", Conteudo = briefing, Indentado = true, Grupo = grupoClientes });

        // Acompanhamento — os leads que o formulário público já recebeu, com
        // o valor estimado do projeto (ver AcompanhamentoBriefingViewModel).
        // Criar o projeto a partir de um lead troca de tela sozinho e já
        // abre a ficha dele — a mesma sensação de quem clicasse no cartão
        // depois de criado à mão.
        _acompanhamentoBriefing = new AcompanhamentoBriefingViewModel(repo, projetoId =>
        {
            projetos.Carregar();
            SelectedSection = Sections.First(s => s.Title == "Projetos");
            var cartao = projetos.Projetos.FirstOrDefault(p => p.Id == projetoId);
            if (cartao is not null) projetos.Abrir(cartao);
        });
        Sections.Add(new NavSection
        {
            Title = "Acompanhamento",
            Indentado = true,
            Grupo = grupoClientes,
            Conteudo = _acompanhamentoBriefing
        });

        // Financeiro — outro grupo, desta vez em torno do dinheiro do
        // escritório: o piso de venda (Custo Fixo + Precificação), a folha
        // de pagamento e o fluxo de caixa. Notas e links de pagamento
        // continuam fora, listados em verao-plano-de-acao.md.
        //
        // O catálogo de tipos de projeto avisa o Briefing quando um tipo é
        // criado ou excluído, para o bloco "Selecionar tipo de projeto" de
        // lá ficar com a lista certa.
        _financeiro = new FinanceiroViewModel(repo, sessao, () => briefing.Formulario.Carregar());
        var grupoFinanceiro = new NavSection { Title = "Financeiro" };
        Sections.Add(grupoFinanceiro);

        // Custo Fixo é dado sensível: some da lista por inteiro para quem
        // não administra, em vez de aparecer e recusar depois.
        if (_financeiro.PodeVerCustoFixo)
            Sections.Add(new NavSection { Title = "Custos Fixo", Conteudo = _financeiro.CustoFixo!, Indentado = true, Grupo = grupoFinanceiro });

        // Diferente do Custo Fixo, "Salário" nunca some da lista: quem não
        // administra ainda vê a própria linha (quanto tem a receber, quando
        // foi pago por último). Só a lista da equipe inteira, o QR e o botão
        // de confirmar são de administrador — e isso já é decidido dentro do
        // SalarioViewModel, não aqui.
        Sections.Add(new NavSection { Title = "Salário", Conteudo = _financeiro.Salario, Indentado = true, Grupo = grupoFinanceiro });

        // Precificação e Entradas/Saídas são do administrador: para os demais a tela
        // nem aparece na lista (como o Custo Fixo). É a tela que some; os dados
        // continuam no espelho de todos, porque o servidor deixa o escritório ler.
        // Sem sessão só existe o pré-visualizador, que não tem quem esconder: mostra tudo.
        var ehAdministrador = sessao is null || sessao.EhAdministrador;
        if (ehAdministrador)
            Sections.Add(new NavSection { Title = "Precificação", Conteudo = _financeiro.TiposDeProjeto, Indentado = true, Grupo = grupoFinanceiro });

        _entradasSaidas = new EntradasSaidasViewModel(repo, espelho);

        // Pagar salário (inteiro ou em partes) vira uma saída aqui: a tela de
        // Entradas/Saídas se refaz na hora, sem esperar o sincronismo.
        _financeiro.Salario.AoLancarPagamento = () => _entradasSaidas?.Carregar();
        if (ehAdministrador)
            Sections.Add(new NavSection
            {
                Title = "Entradas/Saídas",
                Conteudo = _entradasSaidas,
                Indentado = true,
                Grupo = grupoFinanceiro
            });

        // Gestão de Dados — o que o escritório guarda além dos projetos: quem
        // são as pessoas, os documentos gerados a partir delas e os arquivos
        // de cada projeto.
        var grupoDados = new NavSection { Title = "Gestão de Dados" };
        Sections.Add(grupoDados);
        Sections.Add(new NavSection { Title = "Contatos", Conteudo = contatos, Indentado = true, Grupo = grupoDados });

        // Documentos — os modelos .docx do escritório (contrato, proposta, recibo...)
        // preenchidos com os dados do cliente e do projeto.
        _documentos = new DocumentosViewModel(repo, sessao);

        // A aba Documentos de um projeto leva para a tela Documentos com o modelo e o projeto já escolhidos.
        projetos.UsarModeloNoProjeto = (modelo, projeto) =>
        {
            projetos.FecharPainel();
            _documentos.Preparar(modelo, projeto);
            SelectedSection = Sections.First(s => s.Title == "Documentos");
        };
        Sections.Add(new NavSection { Title = "Documentos", Conteudo = _documentos, Indentado = true, Grupo = grupoDados });

        // Arquivos — a pasta de cada projeto no Google Drive do escritório.
        _arquivos = new ArquivosViewModel(repo, sessao);
        Sections.Add(new NavSection { Title = "Arquivos", Conteudo = _arquivos, Indentado = true, Grupo = grupoDados });

        // Fica por último: é para onde se vai de vez em quando, não todo dia.
        if (sessao is not null)
            Sections.Add(new NavSection
            {
                Title = "Configurações",
                Conteudo = new ConfiguracoesViewModel(sessao, repo, aoSair)
            });

        // Logo abaixo de Configurações: o escritório escreve o que quer do Verão e
        // vota nas ideias dos colegas.
        if (sessao is not null)
        {
            _sugestoes = new SugestoesViewModel(repo, sessao);
            Sections.Add(new NavSection { Title = "Sugestões", Conteudo = _sugestoes });
        }

        _contatos = contatos;

        // Abrir um painel (projeto na aba Conversa, ou uma tarefa) coloca a conversa à vista: marca como lida.
        projetos.AoAbrirConversa = AtualizarConversa;
        tarefas.AoAbrirConversa = AtualizarConversa;

        MarcarFormaDosGrupos();
        AtualizarConversa();   // só guarda o ponto de partida: abrir o aplicativo não toca som

        // Tutoriais: o que a pessoa já viu vem do servidor, em segundo plano. Até chegar,
        // nada aparece sozinho (ver ServicoTutorial).
        if (sessao is not null)
        {
            _tutoriais = ServicoTutorial.Da(sessao);
            _ = CarregarTutoriaisAsync();
        }

        SelectedSection = Sections.First(s => s.Title == "Tarefas");
    }

    // ------------------------------------------------------------ tutoriais

    private ServicoTutorial? _tutoriais;

    /// <summary>O tutorial da tela que está aberta (nulo se a tela não tem).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemTutorialNaTela))]
    public partial Tutorial? TutorialDaTela { get; set; }

    public bool TemTutorialNaTela => TutorialDaTela is not null;

    /// <summary>O guia está na frente da tela agora.</summary>
    [ObservableProperty]
    public partial bool TutorialAberto { get; set; }

    // ------------------------------------------------------------ o guia, passo a passo

    /// <summary>Um passo mostrado: o título, o texto e qual controle destacar (vazio = só texto).</summary>
    public sealed record PassoDoGuia(string Titulo, string Texto, string Alvo);

    private IReadOnlyList<PassoDoGuia> _passosDoGuia = [];

    [ObservableProperty]
    public partial int PassoIndice { get; set; }

    public string PassoTitulo => PassoAtual?.Titulo ?? "";
    public string PassoTexto => PassoAtual?.Texto ?? "";
    public string PassoAlvo => PassoAtual?.Alvo ?? "";
    public string PassoContagem => _passosDoGuia.Count == 0 ? "" : $"{PassoIndice + 1} de {_passosDoGuia.Count}";
    public bool PassoPodeVoltar => PassoIndice > 0;
    public bool PassoEhUltimo => PassoIndice >= _passosDoGuia.Count - 1;
    public bool PassoNaoEhUltimo => !PassoEhUltimo;

    private PassoDoGuia? PassoAtual => PassoIndice >= 0 && PassoIndice < _passosDoGuia.Count ? _passosDoGuia[PassoIndice] : null;

    /// <summary>A abertura do guia: o primeiro passo é a apresentação da tela, e os outros vêm do catálogo.</summary>
    private void PrepararGuia()
    {
        _passosDoGuia = TutorialDaTela is { } t
            ? [new PassoDoGuia(t.Titulo, t.Resumo, ""), .. t.Passos.Select(p => new PassoDoGuia(t.Titulo, p.Texto, p.Alvo))]
            : [];
        PassoIndice = 0;
        AvisarPasso();
    }

    private void AvisarPasso()
    {
        OnPropertyChanged(nameof(PassoTitulo));
        OnPropertyChanged(nameof(PassoTexto));
        OnPropertyChanged(nameof(PassoAlvo));
        OnPropertyChanged(nameof(PassoContagem));
        OnPropertyChanged(nameof(PassoPodeVoltar));
        OnPropertyChanged(nameof(PassoEhUltimo));
        OnPropertyChanged(nameof(PassoNaoEhUltimo));
    }

    partial void OnPassoIndiceChanged(int value) => AvisarPasso();
    partial void OnTutorialDaTelaChanged(Tutorial? value) { if (TutorialAberto) PrepararGuia(); }
    partial void OnTutorialAbertoChanged(bool value) { if (value) PrepararGuia(); }

    [RelayCommand]
    private void ProximoPassoTutorial()
    {
        if (!PassoEhUltimo) PassoIndice++;
    }

    [RelayCommand]
    private void PassoAnteriorTutorial()
    {
        if (PassoIndice > 0) PassoIndice--;
    }

    /// <summary>
    /// Troca o serviço de tutorial (e carrega). Existe para a prévia e os testes, que não têm
    /// sessão; o aplicativo de verdade monta o dele sozinho no construtor.
    /// </summary>
    public async Task UsarServicoDeTutorialAsync(ServicoTutorial servico)
    {
        _tutoriais = servico;
        await CarregarTutoriaisAsync();
    }

    private async Task CarregarTutoriaisAsync()
    {
        if (_tutoriais is null) return;
        await _tutoriais.CarregarAsync();
        AvaliarTutorialDaTela();
    }

    /// <summary>Ao abrir uma tela: guarda o tutorial dela e abre o cartão se for a hora.</summary>
    private void AvaliarTutorialDaTela()
    {
        TutorialDaTela = Catalogo.Ligado && SelectedSection is { EhCabecalho: false } s ? Catalogo.Da(s.Title) : null;
        var abrir = TutorialDaTela is { } t && _tutoriais?.DeveMostrar(t) == true;
        if (abrir && !TutorialAberto) Sons.Tocar(Som.TutorialAbriu);
        TutorialAberto = abrir;
    }

    /// <summary>O "?": a pessoa pede para rever, mesmo já tendo visto.</summary>
    [RelayCommand]
    private void AbrirTutorial()
    {
        if (TutorialDaTela is null) return;
        if (!TutorialAberto) Sons.Tocar(Som.TutorialAbriu);
        TutorialAberto = true;
    }

    /// <summary>"Entendi, não mostrar de novo": fecha e grava que viu esta versão.</summary>
    [RelayCommand]
    private async Task EntendiTutorialAsync()
    {
        var t = TutorialDaTela;
        TutorialAberto = false;
        Sons.Tocar(Som.TutorialConcluido);
        if (t is not null && _tutoriais is not null)
            await _tutoriais.MarcarVistoAsync(t);
    }

    /// <summary>"Agora não": fecha, e o cartão volta quando o aplicativo for aberto de novo.</summary>
    [RelayCommand]
    private void AgoraNaoTutorial()
    {
        if (TutorialDaTela is { } t) _tutoriais?.Adiar(t);
        TutorialAberto = false;
    }

    /// <summary>
    /// A lista da barra é plana, então o cartão de cada grupo é desenhado linha
    /// a linha: o cabeçalho abre, a última folha fecha, as do meio só
    /// continuam. Item solto é um cartão de uma linha só (abre e fecha ao
    /// mesmo tempo), e quem abre um cartão depois do primeiro da lista leva o
    /// afastamento do cartão anterior.
    /// </summary>
    private void MarcarFormaDosGrupos()
    {
        for (var i = 0; i < Sections.Count; i++)
        {
            var s = Sections[i];

            if (i > 0 && (s.EhCabecalho || s.Grupo is null))
                s.SeparadoAcima = true;

            if (!s.EhCabecalho && s.Grupo is null)
                s.GrupoTopo = s.GrupoFim = true;
        }

        foreach (var cabecalho in Sections.Where(s => s.EhCabecalho))
        {
            var folhas = Sections.Where(s => s.Grupo == cabecalho).ToList();

            cabecalho.GrupoTopo = true;

            foreach (var folha in folhas)
                folha.GrupoMeio = true;

            // Grupo sem folha nenhuma fecha no próprio cabeçalho.
            if (folhas.Count > 0)
            {
                folhas[^1].GrupoMeio = false;
                folhas[^1].GrupoFim = true;
            }
            else
            {
                cabecalho.GrupoFim = true;
            }
        }
    }

    private void AtualizarCronograma() => _cronograma?.RecarregarProjetos();

    // ------------------------------------------------------------ sincronismo

    private ProjetosViewModel? _projetos;
    private ContatosViewModel? _contatos;
    private EquipeViewModel? _equipe;
    private ModelosViewModel? _modelos;
    private TempoViewModel? _tempo;
    private FinanceiroViewModel? _financeiro;
    private EntradasSaidasViewModel? _entradasSaidas;
    private BriefingViewModel? _briefing;
    private AcompanhamentoBriefingViewModel? _acompanhamentoBriefing;
    private ArquivosViewModel? _arquivos;
    private DocumentosViewModel? _documentos;
    private SugestoesViewModel? _sugestoes;
    private SolicitacoesViewModel? _solicitacoes;

    // A conversa da equipe e o aviso de mensagem nova (selo no menu e som).
    private ConversaViewModel? _conversa;
    private NavSection? _secaoConversa;
    private Dictionary<string, Verao.Core.Modelos.NaoLidas>? _naoLidasAnteriores;

    /// <summary>
    /// Alguém está com uma ficha aberta e o cursor dentro dela. Refazer a tela
    /// nesse momento apagaria o que a pessoa está escrevendo — por menos que
    /// seja, é trabalho dela sumindo na frente dela. O que veio do servidor já
    /// está no banco local; espera o próximo ciclo para aparecer.
    /// </summary>
    public bool AlguemEditando =>
        CampoDeTextoComCursor?.Invoke() == true
        || _tarefas?.PainelAberto == true
        || _contatos?.EstaEditando == true
        || _equipe?.EstaEditando == true
        || _tempo?.EstaEditando == true;

    /// <summary>
    /// A janela responde se há um campo de texto com o cursor dentro. Vale
    /// para qualquer tela, inclusive as que ainda nem existem: a lista acima
    /// só conhece fichas, e as telas de lista editável (Financeiro,
    /// Entradas/Saídas, Templates) tinham o campo apagado e recriado no meio
    /// da digitação — a alteração do campo anterior volta do servidor como
    /// "novidade" segundos depois, justo quando a pessoa já digita no próximo.
    /// </summary>
    public Func<bool>? CampoDeTextoComCursor { get; set; }

    private bool _recarregarAdiado;

    /// <summary>
    /// Aplica a atualização que ficou esperando a pessoa sair do campo. O que
    /// veio do servidor já estava no banco local: só a tela esperou.
    /// </summary>
    public void RecarregarSeAdiado()
    {
        if (_recarregarAdiado) RecarregarTudo();
    }

    // ------------------------------------------------------ recarga das telas

    /// <summary>
    /// O sincronismo trouxe novidade. Em vez de refazer na hora, espera um
    /// instante: quando alguém edita muita coisa, os avisos chegam em rajada,
    /// e refazer as telas a cada um delas era o que travava a interface. Cada
    /// novo aviso reinicia a espera, mas ela nunca passa de
    /// <see cref="EsperaMaxima"/> — senão uma rajada longa nunca atualizaria nada.
    /// </summary>
    public void SolicitarRecarga()
    {
        _recarga ??= CriarRelogioDaRecarga();
        _primeiroPedido ??= DateTime.UtcNow;

        // Passou do limite de espera: atualiza agora, sem esperar a calmaria.
        if (DateTime.UtcNow - _primeiroPedido.Value >= EsperaMaxima)
        {
            _recarga.Stop();
            ExecutarRecarga();
            return;
        }

        _recarga.Stop();
        _recarga.Start();
    }

    private static readonly TimeSpan EsperaMinima = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan EsperaMaxima = TimeSpan.FromSeconds(8);

    private DispatcherTimer? _recarga;
    private DateTime? _primeiroPedido;

    private DispatcherTimer CriarRelogioDaRecarga()
    {
        var relogio = new DispatcherTimer { Interval = EsperaMinima };
        relogio.Tick += (_, _) =>
        {
            relogio.Stop();
            ExecutarRecarga();
        };
        return relogio;
    }

    private void ExecutarRecarga()
    {
        _primeiroPedido = null;
        RecarregarTudo();
    }

    /// <summary>
    /// As telas que não estão à vista, com a alteração que ficou por fazer. Só a
    /// tela aberta é refeita na hora: as outras se refazem quando a pessoa
    /// chegar nelas (ver <see cref="OnSelectedSectionChanged"/>). Quem nunca abre
    /// o Financeiro não paga por refazê-lo a cada sincronismo.
    /// </summary>
    private readonly Dictionary<ViewModelBase, Action> _atrasadas = [];

    /// <summary>
    /// Refaz as listas a partir do banco local, depois de o sincronismo ter
    /// trazido novidade. Não fala com o servidor: quem faz isso é o Espelho.
    /// Só a tela aberta é refeita agora; as outras ficam marcadas.
    /// </summary>
    public void RecarregarTudo()
    {
        // A conversa NÃO espera quem está digitando: ela só lê e nunca mexe na caixa de texto, e quem está num chat
        // está sempre com o cursor na caixa. Sem esta exceção, mensagem nova só apareceria depois de a pessoa sair dela.
        AtualizarConversa();

        if (AlguemEditando)
        {
            _recarregarAdiado = true;
            return;
        }

        _recarregarAdiado = false;
        using var _ = Registro.Fazendo("recarregar as telas depois do sincronismo");

        var aberta = SelectedSection?.Conteudo;

        void Atualizar(ViewModelBase? tela, string nome, Action recarregar)
        {
            if (tela is null) return;

            if (ReferenceEquals(tela, aberta))
            {
                using (Registro.Fazendo("recarregar " + nome)) recarregar();
                _atrasadas.Remove(tela);
            }
            else
            {
                _atrasadas[tela] = recarregar;
            }
        }

        Atualizar(_projetos, "Projetos", () => _projetos!.Carregar());
        Atualizar(_contatos, "Contatos", () => _contatos!.Carregar());
        Atualizar(_equipe, "Equipe", () => _equipe!.Carregar());

        // As três chamadas antigas (projetos, equipe, quadro) refaziam o quadro
        // inteiro três vezes; agora é uma.
        Atualizar(_tarefas, "Tarefas", () => _tarefas!.RecarregarTudo());

        Atualizar(_cronograma, "Cronograma", () => _cronograma!.RecarregarProjetos());
        Atualizar(_modelos, "Templates", () => _modelos!.Carregar());
        Atualizar(_tempo, "Tempo", () => _tempo!.Carregar());
        Atualizar(_financeiro?.TiposDeProjeto, "Precificação", () => _financeiro!.TiposDeProjeto.Carregar());
        Atualizar(_financeiro?.CustoFixo, "Custo Fixo", () => _financeiro!.CustoFixo!.Carregar());
        Atualizar(_financeiro?.Salario, "Salário", () => _financeiro!.Salario.Carregar());
        Atualizar(_briefing, "Briefing", () => _briefing!.Formulario.Carregar());
        Atualizar(_acompanhamentoBriefing, "Acompanhamento", () => _acompanhamentoBriefing!.Carregar());
        Atualizar(_entradasSaidas, "Entradas/Saídas", () => _entradasSaidas!.Carregar());
        Atualizar(_documentos, "Documentos", () => _documentos!.Carregar());
        Atualizar(_sugestoes, "Sugestões", () => _sugestoes!.Carregar());
        Atualizar(_solicitacoes, "Solicitações", () => _solicitacoes!.Carregar());

        ContarRevoada();
    }

    /// <summary>
    /// A conversa: relê a lista se ela está à vista, marca como lida o que a pessoa está vendo, atualiza o selo do menu e
    /// toca o som quando chegou mensagem de OUTRA pessoa (o de menção, se foi para mim). Roda a cada sincronismo e ao
    /// trocar de tela. A primeira conta só guarda o ponto de partida: abrir o aplicativo não toca som por mensagens que
    /// já estavam lá.
    /// </summary>
    private void AtualizarConversa()
    {
        // Esta rotina roda DENTRO da troca de tela. Um erro aqui, num setter ligado a um binding, o Avalonia engole (vai só
        // para o rastro dele): a troca de tela deixava de acontecer, o menu "Conversa" não abria e o registro do Verão não
        // dizia nada (17/11/2026). A conversa pode falhar; a tela não pode deixar de abrir por causa dela.
        try { AtualizarConversaDeVerdade(); }
        catch (Exception ex_) { Registro.Erro("Conversa", ex_); }
    }

    private void AtualizarConversaDeVerdade()
    {
        if (_repo is null || _conversa is null || _secaoConversa is null || _sessao?.Usuario is not { } eu) return;

        var aberta = ReferenceEquals(SelectedSection?.Conteudo, _conversa);
        if (aberta) _conversa.Carregar();

        // Os comentários de um projeto ou de uma tarefa que a pessoa está VENDO (painel aberto) também se atualizam
        // na hora e contam como lidos: a mesma regra do chat, sem esperar quem digita.
        var visiveis = new List<ConversaViewModel>();
        if (_projetos?.ConversaVisivel is { } cp) visiveis.Add(cp);
        if (_tarefas?.ConversaVisivel is { } ct) visiveis.Add(ct);
        foreach (var v in visiveis) v.Carregar();

        var naoLidas = _repo.ListarNaoLidas(eu.Id);
        var agora = Repositorio.Contar(naoLidas);

        if (_naoLidasAnteriores is not null)
        {
            // O som é por MENSAGEM que ainda não foi anunciada, e não por "a contagem de não lidas subiu". Contar a subida
            // fazia um marcador de leitura que o servidor recusava (e o aplicativo desfazia) virar um som sem fim: a leitura
            // desfeita fazia a MESMA mensagem parecer nova a cada volta (17/11/2026). Mensagem já anunciada nunca soa de novo.
            var novas = naoLidas.Where(m => !_avisadas.Contains(m.Id)).ToList();
            if (novas.Any(m => m.MencionaEu)) Sons.Tocar(Som.Mencao);
            else if (novas.Count > 0) Sons.Tocar(Som.MensagemNova);

            AvisarDoWindows(naoLidas, aberta, visiveis);
        }

        // As que já existiam (ou já foram avisadas) nunca avisam de novo, mesmo que continuem sem ler.
        foreach (var m in naoLidas) _avisadas.Add(m.Id);

        // O que a pessoa está vendo conta como lido (só grava se avançou o marcador).
        var gravou = aberta && _repo.MarcarConversaComoLida(Verao.Core.Modelos.Conversa.Geral, eu.Id);
        foreach (var v in visiveis) gravou |= v.MarcarComoLida();
        if (gravou) agora = _repo.ContarNaoLidas(eu.Id);

        _naoLidasAnteriores = agora;
        _secaoConversa.NaoLidas = agora.GetValueOrDefault(Verao.Core.Modelos.Conversa.Geral.Chave).Total;

        // Os selos: no cartão de cada tarefa e na aba do projeto aberto.
        _tarefas?.AplicarNaoLidas(agora);
        if (_projetos?.Edicao is { ConversaDoProjeto: { } conversaDoProjeto })
            conversaDoProjeto.NaoLidas = agora.GetValueOrDefault(conversaDoProjeto.Conversa.Chave).Total;
        if (_tarefas?.Edicao is { Conversa: { } conversaDaTarefa })
            conversaDaTarefa.NaoLidas = agora.GetValueOrDefault(conversaDaTarefa.Conversa.Chave).Total;
    }

    // ------------------------------------------------------------ aviso do Windows

    /// <summary>Quem põe o aviso na tela. Nulo (as provas, sem Windows) = nenhum aviso.</summary>
    public IMostradorDeAvisos? Mostrador { get; set; }

    /// <summary>
    /// A janela do Verão é a que a pessoa está usando agora? A janela principal atualiza isto ao ganhar e perder o foco.
    /// Enquanto estiver à vista a conversa que chegou, não há aviso do Windows: ela já está lendo.
    /// </summary>
    public bool JanelaAtiva { get; set; } = true;

    /// <summary>A janela principal precisa vir para a frente (a pessoa clicou num aviso do Windows).</summary>
    public event Action? TrazerJanela;

    /// <summary>As mensagens que já existiam (ou já foram avisadas): só o que aparece depois delas pode avisar.</summary>
    private readonly HashSet<Guid> _avisadas = [];

    private void AvisarDoWindows(List<Verao.Core.Modelos.MensagemNaoLida> naoLidas, bool chatAberto, List<ConversaViewModel> visiveis)
    {
        if (Mostrador is null) return;

        var novas = naoLidas.Where(m => !_avisadas.Contains(m.Id)).ToList();
        if (novas.Count == 0) return;

        var avisos = Verao.Core.Modelos.AvisosDeConversa.Decidir(
            novas, PreferenciasDeAvisos.Nivel, PreferenciasDeAvisos.MostrarTexto, JanelaAtiva,
            conversa => (conversa == Verao.Core.Modelos.Conversa.Geral && chatAberto)
                        || visiveis.Any(v => v.Conversa == conversa));

        foreach (var aviso in avisos) Mostrador.Mostrar(aviso);
    }

    /// <summary>
    /// Leva à conversa de um aviso do Windows: traz a janela para a frente e abre a conversa (a da equipe, ou o projeto ou
    /// a tarefa na aba/bloco de conversa). Chave desconhecida só traz a janela.
    /// </summary>
    public void AbrirConversa(string chave)
    {
        TrazerJanela?.Invoke();

        if (chave == Verao.Core.Modelos.Conversa.Geral.Chave)
        {
            if (_secaoConversa is not null) SelectedSection = _secaoConversa;
            return;
        }

        var partes = chave.Split(':', 2);
        if (partes.Length != 2 || !Guid.TryParse(partes[1], out var id)) return;

        if (partes[0] == "projeto" && _projetos is not null
            && Sections.FirstOrDefault(s => s.Title == "Projetos") is { } secaoProjetos)
        {
            SelectedSection = secaoProjetos;
            _projetos.AbrirPorId(id);
            _projetos.Edicao?.SelecionarAbaCommand.Execute("conversa");
        }
        else if (partes[0] == "tarefa" && _tarefas is not null
                 && Sections.FirstOrDefault(s => s.Title == "Tarefas") is { } secaoTarefas)
        {
            SelectedSection = secaoTarefas;
            _tarefas.AbrirTarefaPorId(id);
        }
    }

    /// <summary>Quem chega numa tela que ficou para trás a atualiza agora.</summary>
    private void AtualizarSeAtrasada(ViewModelBase? tela)
    {
        if (tela is null || !_atrasadas.Remove(tela, out var recarregar)) return;

        using (Registro.Fazendo("recarregar ao abrir a tela"))
            recarregar();
    }

    /// <summary>
    /// Alguém entrou, saiu, ou foi desligado da Equipe agora mesmo, na
    /// própria máquina — sem esperar o próximo sincronismo. Sem isto, quem
    /// exclui um integrante e olha direto para o Custo Fixo ou o Salário
    /// ainda o via lá: as duas telas já tinham sido montadas antes, e só se
    /// atualizam sozinhas quando o Espelho avisa de novidade — o que uma
    /// exclusão local, por si só, nunca faz.
    /// </summary>
    private void AoMudarEquipe()
    {
        _tarefas?.RecarregarEquipe();
        _financeiro?.CustoFixo?.Carregar();
        _financeiro?.Salario.Carregar();

        // A cor da pessoa aparece no Tempo e no cartão da tarefa que ela está
        // contando: sem refazer as duas, a troca só valia depois do próximo
        // sincronismo. Quem está digitando num formulário não é interrompido.
        if (AlguemEditando) return;
        _tempo?.Carregar();
        _tarefas?.Carregar();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemRecadoSincronismo))]
    public partial string RecadoSincronismo { get; set; } = "";

    public bool TemRecadoSincronismo => RecadoSincronismo.Length > 0;

    /// <summary>
    /// Verdadeiro enquanto o aplicativo não consegue falar com o servidor.
    /// Só volta a ser falso quando uma sincronização der certo — some quando a
    /// internet volta de verdade, não quando parece ter voltado.
    /// </summary>
    [ObservableProperty]
    public partial bool SemConexao { get; set; }


    /// <summary>O aplicativo fica utilizável? Enquanto não, ninguém edita nada.</summary>
    public bool Utilizavel => !SemConexao;

    partial void OnSemConexaoChanged(bool value)
    {
        OnPropertyChanged(nameof(Utilizavel));

        // Fecha o que estiver aberto antes de travar. O que já foi digitado é
        // gravado no caminho normal e sobe quando a conexão voltar; deixar o
        // painel aberto atrás de um véu perderia o que a pessoa escreveu.
        if (!value) return;

        _tarefas?.FecharPainel();
        _projetos?.FecharPainel();
        _contatos?.VoltarCommand.Execute(null);
        _equipe?.VoltarCommand.Execute(null);
        _tempo?.CancelarCommand.Execute(null);
    }

    public void MostrarConexao(bool ligado, int pendentes)
    {
        // Sem som: o dono tirou o de "sem internet" (16/11/2026). A janela que cobre a tela já avisa.
        SemConexao = !ligado;
    }

    /// <summary>Frase sob o botão "Atualizar app": o andamento ou o resultado.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemTextoAtualizacao))]
    public partial string TextoAtualizacao { get; set; } = "";

    public bool TemTextoAtualizacao => TextoAtualizacao.Length > 0;

    /// <summary>Verdadeiro enquanto procura/baixa; impede clique duplo.</summary>
    [ObservableProperty]
    public partial bool AtualizandoApp { get; set; }

    /// <summary>Quem chama fecha a janela em seguida; ver Atualizador.</summary>
    public Action? FecharParaAtualizar { get; set; }

    [RelayCommand]
    private async Task AtualizarAgoraAsync()
    {
        AtualizandoApp = true;
        TextoAtualizacao = "Procurando versão nova…";

        var resultado = await Atualizador.AtualizarAgoraAsync(
            baixando: () => Dispatcher.UIThread.Post(
                () => TextoAtualizacao = "Baixando a versão nova…"));

        AtualizandoApp = false;

        switch (resultado)
        {
            case ResultadoAtualizacao.Pronta:
                TextoAtualizacao = "Reiniciando…";
                FecharParaAtualizar?.Invoke();
                break;
            case ResultadoAtualizacao.AbriuLoja:
                TextoAtualizacao = "Abri a Microsoft Store. Clique em “Obter atualizações”.";
                break;
            case ResultadoAtualizacao.JaAtualizado:
                TextoAtualizacao = "Você já está na versão mais recente.";
                break;
            case ResultadoAtualizacao.NaoInstalado:
                TextoAtualizacao = "Este Verão não foi instalado pelo Setup, então não se atualiza sozinho.";
                break;
            default:
                TextoAtualizacao = "Não consegui falar com o site. Confira a internet e tente de novo.";
                break;
        }
    }

    /// <summary>A última folha de verdade aberta — para onde se volta quando
    /// alguém clica num cabeçalho de grupo, que não tem tela.</summary>
    private NavSection? _ultimaFolhaSelecionada;

    partial void OnSelectedSectionChanged(NavSection? value)
    {
        // Cabeçalho de grupo é só um rótulo: clicar nele não leva a lugar
        // nenhum, e a tela de antes continua na frente.
        if (value is not null && value.EhCabecalho)
        {
            SelectedSection = _ultimaFolhaSelecionada;
            return;
        }

        _ultimaFolhaSelecionada = value;
        AvaliarTutorialDaTela();
        AtualizarConversa();

        // Uma tela que ficou para trás num sincronismo se atualiza ao ser aberta.
        AtualizarSeAtrasada(value?.Conteudo);

        // O cronograma lê tudo de novo ao ser aberto: as datas mudam no painel
        // de tarefas, e recalcular na entrada é mais simples que sincronizar.
        if (value?.Conteudo is CronogramaViewModel c)
            c.RecarregarProjetos();
    }

    private void Adicionar(string titulo, string subtitulo, string[] previsto,
        bool indentado = false, NavSection? grupo = null) =>
        Sections.Add(new NavSection
        {
            Title = titulo,
            Indentado = indentado,
            Grupo = grupo,
            Conteudo = new PlaceholderViewModel
            {
                Titulo = titulo,
                Subtitulo = subtitulo,
                Previsto = previsto
            }
        });

    /// <summary>
    /// Usado pelo pré-visualizador do editor, que não injeta nada. É um banco
    /// descartável, com o mesmo formato do espelho — nunca o do escritório,
    /// para que abrir o editor não mexa em dado de verdade.
    /// </summary>
    private static Repositorio NovoRepositorioPadrao()
    {
        var banco = new Banco(Path.Combine(Path.GetTempPath(), "gea-previa.db"));
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);

        var repo = new Repositorio(banco);
        repo.SemearSePrimeiraVez();
        return repo;
    }
}
