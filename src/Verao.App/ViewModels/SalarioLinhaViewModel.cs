using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Verao.Core.Modelos;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>
/// Uma linha da tela de Salário: quanto esta pessoa tem a receber desde o
/// último pagamento, a chave PIX dela e a confirmação de pagamento.
/// </summary>
public partial class SalarioLinhaViewModel : ViewModelBase
{
    private readonly Membro _membro;
    private readonly Repositorio _repo;
    private readonly Sessao? _sessao;

    public Guid Id => _membro.Id;
    public string Nome => _membro.Nome;
    public string Iniciais => Repositorio.Iniciais(_membro.Nome);
    public string Cargo => _membro.Cargo;

    /// <summary>Só administrador vê a lista inteira com QR e o botão de confirmar.</summary>
    public bool MostrarQrEBotao { get; }

    /// <summary>A própria pessoa cadastra a própria chave; ninguém edita a de outro.</summary>
    public bool PodeEditarChavePix { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemValor))]
    public partial string AReceberTexto { get; set; } = "";

    public bool TemValor => AReceberTexto.Length > 0;

    [ObservableProperty] public partial string UltimoPagamentoTexto { get; set; } = "";

    [ObservableProperty] public partial string ChavePixTexto { get; set; } = "";

    /// <summary>Um dos rótulos de <see cref="Pix.TiposDeChave"/> — CPF e celular têm o
    /// mesmo tanto de dígitos, e só o tipo diz qual formatação aplicar.</summary>
    [ObservableProperty] public partial string TipoChave { get; set; } = "CPF/CNPJ";

    public string[] TiposDeChave => Pix.TiposDeChave;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemQrCode))]
    public partial Bitmap? QrCode { get; set; }

    public bool TemQrCode => QrCode is not null;

    // ------------------------------------------------------ o mês escolhido na tela

    private int _ano = DateTime.Today.Year;
    private int _mes = DateTime.Today.Month;

    /// <summary>O que as horas do mês valem (não depende de pagamento nenhum).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemResumoDoMes))]
    public partial string MesTotalTexto { get; set; } = "";

    /// <summary>Quanto do trabalho deste mês já foi pago, mesmo que o dinheiro tenha saído em outro mês.</summary>
    [ObservableProperty] public partial string MesPagoTexto { get; set; } = "";

    /// <summary>Total menos o já pago, nunca negativo.</summary>
    [ObservableProperty] public partial string MesAPagarTexto { get; set; } = "";

    /// <summary>"pago a mais: R$ 600,00" — adiantamento: o que sobrou depois de quitar todo o trabalho feito.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemMesPagoAMais))]
    public partial string MesPagoAMaisTexto { get; set; } = "";

    public bool TemResumoDoMes => MesTotalTexto.Length > 0;
    public bool TemMesPagoAMais => MesPagoAMaisTexto.Length > 0;

    /// <summary>O dia de hoje: só o mês de hoje mostra "pago a mais" (o adiantamento que sobrou). Os testes trocam.</summary>
    public Func<DateOnly> Hoje { get; set; } = () => DateOnly.FromDateTime(DateTime.Today);

    /// <summary>Troca o mês dos três valores (a tela de Salário escolhe um para todas as linhas).</summary>
    public void DefinirMes(int ano, int mes)
    {
        _ano = ano;
        _mes = mes;
        AtualizarResumoDoMes();
    }

    /// <summary>
    /// Total do mês, já pago (do trabalho DESTE mês, mesmo que o dinheiro tenha saído depois: o pagamento abate o mais antigo primeiro) e a pagar. Sem valor por hora cadastrado não há o que
    /// calcular (a mesma regra do "a receber"). Só lê: nada aqui grava.
    /// </summary>
    private void AtualizarResumoDoMes()
    {
        if (_repo.ObterValorHora(_membro.Id) is null)
        {
            MesTotalTexto = MesPagoTexto = MesAPagarTexto = MesPagoAMaisTexto = "";
            return;
        }

        var r = _repo.CalcularResumoDoMes(_membro.Id, _ano, _mes, Hoje());
        var total = Math.Round(r.Total, 2);
        var pago = Math.Round(r.Pago, 2);

        MesTotalTexto = Numeros.FormatarMoeda(total);
        MesPagoTexto = Numeros.FormatarMoeda(pago);
        MesAPagarTexto = Numeros.FormatarMoeda(Math.Max(0, Math.Round(total - pago, 2)));
        MesPagoAMaisTexto = r.PagoAMais > 0.004 ? $"pago a mais: {Numeros.FormatarMoeda(r.PagoAMais)}" : "";
    }

    // ------------------------------------------------------ pagamento parcial

    /// <summary>
    /// "Pagar só uma parte" marcado: o campo do valor aparece, o QR code passa a
    /// cobrar ESSE valor, e o botão registra um pagamento parcial — que não
    /// reinicia a contagem das horas, só abate do que falta pagar.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoDoBotao))]
    public partial bool ParcialMarcado { get; set; }

    /// <summary>O que a pessoa digitou no campo do valor parcial.</summary>
    [ObservableProperty] public partial string ValorParcialTexto { get; set; } = "";

    /// <summary>Quanto o QR code está cobrando agora, por extenso (só para a legenda dele).</summary>
    [ObservableProperty] public partial string ValorDoQrTexto { get; set; } = "";

    /// <summary>O que dizer no lugar do QR code quando ele não aparece.</summary>
    [ObservableProperty] public partial string SemQrTexto { get; set; } = "cadastre a chave PIX para o QR aparecer";

    /// <summary>"já pago em partes: R$ 500,00" — some quando nada foi pago em partes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemParcialJaPago))]
    public partial string ParcialJaPagoTexto { get; set; } = "";

    public bool TemParcialJaPago => ParcialJaPagoTexto.Length > 0;

    public string TextoDoBotao => ParcialMarcado ? "Pagamento parcial feito" : "Pagamento feito";

    partial void OnParcialMarcadoChanged(bool value)
    {
        Recado = "";
        AtualizarQr();
    }

    partial void OnValorParcialTextoChanged(string value) => AtualizarQr();

    /// <summary>O que as horas valem desde o último pagamento completo, SEM descontar o que já foi pago em partes.</summary>
    private double _bruto;

    /// <summary>Quanto já foi pago em partes desde o último pagamento completo.</summary>
    private double _parcialPago;

    /// <summary>
    /// O parcial que esta máquina acabou de registrar. O servidor guarda o valor
    /// certo, mas o espelho só o recebe no próximo sincronismo; até lá, reler o
    /// espelho mostraria o valor de antes. Vale o maior dos dois — e deixa de
    /// valer quando o último pagamento completo muda (aí o parcial recomeça do
    /// zero).
    /// </summary>
    private double _parcialRecente;
    private DateTime? _dataDoParcialRecente;

    /// <summary>Avisa quem mostra o Entradas/Saídas que um lançamento novo entrou.</summary>
    public Action? AoLancarPagamento { get; set; }

    /// <summary>
    /// O que de fato grava o pagamento no servidor. Vêm da sessão; ficam
    /// expostos só para o pré-visualizador e os testes, que não têm servidor
    /// e precisam provar a conta e o lançamento sem ele.
    /// </summary>
    public Func<Guid, Task>? RegistrarCompleto { get; set; }
    public Func<Guid, double, Task>? RegistrarParcial { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemRecado))]
    public partial string Recado { get; set; } = "";

    public bool TemRecado => Recado.Length > 0;

    public SalarioLinhaViewModel(Membro membro, Repositorio repo, Sessao? sessao, bool mostrarQrEBotao)
    {
        _membro = membro;
        _repo = repo;
        _sessao = sessao;

        MostrarQrEBotao = mostrarQrEBotao;
        if (sessao is not null)
        {
            RegistrarCompleto = id => sessao.MarcarPagamentoFeitoAsync(id);
            RegistrarParcial = (id, valor) => sessao.RegistrarPagamentoParcialAsync(id, valor);
        }
        PodeEditarChavePix = sessao?.Usuario?.Id is { } u && membro.UsuarioId == u;

        Carregar();
    }

    public void Carregar()
    {
        (ChavePixTexto, TipoChave) = _repo.ObterChavePix(_membro.Id);

        var ultimoPagamento = _repo.ObterUltimoPagamento(_membro.Id);
        AtualizarComUltimoPagamento(ultimoPagamento);
        AtualizarResumoDoMes();
    }

    /// <summary>
    /// Recalcula o valor a receber e o texto do último pagamento a partir de
    /// uma data dada, em vez de reler o espelho — é assim que a confirmação
    /// de pagamento aparece na hora, sem esperar o próximo sincronismo trazer
    /// de volta o que a própria pessoa acabou de gravar no servidor (mesma
    /// ideia de <see cref="MembroViewModel.TornarAdministradorAsync"/>).
    /// </summary>
    private void AtualizarComUltimoPagamento(DateTime? ultimoPagamento)
    {
        UltimoPagamentoTexto = ultimoPagamento is { } d
            ? $"Pago em {d:dd/MM/yyyy}"
            : "Ainda sem pagamento registrado";

        if (_repo.ObterValorHora(_membro.Id) is null)
        {
            AReceberTexto = "";
            QrCode = null;
            return;
        }

        // A conta em si — presencial/remoto e hora extra dia a dia quando é
        // por hora — mora inteira em CalcularAReceberDesde; aqui só se
        // decide se há o que mostrar.
        _bruto = _repo.CalcularAReceberDesde(_membro.Id, ultimoPagamento);

        // O parcial recente só vale enquanto o último pagamento completo for o
        // mesmo de quando ele foi registrado.
        if (_dataDoParcialRecente != ultimoPagamento) _parcialRecente = 0;
        _parcialPago = Math.Max(_repo.ObterParcialPago(_membro.Id), _parcialRecente);

        AReceberTexto = Numeros.FormatarMoeda(Restante);
        ParcialJaPagoTexto = _parcialPago > 0.004
            ? $"já pago em partes: {Numeros.FormatarMoeda(_parcialPago)}"
            : "";

        AtualizarQr();
    }

    /// <summary>O que falta pagar: as horas, menos o que já foi pago em partes. Nunca negativo.</summary>
    private double Restante => Math.Max(0, Math.Round(_bruto - _parcialPago, 2));

    /// <summary>
    /// O valor que o QR code vai cobrar, ou nulo se não há como pagar agora. Com
    /// "pagar só uma parte" marcado é o que a pessoa digitou — e só se for
    /// maior que zero e não passar do que falta; sem a marca, é o que falta.
    /// </summary>
    private double? ValorACobrar(out string? problema)
    {
        problema = null;
        if (!ParcialMarcado) return Restante > 0 ? Restante : null;

        var texto = ValorParcialTexto.Trim();
        if (texto.Length == 0) return null;   // ainda não digitou: nada a cobrar, nada a reclamar

        var valor = Numeros.Ler(texto, double.NaN);
        if (double.IsNaN(valor) || valor <= 0)
        {
            problema = "Digite um valor maior que zero.";
            return null;
        }

        if (valor > Restante + 0.004)
        {
            problema = $"O valor passa do que falta pagar ({Numeros.FormatarMoeda(Restante)}).";
            return null;
        }

        return Math.Round(valor, 2);
    }

    /// <summary>Refaz o QR code a cada mudança de valor: ele responde ao que está digitado.</summary>
    private void AtualizarQr()
    {
        if (_repo.ObterValorHora(_membro.Id) is null)
        {
            AReceberTexto = "";
            QrCode = null;
            ValorDoQrTexto = "";
            return;
        }

        var valor = ValorACobrar(out var problema);
        if (ParcialMarcado) Recado = problema ?? "";

        QrCode = MostrarQrEBotao && valor is > 0 && ChavePixTexto.Length > 0
            ? Pix.GerarQrCode(Pix.GerarPayload(ChavePixTexto, TipoChave, Nome, "BRASIL", valor.Value))
            : null;
        ValorDoQrTexto = valor is > 0 && QrCode is not null ? $"QR de {Numeros.FormatarMoeda(valor.Value)}" : "";
        SemQrTexto = ChavePixTexto.Length == 0 ? "cadastre a chave PIX para o QR aparecer"
                   : ParcialMarcado ? "digite o valor a pagar para o QR aparecer"
                   : "nada a pagar agora";
    }

    public void ConfirmarChavePix()
    {
        if (!PodeEditarChavePix) return;

        ChavePixTexto = ChavePixTexto.Trim();
        _repo.DefinirChavePix(_membro.Id, ChavePixTexto, TipoChave);
        Carregar();
    }

    public async Task MarcarPagamentoFeitoAsync()
    {
        if (RegistrarCompleto is null || RegistrarParcial is null || !MostrarQrEBotao) return;

        Recado = "";

        // Quanto se está pagando agora. Completo: tudo o que falta. Parcial: o
        // que foi digitado — e um "parcial" que cobre tudo o que falta é o
        // pagamento completo, que também reinicia a contagem das horas.
        var restante = Restante;
        var valor = ValorACobrar(out var problema);

        if (ParcialMarcado)
        {
            if (valor is null)
            {
                Recado = problema ?? "Digite quanto vai ser pago.";
                return;
            }
        }
        else if (restante <= 0)
        {
            Recado = "Não há nada a pagar agora.";
            return;
        }

        var pagaTudo = !ParcialMarcado || valor!.Value >= restante - 0.004;
        var pago = pagaTudo ? restante : valor!.Value;

        try
        {
            if (pagaTudo)
            {
                await RegistrarCompleto(_membro.Id);
                _parcialRecente = 0;
                _dataDoParcialRecente = null;
                _parcialPago = 0;
                AtualizarComUltimoPagamento(DateTime.Now);
            }
            else
            {
                var dataBase = _repo.ObterUltimoPagamento(_membro.Id);
                await RegistrarParcial(_membro.Id, pago);

                _parcialRecente = _parcialPago + pago;
                _dataDoParcialRecente = dataBase;
                _parcialPago = _parcialRecente;
                AtualizarComUltimoPagamento(dataBase);
            }

            // O pagamento sai do caixa do escritório: vira uma saída no
            // Entradas/Saídas. Só depois de o servidor aceitar — lançar antes
            // deixaria uma saída sem pagamento se a conexão caísse no meio.
            if (pago > 0)
            {
                _repo.LancarPagamentoDeSalario(Nome, pago, parcial: !pagaTudo);
                AtualizarResumoDoMes();   // o pagamento de agora já conta no "pago no mês"
                AoLancarPagamento?.Invoke();
            }

            ParcialMarcado = false;
            ValorParcialTexto = "";
        }
        catch (ErroServidor e)
        {
            Recado = e.Message;
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("SalarioLinhaViewModel", ex_);
            Recado = "Não consegui falar com o servidor. Verifique a conexão.";
        }
    }
}
