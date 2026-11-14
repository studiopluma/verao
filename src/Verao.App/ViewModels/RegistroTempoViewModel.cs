using CommunityToolkit.Mvvm.ComponentModel;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>
/// Uma linha da lista de horas — e também o cartão do cronômetro em andamento,
/// que é a mesma coisa com o fim ainda em branco.
/// </summary>
public partial class RegistroTempoViewModel : ViewModelBase
{
    /// <summary>
    /// Nulo quando não há valor cadastrado, ou quando o interruptor do
    /// escritório está desligado — nos dois casos o contador não aparece.
    /// </summary>
    private readonly InfoValorHora? _info;

    public RegistroTempo Registro { get; }

    public Guid Id => Registro.Id;
    public Guid TarefaId => Registro.TarefaId;
    public Guid? ProjetoId { get; }

    public string Tarefa { get; }
    public string Projeto { get; }
    public string Codigo { get; }
    public bool TemCodigo => Codigo.Length > 0;
    public bool TemProjeto => Projeto.Length > 0;

    public string Descricao => Registro.Descricao;
    public bool TemDescricao => Descricao.Length > 0;

    public bool EmAndamento => Registro.EmAndamento;
    public bool Presencial => Registro.Presencial;

    public string DiaTexto => Registro.Inicio.ToString("ddd, dd/MM");

    /// <summary>"09:10 – 11:40", ou "09:10 – agora" enquanto conta.</summary>
    public string HorarioTexto =>
        Registro.Fim is { } f
            ? $"{Registro.Inicio:HH:mm} – {f:HH:mm}"
            : $"{Registro.Inicio:HH:mm} – agora";

    /// <summary>
    /// Muda a cada segundo enquanto o cronômetro corre, e por isso é
    /// propriedade observável em vez de conta feita na hora de desenhar.
    /// </summary>
    [ObservableProperty]
    public partial string DuracaoTexto { get; set; }

    /// <summary>A mesma duração em hh:mm:ss, para o cartão do cronômetro.</summary>
    [ObservableProperty]
    public partial string DuracaoRelogio { get; set; }

    /// <summary>"R$ 42,30 até agora" — só quando há valor por hora e o
    /// interruptor do escritório está ligado.</summary>
    [ObservableProperty]
    public partial string ValorGeradoTexto { get; set; } = "";

    public bool MostrarValor => ValorGeradoTexto.Length > 0;

    /// <summary>Quem trabalhou: o nome, as iniciais e a cor da pessoa. Só a visão de todos mostra.</summary>
    public string Pessoa { get; init; } = "";
    public string PessoaIniciais { get; init; } = "";
    public int PessoaCor { get; init; }

    /// <summary>
    /// A hora é de quem está usando o aplicativo. As dos outros (que o
    /// administrador vê) são só para olhar: corrigir ou excluir hora alheia
    /// seria mexer no que a pessoa declarou, e o servidor também não deixaria
    /// em todos os casos.
    /// </summary>
    public bool Meu { get; init; } = true;

    /// <summary>
    /// Quem pode corrigir ou excluir esta linha: a pessoa, nas próprias horas, e o
    /// administrador, nas de todos (inclusive lançar a de quem esqueceu).
    /// </summary>
    public bool PodeMexer { get; init; } = true;

    /// <summary>Há um pedido de correção de horário desta hora esperando um administrador.</summary>
    public bool PedidoPendente { get; init; }

    /// <summary>Dá para começar uma contagem igual a esta: ainda existe a tarefa.</summary>
    public bool PodeRepetir => Registro.TarefaId != Guid.Empty;

    public RegistroTempoViewModel(Repositorio.RegistroNaLista linha, InfoValorHora? info = null)
    {
        Registro = linha.Registro;
        Tarefa = linha.TarefaTitulo.Length > 0 ? linha.TarefaTitulo : "(tarefa removida)";
        ProjetoId = linha.ProjetoId;
        Projeto = linha.ProjetoNome;
        Codigo = linha.ProjetoCodigo;
        _info = info;
        DuracaoTexto = RegistroTempo.Formatar(Registro.Duracao);
        DuracaoRelogio = RegistroTempo.Relogio(Registro.Duracao);
        AtualizarValor();
    }

    public void AtualizarDuracao()
    {
        var d = Registro.Duracao;
        DuracaoTexto = RegistroTempo.Formatar(d);
        DuracaoRelogio = RegistroTempo.Relogio(d);
        AtualizarValor();
    }

    /// <summary>
    /// O valor ao vivo é horas × valor normal do local, sempre. A hora extra só se apura no fim do
    /// mês (banco de horas mensal): no meio do mês ninguém sabe se esta hora vai virar extra, então
    /// o contador não finge saber. O acréscimo aparece no Salário quando o mês fecha.
    /// </summary>
    private void AtualizarValor()
    {
        if (_info is not { ValorHora: > 0 } info)
        {
            ValorGeradoTexto = "";
            return;
        }

        ValorGeradoTexto = Numeros.FormatarMoeda(Registro.Duracao.TotalHours * info.ValorHora);
    }
}
