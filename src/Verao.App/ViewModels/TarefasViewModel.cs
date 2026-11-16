using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Core;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>Uma escolha do filtro por template.</summary>
public sealed record OpcaoDeTemplate(Guid Id, string Nome)
{
    public static readonly Guid TodosId = Guid.Empty;

    /// <summary>Identificador reservado, que nenhum template de verdade tem.</summary>
    public static readonly Guid SemId = new("ffffffff-ffff-ffff-ffff-ffffffffffff");

    public static readonly OpcaoDeTemplate Todos = new(TodosId, "Todos os templates");
    public static readonly OpcaoDeTemplate Sem = new(SemId, "Sem template");
}

/// <summary>O quadro Kanban.</summary>
public partial class TarefasViewModel : ViewModelBase
{
    private readonly Repositorio _repo;

    public ObservableCollection<ColunaViewModel> Colunas { get; } = [];

    /// <summary>
    /// Filtro do quadro. O primeiro item é "Todos os projetos", representado
    /// por um projeto de id zero em vez de nulo — nulo em ComboBox significa
    /// "nada selecionado", e a caixa apareceria vazia.
    /// </summary>
    public ObservableCollection<Projeto> FiltroProjetos { get; } = [];

    [ObservableProperty]
    public partial Projeto? ProjetoFiltrado { get; set; }

    /// <summary>
    /// Filtro por template de origem: as tarefas que vieram de um template
    /// aplicado ao projeto (tarefa.modelo_origem_id). "Todos" é o identificador
    /// vazio, pelo mesmo motivo do filtro de projeto; "Sem template" é um
    /// identificador reservado, para achar o que foi criado à mão.
    /// </summary>
    public ObservableCollection<OpcaoDeTemplate> FiltroTemplates { get; } = [];

    [ObservableProperty]
    public partial OpcaoDeTemplate? TemplateFiltrado { get; set; }

    /// <summary>Sem nenhuma tarefa vinda de template, o filtro não tem o que
    /// oferecer e a caixa nem aparece.</summary>
    [ObservableProperty]
    public partial bool TemFiltroDeTemplate { get; set; }

