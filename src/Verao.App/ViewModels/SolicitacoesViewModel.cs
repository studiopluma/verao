using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>Um pedido de correção de horário na lista, já escrito como a pessoa vai ler.</summary>
public sealed class SolicitacaoItem
{
    public SolicitacaoItem(Repositorio.SolicitacaoNaLista s, string solicitante, string decididoPor, bool podeDecidir)
    {
        Id = s.Id;
        Solicitante = solicitante;
        Tarefa = s.TarefaTitulo.Length > 0 ? s.TarefaTitulo : "(tarefa removida)";
        Codigo = s.ProjetoCodigo;
        De = Descrever(s.InicioAnterior, s.FimAnterior);
        Para = Descrever(s.NovoInicio, s.NovoFim ?? s.FimAnterior, emAndamento: s.NovoFim is null && s.FimAnterior is null);
        Motivo = s.Motivo;
        Pendente = s.Pendente;
        PodeDecidir = podeDecidir && s.Pendente;
        Aprovada = s.Situacao == Repositorio.SolicitacaoAprovada;
        Recusada = s.Situacao == Repositorio.SolicitacaoRecusada;
        PedidoEm = $"Pedido em {s.CriadoEm:dd/MM} às {s.CriadoEm:HH:mm}";

        SituacaoTexto = Aprovada ? "APROVADA" : Recusada ? "RECUSADA" : "AGUARDANDO";
        Decisao = s.Pendente || s.DecididoEm is null
            ? ""
            : $"{(decididoPor.Length > 0 ? decididoPor : "Um administrador")} · {s.DecididoEm:dd/MM} às {s.DecididoEm:HH:mm}";
    }

    public Guid Id { get; }

    /// <summary>Quem pediu. A pessoa que olha o próprio pedido vê "Você".</summary>
    public string Solicitante { get; }

    public string Tarefa { get; }
    public string Codigo { get; }

    /// <summary>O horário que a hora tinha quando o pedido foi feito, e o que se pede.</summary>
    public string De { get; }
    public string Para { get; }

    public string Motivo { get; }
    public bool TemMotivo => Motivo.Length > 0;

    public bool Pendente { get; }
    public bool Aprovada { get; }
    public bool Recusada { get; }
    public bool PodeDecidir { get; }

    public string SituacaoTexto { get; }
    public string PedidoEm { get; }
    public string Decisao { get; }
    public bool TemDecisao => Decisao.Length > 0;

    private static string Descrever(DateTime inicio, DateTime? fim, bool emAndamento = false)
    {
        var comeco = $"{inicio:dd/MM} · {inicio:HH:mm}";
        if (emAndamento || fim is null) return $"{comeco} (cronômetro em andamento)";

        var termino = fim.Value.Date == inicio.Date ? $"{fim:HH:mm}" : $"{fim:dd/MM HH:mm}";
        return $"{comeco} às {termino} ({RegistroTempo.Formatar(fim.Value - inicio)})";
    }
}

