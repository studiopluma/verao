using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>
/// A tela de Salário. Quem administra vê a equipe inteira, com QR code de
/// PIX e o botão de confirmar pagamento; quem não administra vê só a própria
/// linha, sem QR nenhum — a chave PIX de um colega não é assunto de outro
/// colega, e o valor que cada um recebe também não.
/// </summary>
public partial class SalarioViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly Sessao? _sessao;

    public bool EhAdministrador => _sessao?.EhAdministrador ?? false;

    public ObservableCollection<SalarioLinhaViewModel> Linhas { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemLinhas))]
    public partial int Total { get; set; }

    public bool TemLinhas => Total > 0;

    /// <summary>Um pagamento virou lançamento no Entradas/Saídas: quem mostra aquela tela se refaz.</summary>
    public Action? AoLancarPagamento { get; set; }

    // ---------------------------------------------------------------- o mês

    /// <summary>Um mês na lista de escolha ("novembro de 2026").</summary>
    public sealed record OpcaoDeMes(int Ano, int Mes)
    {
        public DateOnly Primeiro => new(Ano, Mes, 1);

        public string Texto
        {
            get
            {
                var cultura = new CultureInfo("pt-BR");
                return $"{cultura.DateTimeFormat.GetMonthName(Mes)} de {Ano}";
            }
        }
    }

    /// <summary>Do primeiro mês com horas no escritório até o de hoje (mais novo primeiro, como se lê um histórico).</summary>
    public ObservableCollection<OpcaoDeMes> Meses { get; } = [];

    private readonly Func<DateOnly> _hoje;
    private bool _trocandoMes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EhMesAtual), nameof(PodeVoltarMes), nameof(PodeAvancarMes), nameof(TextoDoMes))]
    public partial OpcaoDeMes? MesEscolhido { get; set; }

    public bool EhMesAtual => MesEscolhido is { } m && m.Ano == _hoje().Year && m.Mes == _hoje().Month;

    public bool PodeVoltarMes => MesEscolhido is { } m && Meses.Count > 0 && m != Meses[^1];
    public bool PodeAvancarMes => MesEscolhido is { } m && Meses.Count > 0 && m != Meses[0];

    /// <summary>"novembro de 2026", ou "novembro de 2026 (este mês)".</summary>
    public string TextoDoMes => MesEscolhido is null ? "" : MesEscolhido.Texto + (EhMesAtual ? " (este mês)" : "");

    partial void OnMesEscolhidoChanged(OpcaoDeMes? value)
    {
        if (_trocandoMes || value is null) return;
        AplicarMes();
    }

    /// <summary>O mês escolhido vale para os três valores de TODAS as linhas.</summary>
    private void AplicarMes()
    {
        if (MesEscolhido is not { } m) return;
        foreach (var linha in Linhas) linha.DefinirMes(m.Ano, m.Mes);
    }

    [RelayCommand]
    private void MesAnterior()
    {
        if (PodeVoltarMes) MesEscolhido = Meses[Meses.IndexOf(MesEscolhido!) + 1];
    }

    [RelayCommand]
    private void MesSeguinte()
    {
        if (PodeAvancarMes) MesEscolhido = Meses[Meses.IndexOf(MesEscolhido!) - 1];
    }

    [RelayCommand]
    private void IrParaMesAtual()
    {
        if (Meses.Count > 0) MesEscolhido = Meses[0];
    }

    /// <summary>
    /// Refaz a lista de meses (o primeiro mês pode mudar quando chegam horas mais antigas) sem tirar a pessoa do mês em que
    /// está. Se o mês escolhido deixou de existir, volta ao atual.
    /// </summary>
    private void CarregarMeses()
    {
        var hoje = _hoje();
        var primeiro = _repo.PrimeiroMesDoSalario(hoje);
        var escolhido = MesEscolhido;

        var novos = new List<OpcaoDeMes>();
        for (var d = new DateOnly(hoje.Year, hoje.Month, 1); d >= primeiro; d = d.AddMonths(-1))
            novos.Add(new OpcaoDeMes(d.Year, d.Month));

        if (novos.SequenceEqual(Meses)) return;

        _trocandoMes = true;
        try
        {
            Meses.Clear();
            foreach (var n in novos) Meses.Add(n);
            MesEscolhido = escolhido is not null && novos.Contains(escolhido) ? escolhido : novos[0];
        }
        finally
        {
            _trocandoMes = false;
        }
        OnPropertyChanged(nameof(PodeVoltarMes));
        OnPropertyChanged(nameof(PodeAvancarMes));
    }

    public SalarioViewModel(Repositorio repo, Sessao? sessao = null, Func<DateOnly>? hoje = null)
    {
        _repo = repo;
        _sessao = sessao;
        _hoje = hoje ?? (() => DateOnly.FromDateTime(DateTime.Today));
        Carregar();
    }

    /// <summary>
    /// Atualiza quem já está na lista em vez de apagar tudo e recriar — o
    /// sincronismo chama isto em segundo plano, a qualquer momento, e recriar
    /// destruiria o controle do seletor de tipo de chave bem no meio do clique
    /// de alguém escolhendo uma opção. Foi assim que o menu passou a fechar
    /// sozinho: a linha inteira, com o controle e tudo, virava outra embaixo
    /// do menu aberto.
    /// </summary>
    public void Carregar()
    {
        var atuais = new List<Membro>();

        if (EhAdministrador)
        {
            atuais.AddRange(_repo.ListarMembros());
        }
        else if (_sessao?.Usuario?.Id is { } usuarioId &&
                 _repo.ObterMembroPorUsuario(usuarioId) is { } eu)
        {
            atuais.Add(eu);
        }

        var existentes = Linhas.ToDictionary(l => l.Id);
        var vistos = new HashSet<Guid>();

        // Os meses primeiro: as linhas novas já nascem no mês escolhido.
        CarregarMeses();

        foreach (var m in atuais)
        {
            vistos.Add(m.Id);
            if (existentes.TryGetValue(m.Id, out var linha))
                linha.Carregar();
            else
            {
                var nova = new SalarioLinhaViewModel(m, _repo, _sessao, mostrarQrEBotao: EhAdministrador)
                {
                    AoLancarPagamento = () => AoLancarPagamento?.Invoke(),
                    Hoje = _hoje
                };
                if (MesEscolhido is { } escolhido) nova.DefinirMes(escolhido.Ano, escolhido.Mes);
                Linhas.Add(nova);
            }
        }

        foreach (var linha in Linhas.Where(l => !vistos.Contains(l.Id)).ToList())
            Linhas.Remove(linha);

        Total = Linhas.Count;
    }
}
