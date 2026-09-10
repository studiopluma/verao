using CommunityToolkit.Mvvm.ComponentModel;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>Um cartão do quadro.</summary>
public partial class TarefaViewModel : ViewModelBase
{
    public Guid Id { get; }
    public string Titulo { get; }
    public string ProjetoNome { get; }
    public string ProjetoCodigo { get; }
    public string ResponsavelIniciais { get; }
    public Prioridade Prioridade { get; }
    public DateOnly? Prazo { get; }
    public int ChecklistTotal { get; }
    public int ChecklistFeitos { get; }
    public bool Concluida { get; }

    [ObservableProperty]
    public partial Guid ColunaId { get; set; }

    /// <summary>
    /// Marcada para apagar em lote. Existe só na tela: nada disto vai para o
    /// banco, e uma recarga do quadro desmarca tudo — o que é certo, porque
    /// depois de uma recarga estes já não são os mesmos cartões.
    /// </summary>
    [ObservableProperty]
    public partial bool Selecionada { get; set; }

    /// <summary>O quadro pede para ser avisado, para recontar as marcadas.</summary>
    public Action? SelecaoMudou { get; set; }

    partial void OnSelecionadaChanged(bool value) => SelecaoMudou?.Invoke();

    /// <param name="prazoCalculado">
    /// O fim que sai do cronograma. O prazo não é mais um valor guardado: ele
    /// é consequência do início, da duração e da corrente de dependências, e
    /// muda sozinho quando uma tarefa atrasa. Guardá-lo obrigava o aplicativo
    /// a regravar o banco só para desenhar a tela — e quadro e cronograma
    /// discordavam sempre que isso não acontecia na hora certa.
    /// </param>
    public TarefaViewModel(Repositorio.TarefaNoQuadro dados,
                           DateOnly? prazoCalculado = null,
                           bool? atrasadaCalculada = null)
    {
        var t = dados.Tarefa;
        Id = t.Id;
        Titulo = t.Titulo;
        ColunaId = t.ColunaId;
        Prioridade = t.Prioridade;
        Prazo = prazoCalculado ?? t.Prazo;
        Concluida = t.ConcluidaEm is not null;
        ProjetoNome = dados.ProjetoNome;
        ProjetoCodigo = dados.ProjetoCodigo;
        ResponsavelIniciais = dados.ResponsavelIniciais;
        ChecklistTotal = dados.ChecklistTotal;
        ChecklistFeitos = dados.ChecklistFeitos;

        var hoje = DateOnly.FromDateTime(DateTime.Today);
        Atrasada = atrasadaCalculada ?? t.EstaAtrasada(hoje);
        PrazoTexto = FormatarPrazo(Prazo, hoje, Concluida);
    }

    public bool Atrasada { get; }
    public string PrazoTexto { get; }

    public bool TemProjeto => !string.IsNullOrWhiteSpace(ProjetoCodigo);
    public bool TemPrazo => Prazo is not null;
    public bool TemResponsavel => !string.IsNullOrWhiteSpace(ResponsavelIniciais);
    public bool TemChecklist => ChecklistTotal > 0;
    public string ChecklistTexto => $"{ChecklistFeitos}/{ChecklistTotal}";
    public double ChecklistFracao => ChecklistTotal == 0 ? 0 : (double)ChecklistFeitos / ChecklistTotal;

    public bool PrioridadeAlta => Prioridade == Prioridade.Alta;
    public bool PrioridadeMedia => Prioridade == Prioridade.Media;
    public bool PrioridadeBaixa => Prioridade == Prioridade.Baixa;

    private static string FormatarPrazo(DateOnly? prazo, DateOnly hoje, bool concluida)
    {
        if (prazo is not { } p) return "";
        if (concluida) return p.ToString("dd MMM");

        var dias = p.DayNumber - hoje.DayNumber;
        return dias switch
        {
            0 => "hoje",
            1 => "amanhã",
            -1 => "ontem",
            < 0 => $"{-dias} dias atrás",
            <= 7 => $"em {dias} dias",
            _ => p.ToString("dd MMM")
        };
    }
}
