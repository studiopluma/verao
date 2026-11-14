using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>Uma reunião na lista: o resumo se edita ali mesmo e grava ao sair do campo.</summary>
public sealed partial class ReuniaoItemViewModel : ObservableObject
{
    private readonly Repositorio _repo;
    private readonly Action _aoMudar;
    private readonly Reuniao _reuniao;
    private string _resumoGravado;

    public ReuniaoItemViewModel(ReuniaoNumerada n, Repositorio repo, Action aoMudar)
    {
        _repo = repo;
        _aoMudar = aoMudar;
        _reuniao = n.Reuniao;
        Rotulo = n.Rotulo;
        Data = n.Reuniao.RealizadaEm.ToString("dd/MM/yyyy");
        Resumo = _resumoGravado = n.Reuniao.Resumo;
    }

    public Guid Id => _reuniao.Id;
    public string Rotulo { get; }
    public string Data { get; }

    [ObservableProperty] public partial string Resumo { get; set; }

    /// <summary>Chamado ao sair do campo. Só grava se mudou: sair do campo sem digitar nada não escreve.</summary>
    public void ConfirmarResumo()
    {
        if (Resumo == _resumoGravado) return;
        _reuniao.Resumo = Resumo;
        _repo.SalvarReuniao(_reuniao);
        _resumoGravado = Resumo;
        _aoMudar();
    }
}

