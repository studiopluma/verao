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

/// <summary>Um dia da visão "Por dia": quanto se trabalhou e como se divide (por pessoa ou por projeto).</summary>
public sealed record LinhaDoDia(string Dia, string Total, string Detalhe, string Contagem);

/// <summary>Uma pessoa na lista do filtro (só o administrador vê). Id nulo é "Todos".</summary>
public sealed record OpcaoPessoa(Guid? UsuarioId, string Rotulo, int Cor);

/// <summary>
/// As horas trabalhadas. Duas maneiras de lançar, porque são dois momentos
/// diferentes: o cronômetro, para quem está começando agora, e o lançamento
/// manual, para quem só foi anotar depois.
///
/// As horas que se LANÇAM são de quem está usando o aplicativo. Não há campo de
/// "responsável" aqui de propósito: lançar hora no nome de outra pessoa é o
/// começo de um relatório em que ninguém confia.
///
/// O administrador, porém, também VÊ as horas da equipe: escolhe uma pessoa no
/// filtro, ou "Todos" — e na visão de todos o gráfico vira comparativo (barras
/// por projeto, uma linha por pessoa). Isto é uma questão de tela: as horas de
/// todos já estão no espelho de todos (a política do servidor deixa o
/// escritório inteiro ler <c>registro_tempo</c>), então quem não administra
/// simplesmente não tem o filtro.
/// </summary>
public partial class TempoViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly Guid _usuarioId;
    private readonly DispatcherTimer _relogio;

    /// <summary>Só administrador enxerga as horas dos outros e tem o filtro de pessoa.</summary>
    public bool EhAdministrador { get; }

    /// <summary>
    /// Lançar hora à mão e gravar dia, início e fim direto são de administrador (o
    /// servidor também recusa: servidor/46_bloqueio_lancamento_de_horas.sql). Quem não
    /// é administrador, ao corrigir uma hora sua, muda a tarefa, a descrição e o local
    /// na hora, e o dia e o horário viram um PEDIDO que um administrador aprova ou
    /// recusa (<see cref="SalvarComoPedido"/>).
    /// </summary>
    public bool PodeEditarHorarios => EhAdministrador;

    /// <summary>Chamado pelo menu: leva à tela de Solicitações.</summary>
    public Action? AbrirSolicitacoes { get; set; }

    [RelayCommand]
    private void IrParaSolicitacoes() => AbrirSolicitacoes?.Invoke();

    /// <summary>Quantos pedidos de correção esperam decisão; só o administrador vê o aviso.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemSolicitacoesPendentes), nameof(SolicitacoesPendentesTexto))]
    public partial int SolicitacoesPendentes { get; set; }

    public bool TemSolicitacoesPendentes => EhAdministrador && SolicitacoesPendentes > 0;

    public string SolicitacoesPendentesTexto => SolicitacoesPendentes == 1
        ? "1 pedido de correção de horário aguardando você · abrir"
        : $"{SolicitacoesPendentes} pedidos de correção de horário aguardando você · abrir";

    /// <summary>O que aconteceu com o último pedido que a pessoa fez.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemRecado))]
    public partial string Recado { get; set; } = "";

    public bool TemRecado => Recado.Length > 0;

    /// <summary>Por que a pessoa pede a correção (opcional): o administrador lê ao decidir.</summary>
    [ObservableProperty] public partial string MotivoDoPedido { get; set; } = "";

    /// <summary>De quem é a hora que o administrador está lançando.</summary>
    public ObservableCollection<OpcaoPessoa> PessoasDoFormulario { get; } = [];

    [ObservableProperty] public partial OpcaoPessoa? PessoaDoFormulario { get; set; }

    /// <summary>O seletor "de quem é a hora" só existe para o administrador, num lançamento novo.</summary>
    [ObservableProperty] public partial bool EscolhendoPessoa { get; set; }

    /// <summary>O horário que a hora tinha ao abrir a correção: só vira pedido o que mudou de verdade.</summary>
    private (DateTime Inicio, DateTime? Fim)? _horarioOriginal;

    /// <summary>O que a lista vazia sugere: o "+ lançamento" só existe para quem pode usá-lo.</summary>
    public string DicaDaListaVazia => EhAdministrador
        ? "Inicie o cronômetro numa tarefa ou use “+ lançamento” para anotar o que já foi feito."
        : "Inicie o cronômetro numa tarefa para começar a contar.";

    public ObservableCollection<OpcaoPessoa> Pessoas { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VisaoTodos), nameof(TituloDoGrafico))]
    public partial OpcaoPessoa? PessoaFiltrada { get; set; }

    /// <summary>Administrador olhando "Todos": o gráfico vira o comparativo e a lista ganha a coluna da pessoa.</summary>
    public bool VisaoTodos => EhAdministrador && PessoaFiltrada is { UsuarioId: null };

    /// <summary>Quem a tela está mostrando: nulo é a equipe inteira.</summary>
    private Guid? PessoaDaTela =>
        !EhAdministrador ? _usuarioId
        : PessoaFiltrada is { } p ? p.UsuarioId
        : _usuarioId;

    partial void OnPessoaFiltradaChanged(OpcaoPessoa? value)
    {
        if (_montando) return;
        Carregar();
    }

    public ObservableCollection<RegistroTempoViewModel> Registros { get; } = [];
    public ObservableCollection<OpcaoTempo> Projetos { get; } = [];
    public ObservableCollection<OpcaoTempo> Tarefas { get; } = [];

    private static readonly string[] DiaDaSemana =
        ["domingo", "segunda", "terça", "quarta", "quinta", "sexta", "sábado"];

    private static readonly string[] Meses =
        ["janeiro", "fevereiro", "março", "abril", "maio", "junho",
         "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];

    // ------------------------------------------------------------------ período
    // O mesmo seletor do Entradas/Saídas: semana, mês, ano ou um intervalo
    // escolhido no calendário. O período decide a lista, o gráfico e a pizza.

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModoSemana), nameof(ModoMes), nameof(ModoAno), nameof(ModoLivre),
                              nameof(ModoDia), nameof(ModoNavegavel), nameof(AtualTexto),
                              nameof(VerResumo), nameof(TituloDoGrafico), nameof(LegendaDasBarras))]
    public partial ModoPeriodo Modo { get; set; } = ModoPeriodo.Semana;

    /// <summary>Uma data qualquer dentro do período, para as setas andarem a partir dela.</summary>
    [ObservableProperty] public partial DateTime Referencia { get; set; } = DateTime.Today;

    /// <summary>As duas pontas do intervalo livre, escolhidas no calendário.</summary>
    [ObservableProperty] public partial DateTime? De { get; set; }
    [ObservableProperty] public partial DateTime? Ate { get; set; }

    [ObservableProperty] public partial string PeriodoTexto { get; set; } = "";

    public bool ModoSemana => Modo == ModoPeriodo.Semana;
    public bool ModoMes => Modo == ModoPeriodo.Mes;
    public bool ModoAno => Modo == ModoPeriodo.Ano;
    public bool ModoLivre => Modo == ModoPeriodo.Livre;

    /// <summary>
    /// Um dia por vez, hora a hora: as setas andam de dia em dia e o gráfico
    /// mostra o dia por dentro (uma barra por hora do relógio), em vez de um
    /// ponto no meio de um período.
    /// </summary>
    public bool ModoDia => Modo == ModoPeriodo.Dia;

    /// <summary>Semana, mês e ano têm setas e "esta semana/mês/ano"; o intervalo livre tem calendário.</summary>
    public bool ModoNavegavel => Modo != ModoPeriodo.Livre;

    public string AtualTexto => Modo switch
    {
        ModoPeriodo.Dia => "Hoje",
        ModoPeriodo.Semana => "Esta semana",
        ModoPeriodo.Ano => "Este ano",
        _ => "Este mês"
    };

    partial void OnModoChanged(ModoPeriodo value) => Carregar();
    partial void OnReferenciaChanged(DateTime value) => Carregar();
    partial void OnDeChanged(DateTime? value) { if (Modo == ModoPeriodo.Livre) Carregar(); }
    partial void OnAteChanged(DateTime? value) { if (Modo == ModoPeriodo.Livre) Carregar(); }

    [RelayCommand]
    private void DefinirModo(string qual)
    {
        var novo = qual switch
        {
            "mes" => ModoPeriodo.Mes,
            "ano" => ModoPeriodo.Ano,
            "livre" => ModoPeriodo.Livre,
            "dia" => ModoPeriodo.Dia,
            _ => ModoPeriodo.Semana
        };

        // Ao abrir o intervalo livre pela primeira vez, ele já vem com o
        // período que se estava olhando — é de onde a pessoa vai querer ajustar.
        if (novo == ModoPeriodo.Livre && De is null)
        {
            var (de, ate) = Intervalo();
            De = de;
            Ate = ate;
        }

        Modo = novo;
    }

    [RelayCommand] private void Anterior() => Referencia = Andar(-1);
    [RelayCommand] private void Seguinte() => Referencia = Andar(1);
    [RelayCommand] private void Atual() => Referencia = DateTime.Today;

    private DateTime Andar(int passo) => Modo switch
    {
        ModoPeriodo.Dia => Referencia.AddDays(passo),
        ModoPeriodo.Semana => Referencia.AddDays(7 * passo),
        ModoPeriodo.Ano => Referencia.AddYears(passo),
        _ => Referencia.AddMonths(passo)
    };

    /// <summary>A semana vai de segunda a domingo: é a semana de trabalho de um escritório.</summary>
    private (DateTime De, DateTime Ate) Intervalo()
    {
        var r = Referencia.Date;

        switch (Modo)
        {
            case ModoPeriodo.Dia:
                return (r, r);

            case ModoPeriodo.Semana:
                var segunda = r.AddDays(-(((int)r.DayOfWeek + 6) % 7));
                return (segunda, segunda.AddDays(6));

            case ModoPeriodo.Ano:
                return (new DateTime(r.Year, 1, 1), new DateTime(r.Year, 12, 31));

            case ModoPeriodo.Livre:
                var de = (De ?? r).Date;
                var ate = (Ate ?? de).Date;
                return ate < de ? (ate, de) : (de, ate);

            default:
                var primeiro = new DateTime(r.Year, r.Month, 1);
                return (primeiro, primeiro.AddMonths(1).AddDays(-1));
        }
    }

    private string DescreverPeriodo(DateTime de, DateTime ate) => Modo switch
    {
        ModoPeriodo.Dia => $"{DiaDaSemana[(int)de.DayOfWeek]}, {de:dd/MM/yyyy}",
        ModoPeriodo.Semana => $"{de:dd/MM} a {ate:dd/MM/yyyy}",
        ModoPeriodo.Ano => $"{de.Year}",
        ModoPeriodo.Livre => $"{de:dd/MM/yyyy} a {ate:dd/MM/yyyy}",
        _ => $"{Meses[de.Month - 1]} de {de.Year}"
    };

    // ------------------------------------------------------------ dia a dia

    /// <summary>
    /// A lista mostra cada lançamento; "Por dia" mostra um dia por linha, com o
    /// total e como ele se divide. Quem quer saber "quanto trabalhei na
    /// terça?" não precisa somar as linhas de cabeça.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VerResumo), nameof(VerLista))]
    public partial bool VerPorDia { get; set; }

    /// <summary>
    /// O resumo (um dia por linha) só faz sentido quando o período tem mais de
    /// um dia; no modo "Dia" já se está olhando um dia só, e a lista dos
    /// lançamentos dele é o que se quer.
    /// </summary>
    public bool VerResumo => VerPorDia && !ModoDia;

    public bool VerLista => !VerResumo;

    [ObservableProperty] public partial IReadOnlyList<LinhaDoDia> ResumoDosDias { get; set; } = [];

    [RelayCommand]
    private void DefinirVisao(string qual) => VerPorDia = qual == "dia";

    // ----------------------------------------------------- gráfico e pizza

    [ObservableProperty] public partial IReadOnlyList<DiaDeHoras> Dias { get; set; } = [];

    /// <summary>As barras são horas do relógio (modo "Dia"), e não dias.</summary>
    [ObservableProperty] public partial bool GraficoPorHora { get; set; }

    /// <summary>O título do cartão do gráfico, que muda com o que ele mostra.</summary>
    public string TituloDoGrafico =>
        ModoDia ? "Horas ao longo do dia" : VisaoTodos ? "Horas da equipe" : "Horas por dia";

    /// <summary>A legenda das barras (uma pessoa só).</summary>
    public string LegendaDasBarras => ModoDia ? "Horas em cada hora do relógio" : "Horas no dia";

    /// <summary>Uma linha por pessoa — só na visão de todos.</summary>
    [ObservableProperty] public partial IReadOnlyList<LinhaDePessoa> LinhasDePessoas { get; set; } = [];

    /// <summary>As legendas do gráfico comparativo: as pessoas (linhas) e os projetos (barras).</summary>
    [ObservableProperty] public partial IReadOnlyList<LegendaLinha> LegendaPessoas { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<LegendaLinha> LegendaProjetos { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<FatiaDeCategoria> Fatias { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<LegendaLinha> Legenda { get; set; } = [];

    /// <summary>O total de horas, escrito no meio da pizza.</summary>
    [ObservableProperty] public partial string TotalPizzaTexto { get; set; } = "";

    /// <summary>"3 de 7", "12 de 30": em quantos dias do período houve hora lançada.</summary>
    [ObservableProperty] public partial string DiasTrabalhadosTexto { get; set; } = "0";

    /// <summary>Horas por dia em que houve trabalho — dia parado não puxa a média para baixo.</summary>
    [ObservableProperty] public partial string MediaPorDiaTexto { get; set; } = "0min";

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
    [ObservableProperty] public partial bool PresencialDoFormulario { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemErro))]
    public partial string Erro { get; set; } = "";

    public bool TemErro => Erro.Length > 0;

    private Guid? _emCorrecao;

    /// <summary>
    /// Corrigindo o que ainda está correndo: não há fim para editar — o
    /// cronômetro segue contando e quem fecha o registro é o "Parar".
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrarFim))]
    public partial bool CorrigindoEmAndamento { get; set; }

    public bool MostrarFim => !CorrigindoEmAndamento;

    [ObservableProperty]
    public partial string TituloDoFormulario { get; set; } = "NOVO LANÇAMENTO";

    /// <param name="administrador">
    /// Só para o pré-visualizador e os testes, que não têm sessão: força o modo
    /// administrador. Com sessão, quem diz é o perfil do servidor.
    /// </param>
    /// <param name="usuario">Idem: quem está usando, para o pré-visualizador e os testes.</param>
    public TempoViewModel(Repositorio repo, Sessao? sessao = null, bool? administrador = null, Guid? usuario = null)
    {
        _repo = repo;
        EhAdministrador = administrador ?? sessao?.EhAdministrador ?? false;

        // Sem sessão só existe o pré-visualizador do editor, que abre um banco
        // descartável. O identificador vazio serve para ele e não vai a lugar
        // nenhum: nada sobe sem servidor.
        _usuarioId = sessao?.Usuario?.Id ?? usuario ?? Guid.Empty;

        _relogio = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _relogio.Tick += (_, _) =>
        {
            EmAndamento?.AtualizarDuracao();
            AtualizarSemana();
        };

        Presencial = repo.LerConfig(ChaveLocal, "presencial") != "remoto";

        Carregar();
    }

    /// <summary>Leitura pura, como todo carregamento de tela.</summary>
    public void Carregar()
    {
        using var _ = Registro.Fazendo("tela de Tempo: carregar");
        var (de, ate) = Intervalo();

        MontarEscolhas();

        Registros.Clear();
        var soma = TimeSpan.Zero;

        var pessoas = _repo.ListarPessoasComLogin().ToDictionary(p => p.UsuarioId);

        PessoaDoRegistro Quem(Guid usuario)
        {
            if (pessoas.TryGetValue(usuario, out var p))
                return new PessoaDoRegistro(p.Nome, p.Iniciais, p.Cor);

            // Conta sem ficha na Equipe: não há nome nem cor de verdade.
            var nome = usuario == _usuarioId ? "Você" : "Alguém do escritório";
            return new PessoaDoRegistro(nome, Repositorio.Iniciais(nome),
                                        CoresDoAplicativo.Automatica(usuario, CoresDoAplicativo.ParaCategorias));
        }

        var coresDosProjetos = _repo.CoresDosProjetos();
        var feitos = new List<(Repositorio.RegistroNaLista Linha, PessoaDoRegistro Quem)>();
        var comPedido = _usuarioId == Guid.Empty ? [] : _repo.RegistrosComPedidoPendente(_usuarioId);
        SolicitacoesPendentes = EhAdministrador ? _repo.ContarSolicitacoesPendentes() : 0;

        foreach (var linha in _repo.ListarTempo(DateOnly.FromDateTime(de), DateOnly.FromDateTime(ate),
                                                ProjetoFiltrado?.Id, usuarioId: PessoaDaTela))
        {
            // O que ainda está correndo mora no cartão do cronômetro, não na
            // lista. Repetido nos dois lugares, o "corrigir" da linha abriria o
            // formulário com um fim que ninguém escolheu — salvar ali pararia o
            // cronômetro sem a pessoa ter pedido. Pelo mesmo motivo ele não
            // entra no gráfico nem na pizza: entra quando for parado.
            if (linha.Registro.EmAndamento) continue;

            var quem = Quem(linha.Registro.UsuarioId);
            feitos.Add((linha, quem));

            Registros.Add(new RegistroTempoViewModel(linha)
            {
                Pessoa = quem.Nome,
                PessoaIniciais = quem.Iniciais,
                PessoaCor = quem.Cor,
                Meu = linha.Registro.UsuarioId == _usuarioId,
                PodeMexer = EhAdministrador || linha.Registro.UsuarioId == _usuarioId,
                PedidoPendente = comPedido.Contains(linha.Registro.Id)
            });
            soma += linha.Registro.Duracao;
        }

        Total = Registros.Count;
        TotalTexto = RegistroTempo.Formatar(soma);
        MontarGraficos(de, ate, soma, feitos.Select(f => (f.Linha, f.Quem)).ToList(), coresDosProjetos);
        PeriodoTexto = DescreverPeriodo(de, ate);

        var aberto = _repo.ObterTempoAberto(_usuarioId);
        var info = _repo.ContadorDeDinheiroLigado && aberto is not null
            ? _repo.ObterInfoCronometro(_usuarioId, aberto.Registro.Presencial)
            : null;
        EmAndamento = aberto is null ? null : new RegistroTempoViewModel(aberto, info);

        // Só corre quando há o que contar: um timer batendo à toa acorda a
        // máquina uma vez por segundo pelo resto do dia.
        _relogio.IsEnabled = EmAndamento is not null;

        _semana = _usuarioId == Guid.Empty
            ? null
            : _repo.ObterSemanaDeHoras(_usuarioId, DateOnly.FromDateTime(DateTime.Today));
        AtualizarSemana();
    }

    // ------------------------------------------------------ horas da semana

    /// <summary>
    /// O retrato da semana SEM o que está correndo agora: é lido do banco uma vez,
    /// ao carregar. O que o cronômetro em andamento soma entra a cada tique, na
    /// conta de <see cref="AtualizarSemana"/> — reler o histórico inteiro a cada
    /// segundo seria caro por causa de um número que só muda no próximo.
    /// </summary>
    private Repositorio.SemanaDeHoras? _semana;

    [ObservableProperty] public partial bool TemSemana { get; set; }
    // A caixa ao lado do gráfico de barras: a meta, o que já valeu para ela, o que
    // falta e as extras feitas (elas não entram na meta).
    [ObservableProperty] public partial string SemanaMetaValor { get; set; } = "";
    [ObservableProperty] public partial string SemanaTotalValor { get; set; } = "";
    [ObservableProperty] public partial string SemanaFaltaRotulo { get; set; } = "FALTAM";
    [ObservableProperty] public partial string SemanaFaltaValor { get; set; } = "";
    [ObservableProperty] public partial string SemanaExtraValor { get; set; } = "";
    [ObservableProperty] public partial double SemanaProgresso { get; set; }
    [ObservableProperty] public partial bool SemanaCumprida { get; set; }

    // A meta é editável na própria caixa. O texto digitado fica separado do valor mostrado: quem
    // digita "3" a caminho de "36" não pode ver a conta mudar a cada tecla, só ao confirmar.
    [ObservableProperty] public partial string SemanaMetaEdicao { get; set; } = "";
    [ObservableProperty] public partial string SemanaMetaDica { get; set; } = "";
    [ObservableProperty] public partial string SemanaMetaRecado { get; set; } = "";
    [ObservableProperty] public partial string SemanaMetaExplicacao { get; set; } = "";
    public bool SemanaTemRecado => SemanaMetaRecado.Length > 0;
    partial void OnSemanaMetaRecadoChanged(string value) => OnPropertyChanged(nameof(SemanaTemRecado));
    [ObservableProperty] public partial bool SemanaMetaPersonalizada { get; set; }

    /// <summary>36 → "36h"; 36,5 → "36h30". É o mesmo formato que o campo aceita de volta.</summary>
    private static string HorasCurtas(double horas)
    {
        var minutos = (int)Math.Round(horas * 60);
        return minutos % 60 == 0 ? $"{minutos / 60}h" : $"{minutos / 60}h{minutos % 60:00}";
    }

    private void AtualizarSemana()
    {
        if (_semana is not { } s)
        {
            TemSemana = false;
            return;
        }

        // Todas as horas da semana, mais o que está correndo agora. Não há divisão em "normal" e
        // "extra" aqui: a hora extra é do banco de horas MENSAL e só se apura no fim do mês.
        var feita = s.Feita;
        if (EmAndamento is { } rodando)
            feita += rodando.Registro.Duracao.TotalHours;

        var falta = Math.Max(s.Meta - feita, 0);
        var alem = Math.Max(feita - s.Meta, 0);
        SemanaCumprida = falta < 0.01;
        static string H(double horas) => RegistroTempo.Formatar(TimeSpan.FromHours(horas));

        SemanaMetaValor = H(s.Meta);
        SemanaTotalValor = H(feita);
        SemanaFaltaRotulo = SemanaCumprida ? "META" : "FALTAM";
        SemanaFaltaValor = SemanaCumprida ? "cumprida" : H(falta);
        SemanaExtraValor = H(alem);
        SemanaProgresso = s.Meta > 0 ? Math.Min(feita / s.Meta, 1) : 1;
        SemanaMetaPersonalizada = s.Personalizada;
        SemanaMetaDica = $"Sugerida {HorasCurtas(s.Sugerida)} · máx. {HorasCurtas(s.Maximo)}";
        SemanaMetaExplicacao = s.Maximo - s.Sugerida > 0.01
            ? $"A meta vale só esta semana. Pode ir até {HorasCurtas(s.Maximo)}: a sugerida mais o que ficou devendo nas semanas anteriores do mês. Não afeta o Salário."
            : "A meta vale só esta semana e não pode passar da sugerida (nada ficou devendo nas semanas anteriores do mês). Não afeta o Salário.";

        // Não sobrescreve o que a pessoa está digitando: o tique do cronômetro chega a cada segundo.
        if (!_editandoMeta) SemanaMetaEdicao = HorasCurtas(s.Meta);
        TemSemana = true;
    }

    private bool _editandoMeta;

    /// <summary>A pessoa começou a digitar na caixa da meta: os tiques do cronômetro deixam o texto em paz.</summary>
    public void ComecarEdicaoDaMeta() => _editandoMeta = true;

    /// <summary>Confirma o que foi digitado (Enter ou sair do campo). Inválido ou acima do máximo: avisa e não grava.</summary>
    [RelayCommand]
    private void ConfirmarMeta()
    {
        _editandoMeta = false;
        SemanaMetaRecado = "";
        if (_semana is not { } s || _usuarioId == Guid.Empty) return;

        var digitado = Verao.Core.MetaPessoal.Ler(SemanaMetaEdicao);
        if (digitado is null)
        {
            SemanaMetaRecado = "Não entendi. Use, por exemplo, 36, 36,5 ou 36h30.";
            SemanaMetaEdicao = HorasCurtas(s.Meta);
            return;
        }

        if (digitado.Value > s.Maximo + 0.001)
        {
            SemanaMetaRecado = $"O máximo desta semana é {HorasCurtas(s.Maximo)}.";
            SemanaMetaEdicao = HorasCurtas(s.Meta);
            return;
        }

        // Digitar a própria sugestão é voltar a ela: não vira "personalizada" à toa.
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        _repo.DefinirMetaDaSemana(_usuarioId, Math.Abs(digitado.Value - s.Sugerida) < 0.001 ? null : digitado.Value, hoje);
        _semana = _repo.ObterSemanaDeHoras(_usuarioId, hoje);
        AtualizarSemana();
    }

    [RelayCommand]
    private void VoltarMetaSugerida()
    {
        _editandoMeta = false;
        SemanaMetaRecado = "";
        if (_usuarioId == Guid.Empty) return;

        var hoje = DateOnly.FromDateTime(DateTime.Today);
        _repo.DefinirMetaDaSemana(_usuarioId, null, hoje);
        _semana = _repo.ObterSemanaDeHoras(_usuarioId, hoje);
        AtualizarSemana();
    }

    private readonly record struct PessoaDoRegistro(string Nome, string Iniciais, int Cor);

    /// <summary>
    /// O gráfico de dias e a pizza de tarefas saem do MESMO recorte da lista:
    /// o que está na tela soma o que está no gráfico. A cor de cada fatia é a
    /// cor da tarefa — a mesma da etiqueta do cartão no quadro.
    ///
    /// Na visão de todos o gráfico muda de natureza: a barra de cada dia é a
    /// soma da equipe dividida por projeto (cada um na sua cor), e há uma linha
    /// por pessoa. Na visão de uma pessoa só, barras lisas e nenhuma linha.
    /// </summary>
    private void MontarGraficos(DateTime de, DateTime ate, TimeSpan soma,
        List<(Repositorio.RegistroNaLista Linha, PessoaDoRegistro Quem)> feitos,
        Dictionary<Guid, int> coresDosProjetos)
    {
        (string Nome, int Cor) Projeto(Repositorio.RegistroNaLista l) =>
            l.ProjetoId is { } id
                ? (l.ProjetoCodigo.Length > 0 ? l.ProjetoCodigo : l.ProjetoNome,
                   CoresDoAplicativo.Valer(coresDosProjetos.GetValueOrDefault(id), id))
                : ("Sem projeto", 0);

        var comProjeto = feitos.Select(f =>
        {
            var (nome, cor) = Projeto(f.Linha);
            return (f.Linha.Registro.Inicio, f.Linha.Registro.Duracao, f.Linha.ProjetoId ?? Guid.Empty, nome, cor);
        }).ToList();
        var comPessoa = feitos.Select(f =>
            (f.Linha.Registro.Inicio, f.Linha.Registro.Duracao, f.Linha.Registro.UsuarioId, f.Quem.Nome, f.Quem.Cor)).ToList();

        GraficoPorHora = ModoDia;

        if (ModoDia)
        {
            // Um dia só: o gráfico mostra o dia por dentro, uma barra por hora.
            var (primeira, ultima) = HorasDoPeriodo.Faixa(feitos.Select(f => (f.Linha.Registro.Inicio, f.Linha.Registro.Duracao)), de);
            Dias = HorasDoPeriodo.PorHora(comProjeto, de, primeira, ultima, partes: VisaoTodos);
            LinhasDePessoas = VisaoTodos ? HorasDoPeriodo.PorPessoaPorHora(comPessoa, de, primeira, ultima) : [];
        }
        else if (VisaoTodos)
        {
            Dias = HorasDoPeriodo.PorDiaEProjeto(comProjeto, de, ate);
            LinhasDePessoas = HorasDoPeriodo.PorPessoa(comPessoa, de, ate);
        }
        else
        {
            Dias = HorasDoPeriodo.PorDia(feitos.Select(f => (f.Linha.Registro.Inicio, f.Linha.Registro.Duracao)), de, ate);
            LinhasDePessoas = [];
        }

        if (VisaoTodos)
        {
            LegendaPessoas = [.. HorasDoPeriodo.PorPessoa(comPessoa, de, ate).Select(l => new LegendaLinha(
                l.Nome, l.Cor, RegistroTempo.Formatar(TimeSpan.FromHours(l.Total)), ""))];

            LegendaProjetos = [.. feitos
                .GroupBy(f => f.Linha.ProjetoId ?? Guid.Empty)
                .Select(g => (Projeto: Projeto(g.First().Linha), Horas: g.Sum(f => f.Linha.Registro.Duracao.TotalHours)))
                .OrderByDescending(g => g.Horas)
                .Select(g => new LegendaLinha(g.Projeto.Nome, g.Projeto.Cor,
                    RegistroTempo.Formatar(TimeSpan.FromHours(g.Horas)), ""))];
        }
        else
        {
            LegendaPessoas = [];
            LegendaProjetos = [];
        }

        // Um dia por linha, do mais recente para o mais antigo. Na visão de todos
        // o detalhe é por PESSOA (é o que se quer comparar); na de uma pessoa só,
        // por PROJETO.
        ResumoDosDias = [.. feitos
            .GroupBy(f => f.Linha.Registro.Inicio.Date)
            .OrderByDescending(g => g.Key)
            .Select(g =>
            {
                var total = g.Sum(f => f.Linha.Registro.Duracao.TotalHours);
                var partes = VisaoTodos
                    ? g.GroupBy(f => f.Quem.Nome).Select(x => (Nome: x.Key, Horas: x.Sum(f => f.Linha.Registro.Duracao.TotalHours)))
                    : g.GroupBy(f => Projeto(f.Linha).Nome).Select(x => (Nome: x.Key, Horas: x.Sum(f => f.Linha.Registro.Duracao.TotalHours)));

                return new LinhaDoDia(
                    g.Key.ToString("ddd, dd/MM"),
                    RegistroTempo.Formatar(TimeSpan.FromHours(total)),
                    string.Join(" · ", partes.OrderByDescending(x => x.Horas)
                        .Select(x => $"{x.Nome} {RegistroTempo.Formatar(TimeSpan.FromHours(x.Horas))}")),
                    g.Count() == 1 ? "1 lançamento" : $"{g.Count()} lançamentos");
            })];

        var cores = _repo.CoresDasTarefas();
        Fatias = HorasDoPeriodo.PorTarefa(Registros.Select(r => (
            r.TarefaId,
            r.TemCodigo ? $"{r.Codigo} · {r.Tarefa}" : r.Tarefa,
            r.TarefaId == Guid.Empty ? 0 : CoresDoAplicativo.Valer(cores.GetValueOrDefault(r.TarefaId), r.TarefaId),
            r.Registro.Duracao.TotalHours)));

        Legenda = [.. Fatias.Select(f => new LegendaLinha(f.Nome, f.Cor,
            RegistroTempo.Formatar(TimeSpan.FromHours(f.Valor)),
            Numeros.ComVirgula(f.Percentual * 100, 1) + "%"))];

        TotalPizzaTexto = RegistroTempo.Formatar(soma);

        // As contas do cabeçalho são por DIA, mesmo quando o gráfico está hora a hora.
        var porDia = HorasDoPeriodo.PorDia(feitos.Select(f => (f.Linha.Registro.Inicio, f.Linha.Registro.Duracao)), de, ate);
        var comHora = porDia.Count(d => d.Horas > 0);
        DiasTrabalhadosTexto = comHora == 0 ? "0" : $"{comHora} de {porDia.Count}";
        MediaPorDiaTexto = comHora == 0
            ? "0min"
            : RegistroTempo.Formatar(TimeSpan.FromHours(porDia.Sum(d => d.Horas) / comHora));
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

        var pessoaAtual = PessoaFiltrada?.UsuarioId;
        var primeiraVez = PessoaFiltrada is null;

        // Refazer as listas faz as caixas de escolha zerarem a seleção por
        // baixo dos panos; sem isto cada limpeza chamaria Carregar de dentro de
        // Carregar.
        _montando = true;

        if (EhAdministrador)
        {
            Pessoas.Clear();
            Pessoas.Add(new OpcaoPessoa(null, "Todos", 0));
            foreach (var p in _repo.ListarPessoasComLogin())
                Pessoas.Add(new OpcaoPessoa(p.UsuarioId,
                    p.UsuarioId == _usuarioId ? $"{p.Nome} (você)" : p.Nome, p.Cor));
        }

        if (EhAdministrador)
        {
            // Quem pode receber uma hora lançada à mão: cada pessoa com login e, se o
            // próprio administrador não tem ficha na Equipe, ele mesmo. A escolha feita
            // com o formulário aberto sobrevive à lista se refazendo no sincronismo.
            var donoAtual = PessoaDoFormulario?.UsuarioId;
            PessoasDoFormulario.Clear();
            foreach (var p in Pessoas.Where(o => o.UsuarioId is not null))
                PessoasDoFormulario.Add(p);
            if (_usuarioId != Guid.Empty && PessoasDoFormulario.All(o => o.UsuarioId != _usuarioId))
                PessoasDoFormulario.Insert(0, new OpcaoPessoa(_usuarioId, "Você",
                    CoresDoAplicativo.Automatica(_usuarioId, CoresDoAplicativo.ParaCategorias)));
            PessoaDoFormulario = PessoasDoFormulario.FirstOrDefault(o => o.UsuarioId == donoAtual);
        }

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
        ProjetoFiltrado = Projetos.FirstOrDefault(o => o.Id == projetoAtual) ?? Projetos[0];

        // O administrador abre olhando as próprias horas — como todo mundo — e
        // escolhe "Todos" ou outra pessoa quando quiser. Depois disso a escolha
        // fica, mesmo com a lista se refazendo a cada sincronização.
        if (EhAdministrador)
            PessoaFiltrada = primeiraVez
                ? Pessoas.FirstOrDefault(o => o.UsuarioId == _usuarioId) ?? Pessoas[0]
                : Pessoas.FirstOrDefault(o => o.UsuarioId == pessoaAtual) ?? Pessoas[0];
        _montando = false;

        TarefaEscolhida = Tarefas.FirstOrDefault(o => o.Id == tarefaAtual);
    }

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

    /// <summary>
    /// A própria pessoa diz onde está — nunca adivinhado por localização
    /// (ver servidor/24_hora_extra_local_trabalho.sql). Lembra a última
    /// escolha desta máquina, porque a maioria dos dias se repete: quem
    /// trabalha de casa não quer marcar "remoto" hora a hora.
    /// </summary>
    private const string ChaveLocal = "tempo.ultimo_local";

    [ObservableProperty] public partial bool Presencial { get; set; }

    partial void OnPresencialChanged(bool value) =>
        _repo.GravarConfig(ChaveLocal, value ? "presencial" : "remoto");

    [RelayCommand]
    private void Iniciar()
    {
        if (TarefaEscolhida?.Id is not { } tarefaId) return;

        _repo.IniciarTempo(tarefaId, _usuarioId, presencial: Presencial);
        Carregar();
        CronometroMudou?.Invoke();
    }

    [RelayCommand]
    private void Parar()
    {
        if (EmAndamento is null) return;

        // Parar com a correção aberta deixaria o formulário apontando para um
        // registro já fechado; salvar ali o reabriria sem ninguém pedir.
        if (CorrigindoEmAndamento) Cancelar();

        _repo.PararTempo(EmAndamento.Id);
        Carregar();
        CronometroMudou?.Invoke();
    }

    /// <summary>
    /// Começa uma contagem igual a de uma linha da lista: a mesma tarefa, a
    /// mesma descrição e o mesmo local (presencial ou remoto). É para a pessoa
    /// que volta à tarefa de ontem sem escolher tudo de novo. A contagem é SUA,
    /// mesmo que a linha seja de outra pessoa (o administrador vê as da equipe):
    /// ninguém inicia cronômetro no nome de outro.
    /// </summary>
    /// <summary>Pergunta (título, mensagem, texto do botão); quem liga é a tela. Sem ela, vale "sim".</summary>
    public Func<string, string, string, Task<bool>>? Confirmar { get; set; }

    [RelayCommand]
    private async Task IniciarDaLinha(RegistroTempoViewModel? linha)
    {
        if (linha is null || !linha.PodeRepetir) return;

        // Já se está contando? Repetir a MESMA tarefa não faz nada (ela já está
        // correndo, no cartão do cronômetro); outra, fecha a atual — e isso não
        // acontece sem a pessoa confirmar.
        if (EmAndamento is { } contando)
        {
            if (contando.TarefaId == linha.TarefaId) return;

            if (Confirmar is not null
                && !await Confirmar("Já existe uma contagem em andamento",
                        $"Você está contando “{contando.Tarefa}” há {contando.DuracaoTexto}. " +
                        $"Parar essa contagem e começar “{linha.Tarefa}”? " +
                        "As horas da primeira ficam registradas até agora.",
                        "Trocar"))
                return;

            _repo.PararTempo(contando.Id);
        }

        _repo.IniciarTempo(linha.TarefaId, _usuarioId, linha.Descricao, linha.Presencial);
        Carregar();
        CronometroMudou?.Invoke();
    }

    // -------------------------------------------------------- lançamento manual

    [RelayCommand]
    private void NovoLancamento()
    {
        // O botão nem aparece para quem não é administrador; isto é o cinto.
        if (!PodeEditarHorarios) return;

        _emCorrecao = null;
        _horarioOriginal = null;
        CorrigindoEmAndamento = false;
        TituloDoFormulario = "NOVO LANÇAMENTO";

        // A hora é de quem o filtro está mostrando, se for uma pessoa; senão, do próprio administrador.
        var dono = PessoaFiltrada?.UsuarioId ?? _usuarioId;
        PessoaDoFormulario = PessoasDoFormulario.FirstOrDefault(o => o.UsuarioId == dono)
                             ?? PessoasDoFormulario.FirstOrDefault();
        EscolhendoPessoa = true;
        MotivoDoPedido = "";
        Recado = "";
        TarefaDoFormulario = TarefaEscolhida ?? Tarefas.FirstOrDefault();
        DataDoFormulario = DateTime.Today;
        HoraInicio = "09:00";
        HoraFim = "10:00";
        DescricaoDoFormulario = "";
        PresencialDoFormulario = Presencial;
        Erro = "";
        FormularioAberto = true;
    }

    [RelayCommand]
    private void Corrigir(RegistroTempoViewModel? linha)
    {
        if (linha is null || !linha.PodeMexer) return;

        _emCorrecao = linha.Id;
        _horarioOriginal = (linha.Registro.Inicio, linha.Registro.Fim);
        CorrigindoEmAndamento = linha.EmAndamento;
        EscolhendoPessoa = false;
        MotivoDoPedido = "";
        Recado = "";
        TituloDoFormulario = linha.EmAndamento ? "CORRIGIR O QUE ESTÁ EM ANDAMENTO"
            : linha.Meu ? "CORRIGIR LANÇAMENTO"
            : $"CORRIGIR LANÇAMENTO DE {linha.Pessoa.ToUpper()}";

        // O filtro de projeto encurta a lista de tarefas. Sem isto, corrigir
        // um registro de outro projeto abria o formulário sem tarefa — e no
        // cronômetro correndo, salvar assim obrigaria a escolher de novo.
        var tarefa = Tarefas.FirstOrDefault(o => o.Id == linha.TarefaId);
        if (tarefa is null && linha.TarefaId != Guid.Empty)
        {
            tarefa = new OpcaoTempo(linha.TarefaId, linha.Tarefa);
            Tarefas.Add(tarefa);
        }
        TarefaDoFormulario = tarefa;

        DataDoFormulario = linha.Registro.Inicio.Date;
        HoraInicio = linha.Registro.Inicio.ToString("HH:mm");
        HoraFim = (linha.Registro.Fim ?? DateTime.Now).ToString("HH:mm");
        DescricaoDoFormulario = linha.Descricao;
        PresencialDoFormulario = linha.Presencial;
        Erro = "";
        FormularioAberto = true;
    }

    [RelayCommand]
    private void Cancelar()
    {
        FormularioAberto = false;
        Erro = "";
        _emCorrecao = null;
        _horarioOriginal = null;
        EscolhendoPessoa = false;
        CorrigindoEmAndamento = false;
    }

    [RelayCommand]
    private void Salvar()
    {
        if (TarefaDoFormulario?.Id is not { } tarefaId)
        {
            Erro = "Escolha a tarefa.";
            return;
        }

        // Quem não é administrador muda a tarefa, a descrição e o local na hora; o dia e
        // o horário que digitou viram um pedido (e a hora fica como estava até a decisão).
        if (!PodeEditarHorarios)
        {
            SalvarComoPedido(tarefaId);
            return;
        }

        // O administrador lança a hora de quem escolheu. Sem ficha na Equipe (só o
        // pré-visualizador e os testes), vale a dele mesmo.
        Guid donoDaHora = _usuarioId;
        if (_emCorrecao is null)
        {
            var escolhido = PessoaDoFormulario?.UsuarioId
                            ?? (PessoasDoFormulario.Count == 0 ? _usuarioId : (Guid?)null);
            if (escolhido is not { } dono)
            {
                Erro = "Escolha de quem é a hora.";
                return;
            }
            donoDaHora = dono;
        }

        if (DataDoFormulario is not { } dia)
        {
            Erro = "Escolha o dia.";
            return;
        }

        if (CorrigindoEmAndamento)
        {
            SalvarEmAndamento(tarefaId, dia);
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
            _repo.AtualizarTempo(id, tarefaId, comeco, termino, DescricaoDoFormulario.Trim(), PresencialDoFormulario);
        else
            _repo.LancarTempo(tarefaId, donoDaHora, comeco, termino, DescricaoDoFormulario.Trim(), PresencialDoFormulario);

        FormularioAberto = false;
        _emCorrecao = null;
        _horarioOriginal = null;
        EscolhendoPessoa = false;
        Erro = "";
        Carregar();
    }

    /// <summary>
    /// O "salvar" de quem não é administrador. Tarefa, descrição e local gravam na hora.
    /// Se o dia ou o horário mudaram, em vez de gravar nasce um pedido de correção para
    /// um administrador decidir. Tudo se confere ANTES de gravar qualquer coisa: um
    /// horário inválido não pode deixar a tarefa trocada e o pedido sem fazer.
    /// </summary>
    private void SalvarComoPedido(Guid tarefaId)
    {
        if (_emCorrecao is not { } corrigindo)
        {
            Erro = "Só administrador lança horas manualmente.";
            return;
        }

        if (DataDoFormulario is not { } dia)
        {
            Erro = "Escolha o dia.";
            return;
        }

        if (!TentarHora(HoraInicio, out var inicio))
        {
            Erro = "Hora em formato não reconhecido. Use 9:30 ou 09:30.";
            return;
        }

        var comeco = dia.Date + inicio;
        DateTime? termino = null;

        if (CorrigindoEmAndamento)
        {
            if (comeco > DateTime.Now)
            {
                Erro = "O início não pode ser depois de agora.";
                return;
            }
        }
        else
        {
            if (!TentarHora(HoraFim, out var fim))
            {
                Erro = "Hora em formato não reconhecido. Use 9:30 ou 09:30.";
                return;
            }

            var fimDoDia = dia.Date + fim;
            if (fimDoDia < comeco) fimDoDia = fimDoDia.AddDays(1);
            if (fimDoDia == comeco)
            {
                Erro = "O fim precisa ser depois do início.";
                return;
            }
            termino = fimDoDia;
        }

        // O formulário só tem hora e minuto; comparar com os segundos que a hora tem
        // faria toda correção de tarefa parecer um pedido de horário.
        static DateTime AoMinuto(DateTime d) => new(d.Year, d.Month, d.Day, d.Hour, d.Minute, 0);

        var mudouHorario = _horarioOriginal is { } original
            && (AoMinuto(comeco) != AoMinuto(original.Inicio)
                || (termino is { } t && original.Fim is { } f && AoMinuto(t) != AoMinuto(f)));

        _repo.AtualizarTarefaDescricaoELocal(corrigindo, tarefaId, DescricaoDoFormulario.Trim(), PresencialDoFormulario);

        if (mudouHorario)
        {
            _repo.PedirCorrecaoDeHorario(corrigindo, _usuarioId, comeco, termino, MotivoDoPedido);
            Recado = "Pedido enviado: um administrador vai aprovar ou recusar a correção do horário. "
                   + "Até lá a hora fica como estava. Acompanhe em Solicitações.";
        }
        else
        {
            Recado = "";
        }

        var estavaCorrendo = CorrigindoEmAndamento;
        FormularioAberto = false;
        CorrigindoEmAndamento = false;
        _emCorrecao = null;
        _horarioOriginal = null;
        Erro = "";
        Carregar();
        if (estavaCorrendo) CronometroMudou?.Invoke();
    }

    /// <summary>
    /// Grava a correção sem fechar o registro: o fim continua em branco e o
    /// cronômetro segue. O início não pode ficar no futuro — a duração sairia
    /// negativa e o relógio do cartão pararia de fazer sentido.
    /// </summary>
    private void SalvarEmAndamento(Guid tarefaId, DateTime dia)
    {
        if (_emCorrecao is not { } id) return;

        // O registro pode ter sido parado noutro computador enquanto o
        // formulário estava aberto; nesse caso não se reabre.
        if (EmAndamento?.Id != id)
        {
            Erro = "Este registro já foi parado. Feche e corrija pela lista.";
            return;
        }

        if (!TentarHora(HoraInicio, out var inicio))
        {
            Erro = "Hora em formato não reconhecido. Use 9:30 ou 09:30.";
            return;
        }

        var comeco = dia.Date + inicio;
        if (comeco > DateTime.Now)
        {
            Erro = "O início não pode ser depois de agora.";
            return;
        }

        _repo.AtualizarTempo(id, tarefaId, comeco, null, DescricaoDoFormulario.Trim(), PresencialDoFormulario);

        FormularioAberto = false;
        CorrigindoEmAndamento = false;
        _emCorrecao = null;
        Erro = "";
        Carregar();
        CronometroMudou?.Invoke();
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