    /// <summary>Refazer a lista de opções troca a escolha por baixo; isso não é
    /// vontade da pessoa e não pode recarregar o quadro de novo.</summary>
    private bool _montandoTemplates;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemAtrasadas))]
    public partial int TotalAtrasadas { get; set; }

    /// <summary>Texto sob o título do módulo. Editável e guardado no banco.</summary>
    [ObservableProperty]
    public partial string Subtitulo { get; set; } = "";

    [ObservableProperty]
    public partial bool EditandoSubtitulo { get; set; }

    /// <summary>Tarefa aberta no painel lateral. Nulo com o painel fechado.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PainelAberto))]
    public partial EdicaoTarefaViewModel? Edicao { get; set; }

    public bool PainelAberto => Edicao is not null;

    public bool TemAtrasadas => TotalAtrasadas > 0;

    /// <summary>Quem está com cada ficha. Sem servidor, ninguém trava nada.</summary>
    public TravaDeFicha Trava { get; }

    /// <summary>Quem está usando o aplicativo: dono do cronômetro que o play inicia. Vazio só no pré-visualizador.</summary>
    private readonly Guid _usuarioId;

    /// <summary>
    /// Avisa que o cronômetro de quem usa o aplicativo começou ou parou aqui —
    /// para a revoada do céu e a tela de Tempo se refazerem na hora, sem esperar
    /// o sincronismo.
    /// </summary>
    public Action? CronometroMudou { get; set; }

    /// <summary>
    /// Pergunta à pessoa (título, mensagem, texto do botão) e devolve se ela
    /// confirmou. Quem liga é a tela, que sabe abrir a caixa; sem ela (testes),
    /// as perguntas são tidas como "sim".
    /// </summary>
    public Func<string, string, string, Task<bool>>? Confirmar { get; set; }

    public TarefasViewModel(Repositorio repo, Sessao? sessao = null)
    {
        Trava = new TravaDeFicha("tarefa", sessao);
        _usuarioId = sessao?.Usuario?.Id ?? Guid.Empty;
        _repo = repo;
        Subtitulo = _repo.LerConfig("tarefas.subtitulo",
            "Quadro Kanban das atividades do escritório.");

        RecarregarProjetos();
        Carregar();
    }

    /// <summary>
    /// Refaz a lista do filtro de projetos SEM refazer o quadro. Trocar os itens
    /// da lista faz a caixa de escolha zerar e devolver a seleção, e cada uma
    /// dessas trocas chamava <see cref="Carregar"/>: um aviso de sincronismo
    /// refazia o quadro inteiro três ou quatro vezes seguidas.
    /// </summary>
    private void AtualizarFiltroDeProjetos()
    {
        var escolhidoId = ProjetoFiltrado?.Id ?? Guid.Empty;

        _montandoFiltro = true;
        try
        {
            FiltroProjetos.Clear();
            // O identificador vazio representa "todos" — nulo faria a caixa aparecer
            // em branco, como se nada estivesse escolhido.
            FiltroProjetos.Add(new Projeto { Id = Guid.Empty, Nome = "Todos os projetos" });

            foreach (var p in _repo.ListarProjetos())
                FiltroProjetos.Add(p);

            ProjetoFiltrado = FiltroProjetos.FirstOrDefault(p => p.Id == escolhidoId)
                              ?? FiltroProjetos[0];
        }
        finally
        {
            _montandoFiltro = false;
        }
    }

    private bool _montandoFiltro;

    /// <summary>
    /// Recarrega a lista do filtro. Chamada pelo módulo de Projetos sempre que
    /// algo muda lá, para que o quadro nunca ofereça um projeto que não existe
    /// mais nem esconda um recém-criado.
    /// </summary>
    public void RecarregarProjetos()
    {
        AtualizarFiltroDeProjetos();
        Carregar();
    }

    /// <summary>
    /// Chamada pelo módulo de Equipe quando alguém entra, sai ou muda de nome,
    /// para o campo de responsável nunca oferecer quem não existe mais.
    /// </summary>
    public void RecarregarEquipe()
    {
        Edicao?.RecarregarMembros();
        Carregar();
    }

    /// <summary>
    /// As duas coisas acima e o quadro, UMA vez só: é o que o sincronismo chama.
    /// </summary>
    public void RecarregarTudo()
    {
        AtualizarFiltroDeProjetos();
        Edicao?.RecarregarMembros();
        Carregar();
    }

    partial void OnProjetoFiltradoChanged(Projeto? value)
    {
        // Durante a remontagem da lista a seleção vai e volta sozinha; só uma
        // escolha da pessoa deve refazer o quadro.
        if (_montandoFiltro) return;
        Carregar();
    }

    partial void OnTemplateFiltradoChanged(OpcaoDeTemplate? value)
    {
        if (_montandoTemplates) return;
        Carregar();
    }

    /// <summary>
    /// Oferece só os templates que de fato têm tarefa no quadro — dentro do
    /// projeto escolhido, se houver um. Listar todos os templates do
    /// escritório deixaria a pessoa escolher um e ver o quadro vazio sem
    /// saber por quê.
    /// </summary>
    private void MontarFiltroDeTemplates(IEnumerable<Repositorio.TarefaNoQuadro> doProjeto)
    {
        var escolhido = TemplateFiltrado?.Id ?? OpcaoDeTemplate.TodosId;
        var tarefas = doProjeto.ToList();

        var usados = tarefas.Where(d => d.Tarefa.ModeloOrigemId is not null)
                            .Select(d => d.Tarefa.ModeloOrigemId!.Value)
                            .Distinct().ToHashSet();
        var nomes = _repo.ListarModelos().ToDictionary(m => m.Id, m => m.Nome);

        var novas = new List<OpcaoDeTemplate> { OpcaoDeTemplate.Todos };
        novas.AddRange(usados.Where(nomes.ContainsKey)
                             .OrderBy(i => nomes[i], StringComparer.CurrentCultureIgnoreCase)
                             .Select(i => new OpcaoDeTemplate(i, nomes[i])));

        // "Sem template" só faz sentido quando há dos dois tipos misturados.
        if (novas.Count > 1 && tarefas.Any(d => d.Tarefa.ModeloOrigemId is null))
            novas.Add(OpcaoDeTemplate.Sem);

        TemFiltroDeTemplate = novas.Count > 1;

        // Escolher na caixa recarrega o quadro, e refazer a lista dentro desse
        // mesmo clique faz a caixa perder o texto da escolha: o filtro
        // funcionava, mas o nome sumia do seletor. A lista só é refeita quando
        // o conteúdo mudou de verdade (outro projeto, template aplicado ou
        // desfeito); no clique comum ela fica intacta.
        if (!novas.SequenceEqual(FiltroTemplates))
        {
            _montandoTemplates = true;
            FiltroTemplates.Clear();
            foreach (var o in novas) FiltroTemplates.Add(o);

            // Se o template escolhido deixou de ter tarefas aqui, volta para
            // "Todos" em vez de mostrar quadro vazio.
            TemplateFiltrado = FiltroTemplates.FirstOrDefault(o => o.Id == escolhido) ?? FiltroTemplates[0];
            _montandoTemplates = false;
        }
    }

    public void Carregar()
    {
        using var _ = Registro.Fazendo("quadro de tarefas: carregar");
        Colunas.Clear();

        var filtro = ProjetoFiltrado?.Id ?? Guid.Empty;

        var doQuadro = _repo.ListarTarefasDoQuadro();
        MontarFiltroDeTemplates(doQuadro.Where(d => filtro == Guid.Empty || d.Tarefa.ProjetoId == filtro));
        var modelo = TemplateFiltrado?.Id ?? OpcaoDeTemplate.TodosId;

        // O prazo do cartão vem do mesmo cálculo que desenha o cronograma.
        // É a única forma de as duas telas dizerem a mesma coisa sobre a mesma
        // tarefa sem ninguém precisar gravar nada.
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var plano = Cronograma.Calcular(
            _repo.ListarCronograma().Select(r => r.Tarefa),
            _repo.CarregarCalendario(), hoje);

        // A etiqueta do cartão leva a cor do PROJETO da tarefa.
        var cores = _repo.CoresDosProjetos();
        int CorDe(Guid? projetoId) => projetoId is { } p ? cores.GetValueOrDefault(p) : 0;

        var porColuna = doQuadro
            .Where(d => filtro == Guid.Empty || d.Tarefa.ProjetoId == filtro)
            .Where(d => modelo == OpcaoDeTemplate.TodosId
                        || (modelo == OpcaoDeTemplate.SemId
                            ? d.Tarefa.ModeloOrigemId is null
                            : d.Tarefa.ModeloOrigemId == modelo))
            .Select(d => plano.TryGetValue(d.Tarefa.Id, out var b)
                ? new TarefaViewModel(d, b.Fim, b.Atrasada, CorDe(d.Tarefa.ProjetoId), GravarCorDoProjeto)
                : new TarefaViewModel(d, cor: CorDe(d.Tarefa.ProjetoId), gravarCor: GravarCorDoProjeto))
            .GroupBy(t => t.ColunaId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var contagens = _repo.ListarContagensEmAndamento()
            .GroupBy(q => q.TarefaId)
            .ToDictionary(g => g.Key, g => g.OrderBy(q => q.Inicio).ToList());

        foreach (var c in _repo.ListarColunas())
        {
            var vm = new ColunaViewModel(c.Id, c.Nome, c.Conclui);
            if (porColuna.TryGetValue(c.Id, out var tarefas))
                foreach (var t in tarefas)
                {
                    t.SelecaoMudou = ContarMarcadas;
                    t.AoAlternarTempo = AlternarTempo;
                    t.PodeContar = ColunaDeTrabalho(c.Nome);
                    t.ComentariosNaoLidos = _naoLidas.GetValueOrDefault($"tarefa:{t.Id:D}").Total;

                    if (contagens.TryGetValue(t.Id, out var quem))
                    {
                        t.Contando = [.. quem.Select(q => new ContandoNaTarefa(
                            q.Nome, q.Iniciais,
                            CoresDoAplicativo.Valer(q.Cor, q.MembroId == Guid.Empty ? q.UsuarioId : q.MembroId,
                                                    CoresDoAplicativo.ParaCategorias)))];
                        t.EuContando = quem.Any(q => q.UsuarioId == _usuarioId);
                    }

                    vm.Tarefas.Add(t);
                }
            Colunas.Add(vm);
        }

        TotalAtrasadas = Colunas.SelectMany(c => c.Tarefas).Count(t => t.Atrasada);
        TotalMarcadas = 0;   // os cartões são outros; as marcas de antes não valem
    }

    /// <summary>
    /// Grava a cor do projeto e a repassa aos outros cartões dele que já estão
    /// na tela: se só o cartão clicado mudasse, o quadro ficaria com o mesmo
    /// projeto em duas cores até a próxima recarga.
    /// </summary>
    private void GravarCorDoProjeto(Guid projetoId, int cor)
    {
        _repo.AlterarCorDoProjeto(projetoId, cor);

        foreach (var t in Colunas.SelectMany(c => c.Tarefas).Where(t => t.ProjetoId == projetoId))
            t.Cor = cor;
    }

    // ------------------------------------------------------------ cronômetro

    private static string SemAcento(string texto) =>
        new string(texto.Normalize(System.Text.NormalizationForm.FormD)
                        .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)
                                    != System.Globalization.UnicodeCategory.NonSpacingMark)
                        .ToArray()).Trim().ToLowerInvariant();

    private static bool EhAFazer(string nomeDaColuna) => SemAcento(nomeDaColuna) == "a fazer";
    private static bool EhEmAndamento(string nomeDaColuna) => SemAcento(nomeDaColuna) == "em andamento";

    /// <summary>
    /// O play só existe em "A fazer" e "Em andamento". Quem decide é o NOME da
    /// coluna, e não "não conclui": o escritório pode ter criado colunas suas
    /// (Revisão, Aguardando cliente) em que contar tempo não é o gesto esperado.
    /// </summary>
    private static bool ColunaDeTrabalho(string nomeDaColuna) =>
        EhAFazer(nomeDaColuna) || EhEmAndamento(nomeDaColuna);

    /// <summary>
    /// O play do cartão. Numa tarefa "A fazer" ele move a tarefa para "Em
    /// andamento" NA HORA e inicia a contagem: quem aperta play está dizendo
    /// que começou a trabalhar nela. Se a pessoa já está contando AQUI, o
    /// mesmo botão para a contagem. Iniciar fecha qualquer outro cronômetro
    /// dela (só existe um aberto por pessoa), então não há como contar duas
    /// tarefas ao mesmo tempo.
    /// </summary>
    private async Task AlternarTempo(TarefaViewModel tarefa)
    {
        if (tarefa.EuContando)
        {
            if (_repo.ObterTempoAberto(_usuarioId) is { } aberto)
            {
                _repo.PararTempo(aberto.Registro.Id);
                Verao.App.Tema.Sons.Tocar(Verao.App.Tema.Som.CronometroParar);
            }
        }
        else
        {
            // Já há outra contagem correndo? Trocar para esta fecha aquela, e um
            // toque sem querer num play não pode interromper o trabalho de
            // ninguém em silêncio: pergunta antes, ANTES de mexer em qualquer coisa.
            if (_repo.ObterTempoAberto(_usuarioId) is { } emCurso && emCurso.Registro.TarefaId != tarefa.Id
                && Confirmar is not null
                && !await Confirmar("Já existe uma contagem em andamento",
                        $"Você está contando “{emCurso.TarefaTitulo}” há {RegistroTempo.Formatar(emCurso.Registro.Duracao)}. " +
                        $"Parar essa contagem e começar “{tarefa.Titulo}”? " +
                        "As horas da primeira ficam registradas até agora.",
                        "Trocar"))
                return;

            if (_repo.ObterTempoAberto(_usuarioId) is { } saindo && saindo.Registro.TarefaId != tarefa.Id)
                _repo.PararTempo(saindo.Registro.Id);

            var coluna = Colunas.FirstOrDefault(c => c.Tarefas.Contains(tarefa));
            if (coluna is not null && EhAFazer(coluna.Nome)
                && Colunas.FirstOrDefault(c => EhEmAndamento(c.Nome)) is { } emAndamento)
            {
                _repo.MoverTarefa(tarefa.Id, emAndamento.Id, emAndamento.Conclui);
            }

            // O mesmo local da última vez que a pessoa escolheu na tela de Tempo.
            var presencial = _repo.LerConfig("tempo.ultimo_local", "presencial") != "remoto";
            _repo.IniciarTempo(tarefa.Id, _usuarioId, presencial: presencial);
            Verao.App.Tema.Sons.Tocar(Verao.App.Tema.Som.CronometroIniciar);
        }

        Carregar();
        CronometroMudou?.Invoke();
    }

    // ------------------------------------------------------- apagar em lote

    /// <summary>
    /// No modo de seleção o clique no cartão marca em vez de abrir. É o mesmo
    /// quadro, com outro significado para o clique — por isso o aviso na barra
    /// que aparece no topo enquanto ele está ligado.
    /// </summary>
    [ObservableProperty]
    public partial bool Selecionando { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemMarcadas), nameof(TextoMarcadas))]
    public partial int TotalMarcadas { get; set; }

    public bool TemMarcadas => TotalMarcadas > 0;

    public string TextoMarcadas => TotalMarcadas switch
    {
        0 => "Clique nos cartões que quer apagar",
        1 => "1 tarefa marcada",
        _ => $"{TotalMarcadas} tarefas marcadas"
    };

    [RelayCommand]
    private void AlternarSelecao() => Selecionando = !Selecionando;

    partial void OnSelecionandoChanged(bool value)
    {
        if (!value) DesmarcarTudo();
    }

    public void DesmarcarTudo()
    {
        foreach (var t in Colunas.SelectMany(c => c.Tarefas))
            t.Selecionada = false;

        TotalMarcadas = 0;
    }

    private void ContarMarcadas()
    {
        TotalMarcadas = Colunas.SelectMany(c => c.Tarefas).Count(t => t.Selecionada);

        // O rótulo "Marcar todas / Desmarcar todas" de cada coluna depende
        // das marcas dela.
        foreach (var c in Colunas)
            c.NotificarMarcadas();
    }

    /// <summary>O texto da pergunta de exclusão, com o aviso das horas se houver.</summary>
    public string AvisoDeExclusaoDe(IReadOnlyCollection<Guid> ids) =>
        AvisoDeExclusao.Texto(_repo, ids);

    public IReadOnlyList<TarefaViewModel> Marcadas =>
        Colunas.SelectMany(c => c.Tarefas).Where(t => t.Selecionada).ToList();

    /// <summary>Apaga de uma vez o que está marcado. Quem pergunta é a tela.</summary>
    public void ExcluirMarcadas()
    {
        var ids = Marcadas.Select(t => t.Id).ToList();
        if (ids.Count == 0) return;

        if (Edicao is { } aberta && ids.Contains(aberta.Id))
        {
            aberta.Encerrar();
            Edicao = null;
        }

        foreach (var id in ids)
            _repo.ExcluirTarefa(id);

        Selecionando = false;
        Carregar();
    }

    // ------------------------------------------------------------ painel lateral

    public void AbrirTarefa(TarefaViewModel cartao) => AbrirTarefaPorId(cartao.Id);

    /// <summary>Abre o painel da tarefa. É também por onde o aviso do Windows leva à conversa dela.</summary>
    public void AbrirTarefaPorId(Guid id)
    {
        Edicao?.Encerrar();

        var tarefa = _repo.ObterTarefa(id);
        if (tarefa is null)
        {
            Carregar();
            return;
        }

        // O quadro é recarregado a cada alteração para que o cartão reflita na
        // hora o que foi editado no painel.
        var conversa = _usuarioId == Guid.Empty ? null
            : new ConversaViewModel(_repo, _usuarioId, Verao.Core.Modelos.Conversa.DaTarefa(tarefa.Id),
                "Conversa da tarefa", "Comentários desta tarefa. Todo o escritório lê.");
        Edicao = new EdicaoTarefaViewModel(tarefa, _repo, RecarregarMantendoPainel, Trava, conversa);
        _ = Trava.AbrirAsync(tarefa.Id);
        AoAbrirConversa?.Invoke();
    }

    /// <summary>Uma tarefa foi aberta no painel (e com ela a conversa): a janela principal marca como lida.</summary>
    public Action? AoAbrirConversa { get; set; }

    /// <summary>A conversa que a pessoa está VENDO agora: a do painel da tarefa aberto. Nula se nenhum.</summary>
    public ConversaViewModel? ConversaVisivel => Edicao?.Conversa;

    /// <summary>
    /// Comentários não lidos por tarefa (a chave é "tarefa:&lt;id&gt;"), para o selo no cartão. Guardados aqui porque o
    /// quadro refaz os cartões a cada recarga, e o selo precisa nascer junto.
    /// </summary>
    private Dictionary<string, Verao.Core.Modelos.NaoLidas> _naoLidas = [];

    public void AplicarNaoLidas(Dictionary<string, Verao.Core.Modelos.NaoLidas> contagens)
    {
        _naoLidas = contagens;
        foreach (var coluna in Colunas)
            foreach (var t in coluna.Tarefas)
                t.ComentariosNaoLidos = _naoLidas.GetValueOrDefault($"tarefa:{t.Id:D}").Total;
    }

    public void FecharPainel()
    {
        Edicao?.Encerrar();
        Edicao = null;
        _ = Trava.FecharAsync();
    }

    private void RecarregarMantendoPainel()
    {
        var aberta = Edicao;
        Carregar();
        Edicao = aberta;
    }

    [RelayCommand]
    private void ExcluirTarefaAberta()
    {
        if (Edicao is null)
            return;

        var id = Edicao.Id;
        Edicao.Encerrar();
        Edicao = null;

        _repo.ExcluirTarefa(id);
        Carregar();
    }

    // ---------------------------------------------------------------- subtítulo

    public void ConfirmarSubtitulo()
    {
        EditandoSubtitulo = false;

        var texto = Subtitulo.Trim();
        if (string.IsNullOrEmpty(texto))
        {
            Subtitulo = _repo.LerConfig("tarefas.subtitulo",
                "Quadro Kanban das atividades do escritório.");
            return;
        }

        Subtitulo = texto;
        _repo.GravarConfig("tarefas.subtitulo", texto);
    }

    // ------------------------------------------------------------------ colunas

    [RelayCommand]
    private void AdicionarColuna()
    {
        var id = _repo.CriarColuna("Nova coluna");
        var vm = new ColunaViewModel(id, "Nova coluna", false) { Editando = true };
        Colunas.Add(vm);
    }

    /// <summary>
    /// Grava o nome digitado no cabeçalho da coluna. Enter, Esc e clicar fora
    /// chamam este mesmo caminho — nenhum deles descarta o que foi escrito.
    /// </summary>
    public void ConfirmarNomeColuna(ColunaViewModel coluna)
    {
        coluna.Editando = false;

        var nome = coluna.Nome.Trim();
        if (string.IsNullOrEmpty(nome))
        {
            Carregar();
            return;
        }

        coluna.Nome = nome;
        _repo.RenomearColuna(coluna.Id, nome);
    }

    public int ContarTarefas(ColunaViewModel coluna) =>
        _repo.ContarTarefasDaColuna(coluna.Id);

    public void ExcluirColuna(ColunaViewModel coluna)
    {
        if (_repo.ExcluirColunaSeVazia(coluna.Id))
            Colunas.Remove(coluna);
    }

    // ------------------------------------------------------------------ tarefas

    /// <summary>Cria a tarefa digitada no rodapé da coluna.</summary>
    public void AdicionarTarefa(ColunaViewModel coluna)
    {
        var titulo = coluna.NovaTarefa.Trim();
        if (string.IsNullOrEmpty(titulo))
            return;

        // Se o quadro está filtrado, a tarefa nova já nasce naquele projeto.
        var projeto = ProjetoFiltrado is { } escolhido && escolhido.Id != Guid.Empty
            ? escolhido.Id
            : _repo.ListarProjetos().FirstOrDefault()?.Id;

        _repo.CriarTarefa(titulo, coluna.Id, projeto);
        coluna.NovaTarefa = "";
        Carregar();
    }

    /// <summary>Move um cartão para outra coluna.</summary>
    public void MoverTarefa(TarefaViewModel tarefa, ColunaViewModel destino)
    {
        if (tarefa.ColunaId == destino.Id)
            return;

        _repo.MoverTarefa(tarefa.Id, destino.Id, destino.Conclui);
        if (destino.Conclui) Verao.App.Tema.Sons.Tocar(Verao.App.Tema.Som.TarefaConcluida);

        // Chegar na coluna que conclui marca o checklist inteiro; o painel,
        // se estiver aberto nesta tarefa, precisa mostrar isso.
        if (destino.Conclui && Edicao?.Id == tarefa.Id)
            Edicao.RecarregarChecklist();

        Carregar();
    }

    public void ExcluirTarefa(TarefaViewModel tarefa)
    {
        if (Edicao?.Id == tarefa.Id)
        {
            Edicao.Encerrar();
            Edicao = null;
        }

        _repo.ExcluirTarefa(tarefa.Id);
        Carregar();
    }
}
