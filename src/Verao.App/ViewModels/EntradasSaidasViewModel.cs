using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>"Dia" só existe no Tempo (um dia por vez, hora a hora); o Financeiro nunca o escolhe.</summary>
public enum ModoPeriodo { Semana, Mes, Ano, Livre, Dia }

/// <summary>
/// O fluxo de caixa do escritório. A maior parte dos lançamentos chega
/// automaticamente pelo robô de WhatsApp que lê comprovante de Pix/boleto e
/// confirma com a pessoa antes de gravar (ver servidor/32_entradas_saidas.sql);
/// o resto é digitado direto aqui, pelo botão "+".
///
/// A tela mostra um período: uma semana, um mês, um ano ou um intervalo livre.
/// O gráfico, o gráfico de pizza e os três totais do cabeçalho falam sempre do
/// período inteiro, e não mudam com a busca — quem muda com a busca é a lista,
/// e o gráfico de barras, que só destaca (e esmaece o resto) em vez de se
/// refazer. Se os gráficos se refizessem a cada letra digitada, a pessoa
/// perderia a referência do que estava olhando.
/// </summary>
public partial class EntradasSaidasViewModel : ViewModelBase
{
    private static readonly string[] Meses =
    [
        "janeiro", "fevereiro", "março", "abril", "maio", "junho",
        "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"
    ];

    private readonly Repositorio _repo;
    private readonly Espelho? _espelho;

    /// <summary>Tudo o que existe, sem recorte.</summary>
    private readonly List<LancamentoLinhaViewModel> _todos = [];

    /// <summary>
    /// As linhas do período, antes da busca. É delas que saem os totais, o
    /// gráfico e a pizza. Corrigir uma data na tela não tira a linha daqui até
    /// o período ser refeito — sumir sob o cursor de quem acabou de editar seria
    /// pior que esperar.
    /// </summary>
    private List<LancamentoLinhaViewModel> _periodo = [];

    private CategoriaItem _nenhuma = new(null, "Nenhuma", 0);

    /// <summary>As linhas que aparecem: o período, filtrado pela busca, da data mais nova para a mais antiga.</summary>
    public ObservableCollection<LancamentoLinhaViewModel> Lancamentos { get; } = [];

    /// <summary>As categorias do escritório. A primeira é sempre "Sem categoria".</summary>
    public ObservableCollection<CategoriaItem> Categorias { get; } = [];

    [ObservableProperty] public partial string TotalEntradasTexto { get; set; } = "";
    [ObservableProperty] public partial string TotalSaidasTexto { get; set; } = "";
    [ObservableProperty] public partial string SaldoTexto { get; set; } = "";
    [ObservableProperty] public partial string SaldoAnteriorTexto { get; set; } = "";

    /// <summary>O que o caixa tinha antes do primeiro dia do período: o ponto de partida da linha e do saldo.</summary>
    [ObservableProperty] public partial double SaldoAnterior { get; set; }

    /// <summary>O mesmo, contando também o que estava previsto para antes do período e ainda não aconteceu.</summary>
    [ObservableProperty] public partial double SaldoAnteriorProjetado { get; set; }

    /// <summary>O período tem lançamentos previstos: aparecem as linhas de previsão no cabeçalho e a linha tracejada no gráfico.</summary>
    [ObservableProperty] public partial bool TemPrevisto { get; set; }
    [ObservableProperty] public partial string PrevistoEntradasTexto { get; set; } = "";
    [ObservableProperty] public partial string PrevistoSaidasTexto { get; set; } = "";
    [ObservableProperty] public partial string SaldoProjetadoTexto { get; set; } = "";

    /// <summary>A linha pequena sob o saldo. O cabeçalho tem altura fixa (a mesma do cartão de identidade ao lado), então tudo cabe numa linha só.</summary>
    [ObservableProperty] public partial string SaldoDetalheTexto { get; set; } = "";
    [ObservableProperty] public partial bool Atualizando { get; set; }
    [ObservableProperty] public partial IReadOnlyList<DiaDeCaixa> Dias { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<FatiaDeCategoria> Fatias { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<LegendaLinha> Legenda { get; set; } = [];
    [ObservableProperty] public partial bool BuscaAtiva { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModoSemana), nameof(ModoMes), nameof(ModoAno), nameof(ModoLivre),
                              nameof(ModoNavegavel), nameof(AtualTexto))]
    public partial ModoPeriodo Modo { get; set; } = ModoPeriodo.Mes;

    /// <summary>Uma data qualquer dentro do período, para as setas andarem a partir dela.</summary>
    [ObservableProperty] public partial DateTime Referencia { get; set; } = DateTime.Today;