/// <summary>
/// A aba Acompanhamento da tela do projeto (1.0): dados do cliente (vindos de Contatos), reuniões
/// numeradas, propostas de layout com limite, e o e-mail mensal para copiar.
///
/// Carregar só LÊ. Gravar acontece nos comandos e no sair-do-campo, nunca ao desenhar a tela.
/// </summary>
public sealed partial class AcompanhamentoProjetoViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly Guid _projetoId;
    private readonly Func<Contato?> _cliente;
    private readonly Func<string> _nomeDoProjeto;
    private readonly Func<string> _nomeDoCliente;
    private readonly Action _aoMudar;

    public AcompanhamentoProjetoViewModel(Guid projetoId, Repositorio repo, Func<Contato?> cliente,
                                          Func<string> nomeDoProjeto, Func<string> nomeDoCliente, Action aoMudar)
    {
        _projetoId = projetoId;
        _repo = repo;
        _cliente = cliente;
        _nomeDoProjeto = nomeDoProjeto;
        _nomeDoCliente = nomeDoCliente;
        _aoMudar = aoMudar;
        Carregar();
    }

    // ------------------------------------------------------------------ cliente

    public Contato? ClienteDeContatos => _cliente();
    public bool TemClienteCadastrado => ClienteDeContatos is not null;
    public string ClienteNome => ClienteDeContatos?.Nome is { Length: > 0 } n ? n : _nomeDoCliente();
    public string ClienteEmail => Ou(ClienteDeContatos?.Email);
    public string ClienteTelefone => Ou(ClienteDeContatos?.Telefone);

    public string ClienteEndereco
    {
        get
        {
            if (ClienteDeContatos is not { } c) return "—";
            var rua = string.Join(", ", new[] { c.Logradouro, c.Numero, c.Complemento }.Where(x => x.Length > 0));
            var cidade = string.Join(" - ", new[] { c.Bairro, c.Cidade, c.Uf }.Where(x => x.Length > 0));
            var tudo = string.Join(" · ", new[] { rua, cidade }.Where(x => x.Length > 0));
            return tudo.Length > 0 ? tudo : "—";
        }
    }

    private static string Ou(string? s) => string.IsNullOrWhiteSpace(s) ? "—" : s;

    /// <summary>Releitura do cliente, depois de a ficha Dados trocar o contato.</summary>
    public void AtualizarCliente()
    {
        OnPropertyChanged(nameof(ClienteDeContatos));
        OnPropertyChanged(nameof(TemClienteCadastrado));
        OnPropertyChanged(nameof(ClienteNome));
        OnPropertyChanged(nameof(ClienteEmail));
        OnPropertyChanged(nameof(ClienteTelefone));
        OnPropertyChanged(nameof(ClienteEndereco));
        OnPropertyChanged(nameof(Para));
        AtualizarEmail();
    }

    // ----------------------------------------------------------------- reuniões

    public ObservableCollection<ReuniaoItemViewModel> Reunioes { get; } = [];
    public bool TemReunioes => Reunioes.Count > 0;

    public IReadOnlyList<string> TiposDeReuniao { get; } = ["Vídeo", "Presencial", "Telefone"];

    [ObservableProperty] public partial int TipoNovaIndice { get; set; }
    [ObservableProperty] public partial DateTime? DataNova { get; set; } = DateTime.Today;
    [ObservableProperty] public partial string ResumoNovo { get; set; } = "";

    private static TipoReuniao TipoDoIndice(int i) => i switch
    {
        1 => TipoReuniao.Presencial,
        2 => TipoReuniao.Telefone,
        _ => TipoReuniao.Video,
    };

    [RelayCommand]
    private void AdicionarReuniao()
    {
        var data = DataNova is { } d ? DateOnly.FromDateTime(d) : DateOnly.FromDateTime(DateTime.Today);
        _repo.AdicionarReuniao(_projetoId, TipoDoIndice(TipoNovaIndice), data, ResumoNovo.Trim());
        ResumoNovo = "";
        Carregar();
        _aoMudar();
    }

    [RelayCommand]
    private void ExcluirReuniao(ReuniaoItemViewModel? item)
    {
        if (item is null) return;
        _repo.ExcluirReuniao(item.Id);
        Carregar();
        _aoMudar();
    }

    // ---------------------------------------------------------------- propostas

    [ObservableProperty] public partial int PropostasEnviadas { get; set; }
    [ObservableProperty] public partial int PropostasContratadas { get; set; }

    private bool _carregando;

    partial void OnPropostasEnviadasChanged(int value) => AoMudarPropostas();
    partial void OnPropostasContratadasChanged(int value) => AoMudarPropostas();

    private void AoMudarPropostas()
    {
        OnPropertyChanged(nameof(PropostasTexto));
        OnPropertyChanged(nameof(PassouDoLimite));
        OnPropertyChanged(nameof(AvisoDeLimite));
        AtualizarEmail();
        if (_carregando) return;

        _repo.SalvarPropostas(_projetoId, PropostasEnviadas, PropostasContratadas);
        _aoMudar();
    }

    private AcompanhamentoProjeto Atual => new()
    {
        ProjetoId = _projetoId,
        PropostasEnviadas = PropostasEnviadas,
        PropostasContratadas = PropostasContratadas,
    };

    public string PropostasTexto => PropostasContratadas > 0
        ? $"{PropostasEnviadas} de {PropostasContratadas}"
        : $"{PropostasEnviadas}";

    public bool PassouDoLimite => Atual.PassouDoLimite;

    public string AvisoDeLimite => Atual.PassouDoLimite
        ? $"Passou do contratado em {Atual.Excedentes}. Vale combinar o acréscimo com o cliente."
        : "";

    [RelayCommand]
    private void MaisUmaProposta() => PropostasEnviadas++;

    [RelayCommand]
    private void MenosUmaProposta() => PropostasEnviadas = Math.Max(0, PropostasEnviadas - 1);

    [RelayCommand]
    private void MaisUmaContratada() => PropostasContratadas++;

    [RelayCommand]
    private void MenosUmaContratada() => PropostasContratadas = Math.Max(0, PropostasContratadas - 1);

    // ------------------------------------------------------------- e-mail mensal

    /// <summary>
    /// "Para quem e sobre qual projeto", sempre visível ao lado do texto: o e-mail sai SÓ da ficha
    /// que está aberta, e quem copia confere os dois nomes antes de colar (decisão do dono).
    /// </summary>
    public string Para => $"{ClienteNome} — {_nomeDoProjeto()}";

    [ObservableProperty] public partial string EmailMensal { get; set; } = "";

    [ObservableProperty] public partial string RecadoEmail { get; set; } = "";

    public bool TemRecadoEmail => RecadoEmail.Length > 0;
    partial void OnRecadoEmailChanged(string value) => OnPropertyChanged(nameof(TemRecadoEmail));

    private void AtualizarEmail() =>
        EmailMensal = Verao.Core.Modelos.EmailMensal.Montar(
            ClienteNome, _nomeDoProjeto(), Numeracao.Numerar(_reunioesCrus), Atual);

    private List<Reuniao> _reunioesCrus = [];

    /// <summary>Chamado pela tela depois de copiar o texto para a área de transferência.</summary>
    public void AvisarCopiado() =>
        RecadoEmail = $"Texto copiado. Confira: é para {ClienteNome}, projeto {_nomeDoProjeto()}.";

    // ------------------------------------------------------------------ leitura

    /// <summary>Leitura pura (não grava nada).</summary>
    public void Carregar()
    {
        _carregando = true;
        try
        {
            var numeradas = _repo.ListarReunioes(_projetoId);
            _reunioesCrus = numeradas.Select(n => n.Reuniao).ToList();

            Reunioes.Clear();
            // A mais recente primeiro: é a que a pessoa quer ver ao abrir a aba.
            foreach (var n in numeradas.AsEnumerable().Reverse())
                Reunioes.Add(new ReuniaoItemViewModel(n, _repo, () => { AtualizarEmail(); _aoMudar(); }));
            OnPropertyChanged(nameof(TemReunioes));

            var a = _repo.ObterAcompanhamento(_projetoId);
            PropostasEnviadas = a.PropostasEnviadas;
            PropostasContratadas = a.PropostasContratadas;
        }
        finally
        {
            _carregando = false;
        }

        AtualizarEmail();
        OnPropertyChanged(nameof(Para));
    }
}
