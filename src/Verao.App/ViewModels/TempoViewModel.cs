using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>Projeto ou tarefa numa lista de escolha. Id nulo é "todos".</summary>
public sealed record OpcaoTempo(Guid? Id, string Rotulo);

/// <summary>
/// As horas trabalhadas. Duas maneiras de lançar, porque são dois momentos
/// diferentes: o cronômetro, para quem está começando agora, e o lançamento
/// manual, para quem só foi anotar depois.
///
/// As horas são de quem está usando o aplicativo. Não há campo de "responsável"
/// aqui de propósito: lançar hora no nome de outra pessoa é o começo de um
/// relatório em que ninguém confia.
/// </summary>
public partial class TempoViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly Guid _usuarioId;
    private readonly DispatcherTimer _relogio;

    public ObservableCollection<RegistroTempoViewModel> Registros { get; } = [];
    public ObservableCollection<OpcaoTempo> Projetos { get; } = [];
    public ObservableCollection<OpcaoTempo> Tarefas { get; } = [];

    public string[] Periodos { get; } = ["Hoje", "Esta semana", "Este mês", "Tudo"];

    [ObservableProperty]
    public partial string PeriodoEscolhido { get; set; } = "Esta semana";

    [ObservableProperty]
    public partial OpcaoTempo? ProjetoFiltrado { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemRegistros))]
    public partial int Total { get; set; }

    public bool TemRegistros => Total > 0;

    /// <summary>Soma do que está na lista. Ninguém guarda este número.</summary>
    [ObservableProperty]
    public partial string TotalTexto { get; set; } = "0min";

    // --------------------------------------------------------------- cronômetro

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Rodando), nameof(Parado), nameof(PodeIniciar))]
    public partial RegistroTempoViewModel? EmAndamento { get; set; }

    public bool Rodando => EmAndamento is not null;
    public bool Parado => EmAndamento is null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeIniciar))]
    public partial OpcaoTempo? TarefaEscolhida { get; set; }

    public bool PodeIniciar => TarefaEscolhida is not null && EmAndamento is null;

    /// <summary>
    /// O que está escrito no campo do cronômetro. A lista de tarefas cresce com
    /// o escritório, e rolar cento e poucas linhas para achar uma é trabalho
    /// que o computador faz melhor: aqui se digita um pedaço do nome.
    /// </summary>
    [ObservableProperty] public partial string TextoTarefa { get; set; } = "";

    partial void OnTarefaEscolhidaChanged(OpcaoTempo? value)
    {
        var certo = value?.Rotulo ?? "";
        if (!string.Equals(TextoTarefa, certo, StringComparison.Ordinal))
            TextoTarefa = certo;
    }

    /// <summary>
    /// Texto que não virou escolha não vale nada: ao sair do campo, ele volta
    /// a ser a tarefa escolhida — ou fica vazio, se nenhuma foi.
    /// </summary>
    public void ConfirmarTextoTarefa() => TextoTarefa = TarefaEscolhida?.Rotulo ?? "";

    // ---------------------------------------------------------- formulário

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstaEditando))]
    public partial bool FormularioAberto { get; set; }

    /// <summary>A tela não se refaz enquanto alguém digita — o mesmo acordo das
    /// outras: o que chegou do servidor já está no banco e aparece ao fechar.</summary>
    public bool EstaEditando => FormularioAberto;

    [ObservableProperty] public partial OpcaoTempo? TarefaDoFormulario { get; set; }
    [ObservableProperty] public partial DateTime? DataDoFormulario { get; set; } = DateTime.Today;
    [ObservableProperty] public partial string HoraInicio { get; set; } = "09:00";
    [ObservableProperty] public partial string HoraFim { get; set; } = "10:00";
    [ObservableProperty] public partial string DescricaoDoFormulario { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemErro))]
    public partial string Erro { get; set; } = "";

    public bool TemErro => Erro.Length > 0;

    private Guid? _emCorrecao;

    [ObservableProperty]
    public partial string TituloDoFormulario { get; set; } = "NOVO LANÇAMENTO";

    public TempoViewModel(Repositorio repo, Sessao? sessao = null)
    {
        _repo = repo;

        // Sem sessão só existe o pré-visualizador do editor, que abre um banco
        // descartável. O identificador vazio serve para ele e não vai a lugar
        // nenhum: nada sobe sem servidor.
        _usuarioId = sessao?.Usuario?.Id ?? Guid.Empty;

        _relogio = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _relogio.Tick += (_, _) => EmAndamento?.AtualizarDuracao();

        Carregar();
    }

    /// <summary>Leitura pura, como todo carregamento de tela.</summary>
    public void Carregar()
    {
        var (de, ate) = Intervalo();

        MontarEscolhas();

        Registros.Clear();
        var soma = TimeSpan.Zero;

        foreach (var linha in _repo.ListarTempo(de, ate, ProjetoFiltrado?.Id, usuarioId: _usuarioId))
        {
            // O que ainda está correndo mora no cartão do cronômetro, não na
            // lista. Repetido nos dois lugares, o "corrigir" da linha abriria o
            // formulário com um fim que ninguém escolheu — salvar ali pararia o
            // cronômetro sem a pessoa ter pedido.
            if (linha.Registro.EmAndamento) continue;

            Registros.Add(new RegistroTempoViewModel(linha));
            soma += linha.Registro.Duracao;
        }

        Total = Registros.Count;
        TotalTexto = RegistroTempo.Formatar(soma);

        var aberto = _repo.ObterTempoAberto(_usuarioId);
        EmAndamento = aberto is null ? null : new RegistroTempoViewModel(aberto);

        // Só corre quando há o que contar: um timer batendo à toa acorda a
        // máquina uma vez por segundo pelo resto do dia.
        _relogio.IsEnabled = EmAndamento is not null;
    }

    /// <summary>
    /// Refaz as listas de escolha. A de tarefas segue o filtro de projeto: com
    /// o quadro do escritório inteiro, escolher a tarefa certa numa lista de
    /// duzentas é procurar agulha.
    /// </summary>
    private void MontarEscolhas()
    {
        var projetoAtual = ProjetoFiltrado?.Id;
        var tarefaAtual = TarefaEscolhida?.Id;

        Projetos.Clear();
        Projetos.Add(new OpcaoTempo(null, "Todos os projetos"));
        foreach (var p in _repo.ListarProjetos())
            Projetos.Add(new OpcaoTempo(p.Id, p.Codigo.Length > 0 ? $"{p.Codigo} · {p.Nome}" : p.Nome));

        Tarefas.Clear();
        foreach (var t in _repo.ListarTarefasDoQuadro()
                               .Where(t => projetoAtual is null || t.Tarefa.ProjetoId == projetoAtual)
                               .OrderBy(t => t.ProjetoCodigo).ThenBy(t => t.Tarefa.Titulo))
        {
            var prefixo = t.ProjetoCodigo.Length > 0 ? $"{t.ProjetoCodigo} · " : "";
            Tarefas.Add(new OpcaoTempo(t.Tarefa.Id, prefixo + t.Tarefa.Titulo));
        }

        // Repor a escolha na lista recém-criada é troca de objeto, não de
        // vontade da pessoa: recarregar por causa disso seria laço infinito.
        _montando = true;
        ProjetoFiltrado = Projetos.FirstOrDefault(o => o.Id == projetoAtual) ?? Projetos[0];
        _montando = false;

        TarefaEscolhida = Tarefas.FirstOrDefault(o => o.Id == tarefaAtual);
    }

    /// <summary>
    /// A semana começa na segunda, como a semana de trabalho. "Tudo" existe
    /// para rever o que foi lançado meses atrás, sem precisar caçar o mês certo.
    /// </summary>
    private (DateOnly De, DateOnly Ate) Intervalo()
    {
        var hoje = DateOnly.FromDateTime(DateTime.Today);

        return PeriodoEscolhido switch
        {
            "Hoje" => (hoje, hoje),
            "Este mês" => (new DateOnly(hoje.Year, hoje.Month, 1),
                           new DateOnly(hoje.Year, hoje.Month,
                                        DateTime.DaysInMonth(hoje.Year, hoje.Month))),
            "Tudo" => (new DateOnly(2000, 1, 1), hoje.AddYears(1)),
            _ => (hoje.AddDays(-(((int)hoje.DayOfWeek + 6) % 7)),
                  hoje.AddDays(6 - (((int)hoje.DayOfWeek + 6) % 7)))
        };
    }

    partial void OnPeriodoEscolhidoChanged(string value) => Carregar();

    partial void OnProjetoFiltradoChanged(OpcaoTempo? value)
    {
        // Trocar o filtro no meio da montagem das listas chamaria Carregar de
        // dentro de Carregar, e a lista se refaria duas vezes por clique.
        if (_montando) return;
        Carregar();
    }

    private bool _montando;

    // ------------------------------------------------------------- cronômetro

    /// <summary>
    /// Avisa quem desenha a revoada. Sem isto, a andorinha de quem acabou de
    /// dar play só aparecia quando o sincronismo trouxesse novidade — que pode
    /// demorar, e nem acontece com uma ficha aberta noutra tela. O cronômetro
    /// é o indicador mais imediato que o aplicativo tem; ele não pode ser o
    /// último a mostrar o que a própria pessoa acabou de fazer.
    /// </summary>
    public Action? CronometroMudou { get; set; }

    [RelayCommand]
    private void Iniciar()
    {
        if (TarefaEscolhida?.Id is not { } tarefaId) return;

        _repo.IniciarTempo(tarefaId, _usuarioId);
        Carregar();
        CronometroMudou?.Invoke();
    }

    [RelayCommand]
    private void Parar()
    {
        if (EmAndamento is null) return;

        _repo.PararTempo(EmAndamento.Id);
        Carregar();
        CronometroMudou?.Invoke();
    }

    // -------------------------------------------------------- lançamento manual

    [RelayCommand]
    private void NovoLancamento()
    {
        _emCorrecao = null;
        TituloDoFormulario = "NOVO LANÇAMENTO";
        TarefaDoFormulario = TarefaEscolhida ?? Tarefas.FirstOrDefault();
        DataDoFormulario = DateTime.Today;
        HoraInicio = "09:00";
        HoraFim = "10:00";
        DescricaoDoFormulario = "";
        Erro = "";
        FormularioAberto = true;
    }

    [RelayCommand]
    private void Corrigir(RegistroTempoViewModel? linha)
    {
        if (linha is null) return;

        _emCorrecao = linha.Id;
        TituloDoFormulario = "CORRIGIR LANÇAMENTO";
        TarefaDoFormulario = Tarefas.FirstOrDefault(o => o.Id == linha.TarefaId);
        DataDoFormulario = linha.Registro.Inicio.Date;
        HoraInicio = linha.Registro.Inicio.ToString("HH:mm");
        HoraFim = (linha.Registro.Fim ?? DateTime.Now).ToString("HH:mm");
        DescricaoDoFormulario = linha.Descricao;
        Erro = "";
        FormularioAberto = true;
    }

    [RelayCommand]
    private void Cancelar()
    {
        FormularioAberto = false;
        Erro = "";
        _emCorrecao = null;
    }

    [RelayCommand]
    private void Salvar()
    {
        if (TarefaDoFormulario?.Id is not { } tarefaId)
        {
            Erro = "Escolha a tarefa.";
            return;
        }

        if (DataDoFormulario is not { } dia)
        {
            Erro = "Escolha o dia.";
            return;
        }

        if (!TentarHora(HoraInicio, out var inicio) || !TentarHora(HoraFim, out var fim))
        {
            Erro = "Hora em formato não reconhecido. Use 9:30 ou 09:30.";
            return;
        }

        var comeco = dia.Date + inicio;
        var termino = dia.Date + fim;

        // Quem começa às 22h e para às 2h trabalhou madrugada adentro, não
        // vinte horas para trás.
        if (termino < comeco) termino = termino.AddDays(1);

        if (termino == comeco)
        {
            Erro = "O fim precisa ser depois do início.";
            return;
        }

        if (_emCorrecao is { } id)
            _repo.AtualizarTempo(id, tarefaId, comeco, termino, DescricaoDoFormulario.Trim());
        else
            _repo.LancarTempo(tarefaId, _usuarioId, comeco, termino, DescricaoDoFormulario.Trim());

        FormularioAberto = false;
        _emCorrecao = null;
        Erro = "";
        Carregar();
    }

    public void Excluir(Guid id)
    {
        _repo.ExcluirTempo(id);
        Carregar();
    }

    /// <summary>
    /// Aceita "9", "9:30", "09h30" e "0930". Recusar o que a pessoa digitou por
    /// causa dos dois pontos seria implicância, não validação.
    /// </summary>
    private static bool TentarHora(string texto, out TimeSpan hora)
    {
        hora = TimeSpan.Zero;
        var limpo = texto.Trim().Replace('h', ':').Replace('.', ':').TrimEnd(':');
        if (limpo.Length == 0) return false;

        if (!limpo.Contains(':'))
            limpo = limpo.Length <= 2 ? $"{limpo}:00"
                                      : $"{limpo[..^2]}:{limpo[^2..]}";

        var partes = limpo.Split(':');
        if (partes.Length != 2) return false;

        if (!int.TryParse(partes[0], NumberStyles.None, CultureInfo.InvariantCulture, out var h) ||
            !int.TryParse(partes[1], NumberStyles.None, CultureInfo.InvariantCulture, out var m))
            return false;

        if (h > 23 || m > 59) return false;

        hora = new TimeSpan(h, m, 0);
        return true;
    }
}