    /// <summary>As duas pontas do intervalo livre, escolhidas no calendário.</summary>
    [ObservableProperty] public partial DateTime? De { get; set; }
    [ObservableProperty] public partial DateTime? Ate { get; set; }

    [ObservableProperty] public partial string Busca { get; set; } = "";
    [ObservableProperty] public partial string PeriodoTexto { get; set; } = "";
    [ObservableProperty] public partial string ContagemTexto { get; set; } = "";
    [ObservableProperty] public partial string TotalPizzaTexto { get; set; } = "";
    [ObservableProperty] public partial string NovaCategoriaTexto { get; set; } = "";

    public bool ModoSemana => Modo == ModoPeriodo.Semana;
    public bool ModoMes => Modo == ModoPeriodo.Mes;
    public bool ModoAno => Modo == ModoPeriodo.Ano;
    public bool ModoLivre => Modo == ModoPeriodo.Livre;

    /// <summary>Semana, mês e ano têm setas e "esta semana/mês/ano"; o intervalo livre tem calendário.</summary>
    public bool ModoNavegavel => Modo != ModoPeriodo.Livre;

    public string AtualTexto => Modo switch
    {
        ModoPeriodo.Semana => "Esta semana",
        ModoPeriodo.Ano => "Este ano",
        _ => "Este mês"
    };

    public EntradasSaidasViewModel(Repositorio repo, Espelho? espelho = null)
    {
        _repo = repo;
        _espelho = espelho;
        Carregar();
        EscolherReferenciaInicial();
    }

    /// <summary>
    /// Abre no mês de hoje; se nele ainda não há lançamento nenhum (começo de
    /// mês, ou um escritório que acabou de importar o histórico), no mês do
    /// lançamento mais recente — abrir numa tela vazia pareceria que os dados
    /// sumiram.
    /// </summary>
    private void EscolherReferenciaInicial()
    {
        var datas = _todos.Select(l => l.DataAtual).Where(d => d.HasValue).Select(d => d!.Value).ToList();
        if (datas.Count == 0) return;
        if (datas.Any(d => d.Year == Referencia.Year && d.Month == Referencia.Month)) return;

        Referencia = datas.Max();
    }

    /// <summary>
    /// Traz agora o que o robô de WhatsApp já gravou no servidor, sem esperar
    /// o ciclo automático (até 5 minutos) ou precisar fechar e abrir o
    /// aplicativo. Sem sessão de servidor (pré-visualizador), só relê o banco
    /// local mesmo.
    /// </summary>
    [RelayCommand]
    private async Task Atualizar()
    {
        if (Atualizando) return;
        Atualizando = true;
        try
        {
            if (_espelho is not null)
                await _espelho.AtualizarAsync();
            Carregar();
        }
        finally
        {
            Atualizando = false;
        }
    }

    /// <summary>Relê o banco local e refaz o período que a pessoa estava olhando.</summary>
    public void Carregar()
    {
        // As linhas saem da tela antes de a lista de categorias ser refeita: um
        // seletor que perde o item escolhido devolve "nada" ao lançamento dele.
        Lancamentos.Clear();
        CarregarCategorias();

        _todos.Clear();
        foreach (var l in _repo.ListarLancamentos())
            _todos.Add(NovaLinha(l));

        Aplicar();
    }

    private LancamentoLinhaViewModel NovaLinha(Lancamento l) =>
        new(l, _repo, Categorias, Recalcular, Remover);

    // ------------------------------------------------------------------ período

    partial void OnModoChanged(ModoPeriodo value) => Aplicar();
    partial void OnReferenciaChanged(DateTime value) => Aplicar();
    partial void OnDeChanged(DateTime? value) { if (Modo == ModoPeriodo.Livre) Aplicar(); }
    partial void OnAteChanged(DateTime? value) { if (Modo == ModoPeriodo.Livre) Aplicar(); }
    partial void OnBuscaChanged(string value) => Aplicar();

