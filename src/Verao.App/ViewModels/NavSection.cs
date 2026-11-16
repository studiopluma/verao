using CommunityToolkit.Mvvm.ComponentModel;

namespace Verao.App.ViewModels;

/// <summary>
/// Um item da barra lateral. Pode ser uma folha, que abre um módulo
/// (<see cref="Conteudo"/> preenchido e <see cref="Indentado"/> ligado
/// quando mora dentro de um grupo), ou um cabeçalho de grupo — uma linha só
/// para organizar, sem tela própria: existe para juntar folhas relacionadas
/// (como Projetos, Tarefas, Cronograma e Templates dentro de "Gestão de
/// Projetos") sob um rótulo comum.
///
/// O grupo não dobra: é um cartão fixo, no mesmo desenho do cartão de
/// identidade, e cada grupo é um cartão separado do outro. Como a lista é
/// plana, cada item precisa saber se é o topo, o meio ou o fim do seu cartão
/// (para a borda e o canto arredondado caírem só onde ele abre e fecha) e se
/// leva o afastamento do cartão anterior — quem preenche isso é
/// <see cref="MainViewModel"/>, depois de montar a lista.
/// </summary>
public partial class NavSection : ObservableObject
{
    /// <summary>Quantas mensagens não lidas esta tela tem (o selo ao lado do nome). Zero: sem selo.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemNaoLidas), nameof(NaoLidasTexto))]
    public partial int NaoLidas { get; set; }

    public bool TemNaoLidas => NaoLidas > 0;

    /// <summary>"9+" para não alargar o menu quando a conversa acumula.</summary>
    public string NaoLidasTexto => NaoLidas > 9 ? "9+" : NaoLidas.ToString();

    public required string Title { get; init; }

    /// <summary>Conteúdo mostrado ao selecionar. O ViewLocator escolhe a tela.
    /// Nulo quando esta linha é só um cabeçalho de grupo.</summary>
    public ViewModelBase? Conteudo { get; init; }

    /// <summary>Puxada para a direita, por morar dentro de um grupo.</summary>
    public bool Indentado { get; init; }

    /// <summary>O cabeçalho do grupo a que esta folha pertence, se houver.</summary>
    public NavSection? Grupo { get; init; }

    /// <summary>Linha só de organização, sem módulo próprio.</summary>
    public bool EhCabecalho => Conteudo is null;

    /// <summary>Primeira linha do bloco (o cabeçalho), meio, ou última folha.</summary>
    public bool GrupoTopo { get; set; }
    public bool GrupoMeio { get; set; }
    public bool GrupoFim { get; set; }

    /// <summary>Abre um cartão (grupo ou item solto) que não é o primeiro da
    /// lista: leva o afastamento do cartão de cima.</summary>
    public bool SeparadoAcima { get; set; }
}
