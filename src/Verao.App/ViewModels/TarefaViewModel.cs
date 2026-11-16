using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>Alguém com o cronômetro correndo numa tarefa: o que o cartão mostra.</summary>
public sealed record ContandoNaTarefa(string Nome, string Iniciais, int Cor)
{
    public string Dica => $"{Nome} está contando tempo nesta tarefa";
}

/// <summary>Um cartão do quadro.</summary>
public partial class TarefaViewModel : ViewModelBase
{
    public Guid Id { get; }
    public Guid? ProjetoId { get; }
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
    /// <param name="cor">A cor guardada do PROJETO da tarefa (0 = ninguém escolheu).</param>
    /// <param name="gravarCor">Quem grava a cor escolhida na etiqueta: recebe o id do projeto, não o da tarefa.</param>
    public TarefaViewModel(Repositorio.TarefaNoQuadro dados,
                           DateOnly? prazoCalculado = null,
                           bool? atrasadaCalculada = null,
                           int cor = 0,
                           Action<Guid, int>? gravarCor = null)
    {
        var t = dados.Tarefa;
        Id = t.Id;
        _gravarCor = gravarCor;
        ProjetoId = t.ProjetoId;
        // A etiqueta é do PROJETO: todas as tarefas dele têm a mesma, e é a mesma
        // do cartão do projeto (mesma chave para a cor automática).
        Cor = CoresDoAplicativo.Valer(cor, t.ProjetoId ?? t.Id);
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

    private readonly Action<Guid, int>? _gravarCor;

    // ------------------------------------------------------------ cronômetro

    /// <summary>
    /// O botão de play aparece nas tarefas "A fazer" e "Em andamento", e só
    /// nelas: em tarefa concluída não faz sentido começar a contar, e o quadro
    /// decide pelo nome da coluna (ver <c>TarefasViewModel.AlternarTempo</c>).
    /// </summary>
    [ObservableProperty]
    public partial bool PodeContar { get; set; }

    /// <summary>O cronômetro de quem está usando o aplicativo está correndo AQUI. O botão vira "parar".</summary>
    [ObservableProperty]
    public partial bool EuContando { get; set; }

    /// <summary>Comentários de outras pessoas que ainda não li nesta tarefa (o selo no cartão).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemComentariosNaoLidos), nameof(ComentariosNaoLidosTexto))]
    public partial int ComentariosNaoLidos { get; set; }

    public bool TemComentariosNaoLidos => ComentariosNaoLidos > 0;
    public string ComentariosNaoLidosTexto => ComentariosNaoLidos > 9 ? "9+" : ComentariosNaoLidos.ToString();

    /// <summary>Quem mais (e quem, inclusive eu) tem o cronômetro correndo nesta tarefa.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemContando))]
    public partial IReadOnlyList<ContandoNaTarefa> Contando { get; set; } = [];

    public bool TemContando => Contando.Count > 0;

    /// <summary>Quem decide o que o play faz (mover de coluna, iniciar, parar) é o quadro.</summary>
    public Func<TarefaViewModel, Task>? AoAlternarTempo { get; set; }

    [RelayCommand]
    private Task AlternarTempo() => AoAlternarTempo?.Invoke(this) ?? Task.CompletedTask;

    /// <summary>
    /// A cor da etiqueta do cartão: a do projeto da tarefa (a escolhida, ou a
    /// automática do identificador dele quando ninguém escolheu). Mudar aqui
    /// muda o projeto, e com ele todas as tarefas dele.
    /// </summary>
    [ObservableProperty]
    public partial int Cor { get; set; }

    [RelayCommand]
    private void DefinirCor(int cor)
    {
        if (cor == Cor || ProjetoId is not { } projeto) return;
        Cor = cor;
        _gravarCor?.Invoke(projeto, cor);
    }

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
