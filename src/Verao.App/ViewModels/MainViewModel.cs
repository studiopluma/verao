using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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

            // Duas pessoas com o mesmo nome viram duas andorinhas iguais, e
            // uma delas some. O nome ganha a tarefa junto: além de resolver o
            // empate, é o que se quer saber ao apontar para a ave.
            Revoada = [.. gente.Select(q =>
                q.Tarefa.Length > 0 ? $"{q.Nome} · {q.Tarefa}" : q.Nome)];
        }
        catch
        {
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

    /// <summary>Sem servidor não há de onde sair: é o caso do pré-visualizador.</summary>
    public bool PodeSair => _sessao is not null;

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
    [ObservableProperty] public partial IReadOnlyList<string> Revoada { get; set; } = [];

    public MainViewModel() : this(NovoRepositorioPadrao()) { }

    public MainViewModel(Repositorio repo, Sessao? sessao = null, Action? aoSair = null)
    {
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
        var projetos = new ProjetosViewModel(repo, () =>
        {
            tarefas.RecarregarProjetos();
            AtualizarCronograma();
        }, sessao);

        Sections.Add(new NavSection { Title = "Projetos", Conteudo = projetos });

        var equipe = new EquipeViewModel(repo, tarefas.RecarregarEquipe, sessao);
        Sections.Add(new NavSection { Title = "Equipe", Conteudo = equipe });

        Sections.Add(new NavSection { Title = "Tarefas", Conteudo = tarefas });

        _cronograma = new CronogramaViewModel(repo);
        _tarefas = tarefas;
        _projetos = projetos;
        _equipe = equipe;

        Sections.Add(new NavSection { Title = "Cronograma", Conteudo = _cronograma });

        _modelos = new ModelosViewModel(repo);
        // "Templates" na tela, "modelo" no código e no banco: a palavra que o
        // escritório usa é essa, e trocar os identificadores obrigaria a mexer
        // no espelho e no servidor por causa de um rótulo.
        Sections.Add(new NavSection { Title = "Templates", Conteudo = _modelos });

        _tempo = new TempoViewModel(repo, sessao);
        _tempo.CronometroMudou = ContarRevoada;
        Sections.Add(new NavSection { Title = "Tempo", Conteudo = _tempo });

        var contatos = new ContatosViewModel(repo, sessao);
        Sections.Add(new NavSection { Title = "Contatos", Conteudo = contatos });

        Adicionar("Documentos", "Geração de documentos a partir dos dados cadastrados.",
        [
            "Modelos .docx com campos substituíveis",
            "Preenchimento automático com dados de contato e projeto",
            "Contratos, propostas, memoriais e recibos",
            "Exportação em .docx e .pdf"
        ]);

        Adicionar("Financeiro", "Entradas e saídas a partir de notas e cobranças.",
        [
            "Importação de notas fiscais em XML",
            "Geração de links de pagamento e assinaturas",
            "Baixa automática via webhook do gateway",
            "Fluxo de caixa por projeto"
        ]);

        Adicionar("Arquivos", "Um hub único sobre as nuvens já utilizadas.",
        [
            "Conexão com Google Drive, OneDrive e Dropbox",
            "Navegação unificada por projeto",
            "Busca sobre as três nuvens ao mesmo tempo",
            "Vínculo de arquivos a tarefas e documentos"
        ]);

        // Fica por último: é para onde se vai de vez em quando, não todo dia.
        if (sessao is not null)
            Sections.Add(new NavSection
            {
                Title = "Configurações",
                Conteudo = new ConfiguracoesViewModel(sessao, aoSair)
            });

        _contatos = contatos;

        SelectedSection = Sections.First(s => s.Title == "Tarefas");
    }

    private void AtualizarCronograma() => _cronograma?.RecarregarProjetos();

    // ------------------------------------------------------------ sincronismo

    private ProjetosViewModel? _projetos;
    private ContatosViewModel? _contatos;
    private EquipeViewModel? _equipe;
    private ModelosViewModel? _modelos;
    private TempoViewModel? _tempo;

    /// <summary>
    /// Alguém está com uma ficha aberta e o cursor dentro dela. Refazer a tela
    /// nesse momento apagaria o que a pessoa está escrevendo — por menos que
    /// seja, é trabalho dela sumindo na frente dela. O que veio do servidor já
    /// está no banco local; espera o próximo ciclo para aparecer.
    /// </summary>
    public bool AlguemEditando =>
        _tarefas?.PainelAberto == true
        || _contatos?.EstaEditando == true
        || _equipe?.EstaEditando == true
        || _tempo?.EstaEditando == true;

    /// <summary>
    /// Refaz as listas a partir do banco local, depois de o sincronismo ter
    /// trazido novidade. Não fala com o servidor: quem faz isso é o Espelho.
    /// </summary>
    public void RecarregarTudo()
    {
        if (AlguemEditando) return;

        _projetos?.Carregar();
        _contatos?.Carregar();
        _equipe?.Carregar();

        _tarefas?.RecarregarProjetos();
        _tarefas?.RecarregarEquipe();
        _tarefas?.Carregar();

        _cronograma?.RecarregarProjetos();
        _modelos?.Carregar();
        _tempo?.Carregar();

        ContarRevoada();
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

    public void MostrarConexao(bool ligado, int pendentes) => SemConexao = !ligado;

    partial void OnSelectedSectionChanged(NavSection? value)
    {
        // O cronograma lê tudo de novo ao ser aberto: as datas mudam no painel
        // de tarefas, e recalcular na entrada é mais simples que sincronizar.
        if (value?.Conteudo is CronogramaViewModel c)
            c.RecarregarProjetos();
    }

    private void Adicionar(string titulo, string subtitulo, string[] previsto) =>
        Sections.Add(new NavSection
        {
            Title = titulo,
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
