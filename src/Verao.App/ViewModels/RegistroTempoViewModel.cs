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

    public RegistroTempoViewModel(Repositorio.RegistroNaLista linha)
    {
        Registro = linha.Registro;
        Tarefa = linha.TarefaTitulo.Length > 0 ? linha.TarefaTitulo : "(tarefa removida)";
        ProjetoId = linha.ProjetoId;
        Projeto = linha.ProjetoNome;
        Codigo = linha.ProjetoCodigo;
        DuracaoTexto = RegistroTempo.Formatar(Registro.Duracao);
        DuracaoRelogio = RegistroTempo.Relogio(Registro.Duracao);
    }

    public void AtualizarDuracao()
    {
        var d = Registro.Duracao;
        DuracaoTexto = RegistroTempo.Formatar(d);
        DuracaoRelogio = RegistroTempo.Relogio(d);
    }
}
