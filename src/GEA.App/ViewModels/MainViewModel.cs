using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GEA.Data;
using GEA.Data.Servidor;

namespace GEA.App.ViewModels;

public partial class MainViewModel : ViewModelBase
{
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

    public MainViewModel() : this(NovoRepositorioPadrao()) { }

    public MainViewModel(Repositorio repo, Sessao? sessao = null, Action? aoSair = null)
    {
        // O nome do escritório e o de quem está usando vêm do servidor, que é
        // quem sabe a resposta. O banco local só responde no pré-visualizador
        // do editor, que abre sem sessão nenhuma.
        _sessao = sessao;
        _aoSair = aoSair;

        Escritorio = sessao?.NomeEmpresa
                     ?? repo.LerConfig("escritorio.nome", "Escritório de Exemplo");
        Usuario = sessao?.NomeUsuario
                  ?? repo.LerConfig("usuario.nome", "Mayckon Vares");

        // Os dois módulos conversam: mexer num projeto atualiza o filtro do
        // quadro, e o quadro alimenta a contagem no cartão do projeto.
        var tarefas = new TarefasViewModel(repo);
        var projetos = new ProjetosViewModel(repo, () =>
        {
            tarefas.RecarregarProjetos();
            AtualizarCronograma();
        });

        Sections.Add(new NavSection { Title = "Projetos", Conteudo = projetos });

        Sections.Add(new NavSection
        {
            Title = "Equipe",
            Conteudo = new EquipeViewModel(repo, tarefas.RecarregarEquipe, sessao)
        });

        Sections.Add(new NavSection { Title = "Tarefas", Conteudo = tarefas });

        _cronograma = new CronogramaViewModel(repo);
        _tarefas = tarefas;

        Sections.Add(new NavSection { Title = "Cronograma", Conteudo = _cronograma });

        Adicionar("Tempo", "Contador de horas trabalhadas por projeto.",
        [
            "Cronômetro manual por tarefa",
            "Detecção de inatividade pelo mouse e teclado",
            "Registro do aplicativo em uso durante o expediente",
            "Relatório de horas por projeto e por período"
        ]);

        Sections.Add(new NavSection
        {
            Title = "Contatos",
            Conteudo = new ContatosViewModel(repo)
        });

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

        SelectedSection = Sections.First(s => s.Title == "Tarefas");
    }

    private void AtualizarCronograma() => _cronograma?.RecarregarProjetos();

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