    [RelayCommand]
    private void DefinirModo(string qual)
    {
        var novo = qual switch
        {
            "semana" => ModoPeriodo.Semana,
            "ano" => ModoPeriodo.Ano,
            "livre" => ModoPeriodo.Livre,
            _ => ModoPeriodo.Mes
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
        ModoPeriodo.Semana => $"{de:dd/MM} a {ate:dd/MM/yyyy}",
        ModoPeriodo.Ano => $"{de.Year}",
        ModoPeriodo.Livre => $"{de:dd/MM/yyyy} a {ate:dd/MM/yyyy}",
        _ => $"{Meses[de.Month - 1]} de {de.Year}"
    };

    // ------------------------------------------------------------------ recorte

    private void Aplicar()
    {
        using var _ = Registro.Fazendo("Entradas/Saídas: aplicar período");
        var (de, ate) = Intervalo();

        _periodo = [.. _todos.Where(l => l.DataAtual is { } d && d >= de && d <= ate)];

        var termo = LancamentoLinhaViewModel.Normalizar(Busca.Trim());
        BuscaAtiva = termo.Length > 0;

        var visiveis = _periodo
            .Where(l => !BuscaAtiva || l.TextoDeBusca.Contains(termo))
            .OrderByDescending(l => l.DataAtual ?? DateTime.MinValue)
            .ThenByDescending(l => l.CriadoEm);

        Lancamentos.Clear();
        foreach (var l in visiveis)
            Lancamentos.Add(l);

        Recalcular();
    }
    /// <summary>
    /// Totais, gráficos e textos. Tudo vem de <see cref="_periodo"/>, o período
    /// inteiro: a busca não entra aqui, só em quanto de cada dia fica em
    /// destaque no gráfico e no resumo da lista.
    ///
    /// Há duas contas. A realizada (cabeçalho, saldo, pizza) é só o que já
    /// aconteceu. A prevista é o que se espera que aconteça — a parcela de um
    /// cliente, a conta fixa do mês que vem — e entra no saldo projetado e nas
    /// barras claras do gráfico, mas nunca no saldo de hoje.
    /// </summary>
    private void Recalcular()
    {
        var (de, ate) = Intervalo();
        var termo = LancamentoLinhaViewModel.Normalizar(Busca.Trim());
        bool Bate(LancamentoLinhaViewModel l) => termo.Length == 0 || l.TextoDeBusca.Contains(termo);

        double Soma(IEnumerable<LancamentoLinhaViewModel> linhas, bool saida) =>
            linhas.Where(l => l.EhSaida == saida).Sum(l => l.ValorAtual);

        var realizadas = _periodo.Where(l => !l.Previsto).ToList();
        var previstas = _periodo.Where(l => l.Previsto).ToList();

        var entradas = Soma(realizadas, false);
        var saidas = Soma(realizadas, true);
        var entradasPrevistas = Soma(previstas, false);
        var saidasPrevistas = Soma(previstas, true);

        TotalEntradasTexto = Numeros.FormatarMoeda(entradas);
        TotalSaidasTexto = Numeros.FormatarMoeda(saidas);

        // O saldo carrega o que sobrou antes: tudo o que entrou menos tudo o que
        // saiu em datas anteriores ao período. Sem isto o caixa "recomeçaria do
        // zero" a cada mês, e o saldo de agosto sumiria na virada para setembro.
        // Vem de todos os lançamentos, e não só dos do período nem dos da busca.
        // O realizado só conta o que aconteceu; o projetado conta também o que
        // estava previsto para antes do período e ainda não foi marcado como
        // realizado (uma parcela atrasada, por exemplo).
        double Liquido(IEnumerable<LancamentoLinhaViewModel> linhas) =>
            linhas.Sum(l => l.EhSaida ? -l.ValorAtual : l.ValorAtual);

        var antes = _todos.Where(l => l.DataAtual is { } d && d < de).ToList();
        var anterior = Liquido(antes.Where(l => !l.Previsto));
        var anteriorProjetado = Liquido(antes);

        SaldoAnterior = anterior;
        SaldoAnteriorProjetado = anteriorProjetado;
        SaldoAnteriorTexto = $"já com {Numeros.FormatarMoeda(anterior)} do período anterior";
        SaldoTexto = Numeros.FormatarMoeda(anterior + entradas - saidas);

        TemPrevisto = previstas.Count > 0;
        PrevistoEntradasTexto = $"+ {Numeros.FormatarMoeda(entradasPrevistas)} previstas";
        PrevistoSaidasTexto = $"+ {Numeros.FormatarMoeda(saidasPrevistas)} previstas";
        var projetadoFinal = anteriorProjetado + entradas - saidas + entradasPrevistas - saidasPrevistas;
        SaldoProjetadoTexto = $"projetado: {Numeros.FormatarMoeda(projetadoFinal)}";
        SaldoDetalheTexto = TemPrevisto
            ? $"anterior {Numeros.FormatarMoeda(anterior)} · projetado {Numeros.FormatarMoeda(projetadoFinal)}"
            : SaldoAnteriorTexto;

        Dias = FluxoDeCaixa.PorDia(
            _periodo.Select(l => new ItemDeCaixa(l.DataAtual, l.EhSaida, l.ValorAtual, l.Previsto, Bate(l))),
            de, ate, anterior, anteriorProjetado);

        // A pizza é do que já foi gasto: uma conta que ainda vai vencer não
        // entra nela até ser marcada como realizada.
        var porId = Categorias.Where(c => c.Id is not null)
            .ToDictionary(c => c.Id!.Value, c => new CategoriaLancamento { Id = c.Id!.Value, Nome = c.Nome, Cor = c.Cor });
        Fatias = SaidasPorCategoria.Somar(
            realizadas.Where(l => l.EhSaida).Select(l => (l.Categoria?.Id, l.ValorAtual)), porId);
        Legenda = [.. Fatias.Select(f => new LegendaLinha(f.Nome, f.Cor,
            Numeros.FormatarMoeda(f.Valor), Numeros.ComVirgula(f.Percentual * 100, 1) + "%"))];
        TotalPizzaTexto = Numeros.FormatarMoeda(saidas);

        PeriodoTexto = DescreverPeriodo(de, ate);

        var n = Lancamentos.Count;
        ContagemTexto = n == 1 ? "1 lançamento" : $"{n} lançamentos";
        if (TemPrevisto)
            ContagemTexto += $" ({previstas.Count} prevista{(previstas.Count == 1 ? "" : "s")})";

        if (BuscaAtiva)
        {
            var achadas = _periodo.Where(Bate).ToList();
            ContagemTexto = $"{n} de {_periodo.Count} com “{Busca.Trim()}” · " +
                $"entradas {Numeros.FormatarMoeda(Soma(achadas, false))} · " +
                $"saídas {Numeros.FormatarMoeda(Soma(achadas, true))}";
        }
    }


    // ------------------------------------------------------------------ edição

    [RelayCommand]
    private void NovoLancamento()
    {
        var novo = new Lancamento { Tipo = TipoLancamento.Entrada, DataTransacao = DateTime.Today };
        novo.Id = _repo.CriarLancamento(novo);
        _todos.Add(NovaLinha(novo));

        // Quem acaba de criar uma linha precisa vê-la para preencher: limpa a
        // busca e leva o período para onde está hoje, se ele ainda não estiver.
        Busca = "";
        var (de, ate) = Intervalo();
        if (DateTime.Today < de || DateTime.Today > ate)
        {
            if (Modo == ModoPeriodo.Livre) Ate = DateTime.Today;
            else Referencia = DateTime.Today;
        }

        Aplicar();
    }

    private void Remover(LancamentoLinhaViewModel linha)
    {
        _todos.Remove(linha);
        _periodo.Remove(linha);
        Lancamentos.Remove(linha);
        Recalcular();
    }

    // ------------------------------------------------------------------ categorias

    private void CarregarCategorias()
    {
        Categorias.Clear();
        _nenhuma = new CategoriaItem(null, "Nenhuma", 0);
        Categorias.Add(_nenhuma);

        foreach (var c in _repo.ListarCategoriasDeLancamento())
            Categorias.Add(new CategoriaItem(c.Id, c.Nome, c.Cor, RenomearCategoria, ExcluirCategoria, MudarCorDaCategoria));
    }

    [RelayCommand]
    private void AdicionarCategoria()
    {
        var nome = NovaCategoriaTexto.Trim();
        NovaCategoriaTexto = "";
        if (nome.Length == 0) return;

        // Duas categorias de mesmo nome só confundiriam a pizza.
        if (Categorias.Any(c => string.Equals(c.Nome, nome, StringComparison.CurrentCultureIgnoreCase)))
            return;

        var id = _repo.CriarCategoriaDeLancamento(nome);
        var criada = _repo.ListarCategoriasDeLancamento().First(c => c.Id == id);
        Categorias.Add(new CategoriaItem(id, criada.Nome, criada.Cor, RenomearCategoria, ExcluirCategoria, MudarCorDaCategoria));
        Recalcular();
    }

    private void MudarCorDaCategoria(CategoriaItem item)
    {
        if (item.Id is { } id)
            _repo.AlterarCorDaCategoriaDeLancamento(id, item.Cor);

        Recalcular();
    }

    private void RenomearCategoria(CategoriaItem item)
    {
        if (item.Id is { } id)
            _repo.RenomearCategoriaDeLancamento(id, item.Nome);

        Recalcular();
    }

    private void ExcluirCategoria(CategoriaItem item)
    {
        if (item.Id is not { } id) return;

        _repo.ExcluirCategoriaDeLancamento(id);
        Categorias.Remove(item);

        foreach (var linha in _todos.Where(l => l.Categoria == item))
            linha.SoltarCategoria(_nenhuma);

        Recalcular();
    }
}