/// <summary>
/// A tela de Solicitações: o administrador decide os pedidos de correção de horário
/// da equipe; quem não é administrador acompanha os próprios (aguardando, aprovada ou
/// recusada). Aprovar grava o horário pedido na hora e avisa a tela de Tempo.
/// </summary>
public sealed partial class SolicitacoesViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly Guid _usuarioId;

    public bool EhAdministrador { get; }

    public ObservableCollection<SolicitacaoItem> Itens { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemItens), nameof(NaoTemItens), nameof(Resumo))]
    public partial int Total { get; set; }

    [ObservableProperty] public partial int Pendentes { get; set; }

    [ObservableProperty] public partial string Recado { get; set; } = "";

    public bool TemItens => Total > 0;
    public bool NaoTemItens => Total == 0;

    public string Resumo => Pendentes switch
    {
        0 => "nenhuma aguardando",
        1 => "1 aguardando",
        _ => $"{Pendentes} aguardando"
    };

    public string Subtitulo => EhAdministrador
        ? "Pedidos de correção de horário da equipe. Aprovar grava o novo horário na hora; recusar deixa a hora como está."
        : "Os pedidos de correção de horário que você fez. Um administrador aprova ou recusa; até lá, a hora fica como estava.";

    public string DicaDaListaVazia => EhAdministrador
        ? "Quando alguém pedir para corrigir o horário de uma hora, o pedido aparece aqui."
        : "Para pedir uma correção, abra Tempo e use “corrigir” numa hora sua: mude o dia ou o horário e salve.";

    /// <summary>Avisa a tela de Tempo (e quem mais mostra horas) que um horário mudou.</summary>
    public Action? AoDecidir { get; set; }

    /// <summary>Pergunta (título, mensagem, texto do botão); quem liga é a tela. Sem ela, vale "sim".</summary>
    public Func<string, string, string, Task<bool>>? Confirmar { get; set; }

    /// <param name="administrador">Só para o pré-visualizador e os testes, que não têm sessão.</param>
    /// <param name="usuario">Idem: quem está usando.</param>
    public SolicitacoesViewModel(Repositorio repo, Sessao? sessao = null, bool? administrador = null, Guid? usuario = null)
    {
        _repo = repo;
        EhAdministrador = administrador ?? sessao?.EhAdministrador ?? false;
        _usuarioId = sessao?.Usuario?.Id ?? usuario ?? Guid.Empty;
        Carregar();
    }

    /// <summary>Quantos pedidos pendentes a última leitura viu; -1 antes da primeira.</summary>
    private int _pendentesVistos = -1;

    /// <summary>Leitura pura, como todo carregamento de tela.</summary>
    public void Carregar()
    {
        var pessoas = _repo.ListarPessoasComLogin().ToDictionary(p => p.UsuarioId, p => p.Nome);

        string Nome(Guid? id) =>
            id is not { } g ? ""
            : g == _usuarioId ? "Você"
            : pessoas.TryGetValue(g, out var n) ? n
            : "Alguém do escritório";

        Itens.Clear();
        foreach (var s in _repo.ListarSolicitacoes(_usuarioId, EhAdministrador))
            Itens.Add(new SolicitacaoItem(s, Nome(s.SolicitanteId), Nome(s.DecididoPor), podeDecidir: EhAdministrador));

        Total = Itens.Count;
        var antes = _pendentesVistos;
        Pendentes = Itens.Count(i => i.Pendente);

        // Pedido NOVO chegando para quem decide (não na primeira leitura, nem quando só diminui).
        if (EhAdministrador && antes >= 0 && Pendentes > antes)
            Verao.App.Tema.Sons.Tocar(Verao.App.Tema.Som.PedidoDeCorrecao);
        _pendentesVistos = Pendentes;
        OnPropertyChanged(nameof(Resumo));
    }

    [RelayCommand]
    private void Aprovar(SolicitacaoItem? item)
    {
        if (item is null || !item.PodeDecidir || _usuarioId == Guid.Empty) return;

        var erro = _repo.AprovarSolicitacao(item.Id, _usuarioId);
        Recado = erro ?? "Pedido aprovado: o horário da hora foi corrigido.";
        Carregar();
        if (erro is null) AoDecidir?.Invoke();
    }

    [RelayCommand]
    private async Task Recusar(SolicitacaoItem? item)
    {
        if (item is null || !item.PodeDecidir || _usuarioId == Guid.Empty) return;

        if (Confirmar is not null
            && !await Confirmar("Recusar este pedido?",
                    "A hora continua com o horário que tem. Quem pediu vê o pedido como recusado.", "Recusar"))
            return;

        var erro = _repo.RecusarSolicitacao(item.Id, _usuarioId);
        Recado = erro ?? "Pedido recusado.";
        Carregar();
        AoDecidir?.Invoke();
    }
}
