using System.Collections.ObjectModel;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using Verao.Core;

namespace Verao.App.ViewModels;

/// <summary>Uma coluna da régua: um dia.</summary>
public sealed class DiaViewModel : ViewModelBase
{
    public required DateOnly Data { get; init; }
    public required bool EhUtil { get; init; }
    public required bool EhFolgaMarcada { get; init; }
    public required bool EhHoje { get; init; }
    public required double Altura { get; init; }
    public required double Largura { get; init; }
    public required bool MostrarNumero { get; init; }
    public required bool MostrarInicial { get; init; }

    /// <summary>
    /// O que aparece ao parar o ponteiro sobre a coluna. Vazio no cronograma do
    /// template, onde o dia não pode virar folga: prometer um menu que não abre
    /// é pior que não prometer nada.
    /// </summary>
    public string? Dica { get; init; }

    public string Numero => Data.Day.ToString();
    public string Inicial => Data.ToString("ddd")[..1].ToUpperInvariant();
    public bool NaoUtil => !EhUtil;

    public string DescricaoMenu => EhFolgaMarcada
        ? "Voltar a ser dia de trabalho"
        : "Marcar como dia sem trabalho";

    public bool PodeAlternar => EhFolgaMarcada || !IsFimDeSemana;
    public bool IsFimDeSemana => Data.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
}

/// <summary>Rótulo de uma semana, acima dos dias.</summary>
public sealed class SemanaViewModel
{
    public required string Rotulo { get; init; }
    public required double Largura { get; init; }
}

public partial class BarraViewModel : ViewModelBase
{
    public required Guid Id { get; init; }
    public required string Titulo { get; init; }
    public required string ProjetoCodigo { get; init; }
    public required string Responsavel { get; init; }

    public required DateOnly Inicio { get; init; }
    public required DateOnly Fim { get; init; }
    public required int DiasUteis { get; init; }

    public required double X { get; init; }
    public required double Y { get; init; }

    /// <summary>
    /// Muda enquanto a barra é esticada com o mouse. Só ao soltar é que o
    /// valor vira duração gravada e a cadeia se reorganiza — recarregar a cada
    /// pixel destruiria o próprio elemento que está sendo arrastado.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LarguraPreenchida), nameof(TituloDentro),
                              nameof(TituloFora), nameof(TituloAntes),
                              nameof(TituloDepois), nameof(Direita))]
    public partial double Largura { get; set; }

    /// <summary>Verdadeiro enquanto a barra está sendo arrastada.</summary>
    [ObservableProperty]
    public partial bool Arrastando { get; set; }

    /// <summary>
    /// Posição e tamanho do fantasma tracejado mostrado durante o arrasto.
    /// Nada é gravado enquanto ele existe; ao soltar é que o plano muda.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MargemFantasma), nameof(MostrarFantasma))]
    public partial double DeslocamentoFantasma { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrarFantasma))]
    public partial double LarguraFantasma { get; set; }

    public Thickness MargemFantasma => new(DeslocamentoFantasma, 0, 0, 0);
    public bool MostrarFantasma => LarguraFantasma > 0;

    /// <summary>Quanto do checklist já foi marcado, de 0 a 1.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LarguraPreenchida), nameof(TemProgresso))]
    public partial double Progresso { get; set; }

    public double LarguraPreenchida => Largura * Math.Clamp(Progresso, 0, 1);
    public bool TemProgresso => Progresso > 0;

    public required bool Concluida { get; init; }
    public required bool Atrasada { get; init; }
    public required int ChecklistTotal { get; init; }
    public required int ChecklistFeitos { get; init; }

    public string ProgressoTexto => ChecklistTotal == 0
        ? (Concluida ? "concluída" : "sem checklist")
        : $"{ChecklistFeitos} de {ChecklistTotal} itens";

    public double Direita => X + Largura;
    public Thickness Margem => new(X, 5, 0, 5);

    public string Periodo =>
        $"{Inicio:dd MMM} — {Fim:dd MMM} · {DiasUteis} " +
        (DiasUteis == 1 ? "dia útil" : "dias úteis") + $" · {ProgressoTexto}";

    public bool TemResponsavel => !string.IsNullOrWhiteSpace(Responsavel);

    /// <summary>
    /// Onde o gráfico acaba. Sem isso não há como saber que um rótulo vai
    /// morrer na borda da tela — e as tarefas do fim do plano são justamente
    /// as que ficavam ilegíveis.
    /// </summary>
    public required double LarguraDoGrafico { get; init; }

    // ------------------------------------------------------ onde cabe o texto
    //
    // Medir texto de verdade exigiria o motor de desenho, que o ViewModel não
    // tem e não deve ter. Estas contas são estimativas por número de letras,
    // com folga: errar para mais joga o rótulo para fora da barra, que é
    // legível; errar para menos o espreme lá dentro cortado em três letras,
    // que foi o defeito.

    private const double PorLetra = 6.6;        // fonte 12
    private const double PorLetraMiuda = 5.4;   // fonte 9,5, do código e da sigla
    private const double Respiro = 12;          // entre a barra e o texto de fora

    private double LarguraDoCodigo =>
        ProjetoCodigo.Length == 0 ? 0 : ProjetoCodigo.Length * PorLetraMiuda + 7;

    private double LarguraDoResponsavel =>
        TemResponsavel ? Responsavel.Length * PorLetraMiuda + 7 : 0;

    private double LarguraDoResumoFora => ResumoFora.Length * PorLetra;

    /// <summary>
    /// O título só entra na barra quando cabe inteiro, com o código da etapa e
    /// a sigla de quem faz. Antes bastava a barra ter 150px, e uma tarefa de
    /// nome comprido virava "Orçamento de marc…" dentro de uma barra apertada.
    /// </summary>
    public bool TituloDentro =>
        Largura >= 18 + LarguraDoCodigo + Titulo.Length * PorLetra + LarguraDoResponsavel;

    public bool TituloFora => !TituloDentro;

    /// <summary>
    /// Rótulo à esquerda da barra, quando à direita ele seria cortado pela
    /// borda. Só vale se houver espaço à esquerda: numa barra encurralada dos
    /// dois lados, à direita ao menos o começo do nome aparece.
    /// </summary>
    public bool TituloAntes =>
        TituloFora
        && Direita + Respiro + LarguraDoResumoFora > LarguraDoGrafico
        && X >= LarguraDoRotuloAntes + Respiro;

    public bool TituloDepois => TituloFora && !TituloAntes;

    // Os 12 a mais são o respiro de dentro da caixinha do rótulo, que existe
    // para a seta de dependência não passar por cima do texto e riscá-lo.
    public double LarguraDoRotuloAntes => Math.Min(260, LarguraDoResumoFora + 12);

    public Thickness MargemRotuloAntes => new(-(LarguraDoRotuloAntes + Respiro), 0, 0, 0);

    public string ResumoFora =>
        string.IsNullOrEmpty(ProjetoCodigo) ? Titulo : $"{ProjetoCodigo} · {Titulo}";
}

/// <summary>
/// Seta ligando uma tarefa à seguinte. O caminho é ortogonal: sai pela direita
/// da anterior, dá a volta e entra pela esquerda da seguinte.
/// </summary>
public sealed class LigacaoViewModel
{
    public required double X1 { get; init; }
    public required double Y1 { get; init; }
    public required double X2 { get; init; }
    public required double Y2 { get; init; }

    private const double Saida = 12;      // quanto anda para fora da barra
    private const double Entrada = 10;    // quanto sobra antes da ponta

    public Points Pontos
    {
        get
        {
            var pontos = new List<Point> { new(X1, Y1), new(X1 + Saida, Y1) };

            if (X2 - Entrada >= X1 + Saida)
            {
                // Cabe seguir em frente: desce na vertical e entra reto.
                pontos.Add(new Point(X1 + Saida, Y2));
            }
            else
            {
                // A seguinte começa à esquerda: contorna por baixo da linha,
                // volta e só então entra — é a volta das setas de cronograma.
                var meio = Y1 + (Y2 - Y1) / 2;
                pontos.Add(new Point(X1 + Saida, meio));
                pontos.Add(new Point(X2 - Entrada, meio));
                pontos.Add(new Point(X2 - Entrada, Y2));
            }

            pontos.Add(new Point(X2 - Entrada, Y2));
            pontos.Add(new Point(X2 - 4, Y2));
            return new Points(pontos);
        }
    }

    /// <summary>Ponta da seta, um triângulo apontando para a barra seguinte.</summary>
    public Points Ponta => new(new[]
    {
        new Point(X2, Y2),
        new Point(X2 - 6, Y2 - 4),
        new Point(X2 - 6, Y2 + 4)
    });
}

/// <summary>
/// O desenho de Gantt, sem saber de onde vêm as tarefas.
///
/// Existem duas telas com este mesmo gráfico: o cronograma do projeto, que
/// mexe em tarefas de verdade, e o do template, que é uma simulação — "se este
/// template começasse hoje, terminaria quando?". O desenho, as setas, a régua e
/// o arrasto são idênticos nos dois; o que muda é o que acontece ao soltar a
/// barra. Manter duas cópias do gráfico significava consertar cada defeito duas
/// vezes, e a segunda cópia sempre ficava para trás.
///
/// Quem herda enche <see cref="Barras"/> e chama <see cref="MontarRegua"/> e
/// <see cref="LigarBarras"/> dentro do próprio <see cref="Carregar"/>.
/// </summary>
public abstract partial class GanttViewModel : ViewModelBase
{
    public const double AlturaLinha = 40;

    /// <summary>
    /// Largura de um dia. Não é fixa: ela é calculada para o período escolhido
    /// caber na largura disponível, o que dispensa rolagem lateral.
    /// </summary>
    [ObservableProperty]
    public partial double LarguraDia { get; set; } = 30;

    /// <summary>Largura útil da área do gráfico, informada pela tela.</summary>
    protected double LarguraDisponivel { get; private set; } = 900;

    public void DefinirLarguraDisponivel(double largura)
    {
        if (largura < 200 || Math.Abs(largura - LarguraDisponivel) < 1)
            return;

        LarguraDisponivel = largura;
        Carregar();
    }

    public ObservableCollection<BarraViewModel> Barras { get; } = [];
    public ObservableCollection<LigacaoViewModel> Ligacoes { get; } = [];
    public ObservableCollection<DiaViewModel> Dias { get; } = [];
    public ObservableCollection<SemanaViewModel> Semanas { get; } = [];

    [ObservableProperty] public partial double LarguraTotal { get; set; }
    [ObservableProperty] public partial double AlturaTotal { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemBarras))]
    public partial int Total { get; set; }

    public bool TemBarras => Total > 0;

    /// <summary>Primeiro dia da régua. Converte posição em data e vice-versa.</summary>
    public DateOnly Origem { get; protected set; }

    public CalendarioTrabalho Calendario { get; protected set; } = new();

    /// <summary>Data correspondente a uma posição horizontal na régua.</summary>
    public DateOnly DataEm(double x) => Origem.AddDays((int)Math.Floor(x / LarguraDia));

    /// <summary>
    /// Se o botão direito num dia oferece marcar folga. Falso no template: a
    /// folga é do escritório inteiro, e mexer nela de dentro de um template
    /// surpreenderia quem só queria simular um prazo.
    /// </summary>
    public virtual bool PodeMarcarDiaSemTrabalho => true;

    public abstract void Carregar();

    public abstract void RedimensionarAte(Guid tarefaId, DateOnly novoFim);
    public abstract void MoverPara(Guid tarefaId, DateOnly novoInicio);
    public abstract void MoverInicioPara(Guid tarefaId, DateOnly novoInicio);
    public abstract void AbrirTarefa(Guid tarefaId);
    public abstract void ExcluirTarefa(Guid tarefaId);
    public abstract void AlternarDiaSemTrabalho(DiaViewModel dia);

    // --------------------------------------------------------------- desenho

    /// <summary>
    /// Monta a régua de dias e de semanas e fixa a escala. Precisa ser chamado
    /// antes de criar as barras: é aqui que <see cref="LarguraDia"/> nasce, e
    /// as barras são medidas com ela.
    /// </summary>
    protected void MontarRegua(DateOnly origem, DateOnly fim,
                               CalendarioTrabalho calendario, DateOnly hoje, int linhas)
    {
        // Pixel inteiro de propósito: uma largura quebrada (tipo 27,43px) faz
        // cada coluna da régua arredondar sozinha ao ser desenhada, e esse
        // arredondamento se acumula da esquerda para a direita. A barra, que
        // usa a mesma largura numa conta só (dia × LarguraDia), acaba cada vez
        // mais longe de onde a régua realmente desenhou aquele dia.
        var totalDias = fim.DayNumber - origem.DayNumber + 1;
        LarguraDia = Math.Max(3, Math.Floor(LarguraDisponivel / totalDias));

        Origem = origem;
        Calendario = calendario;

        AlturaTotal = linhas * AlturaLinha;
        LarguraTotal = totalDias * LarguraDia;

        var dica = PodeMarcarDiaSemTrabalho
            ? "Botão direito para marcar dia sem trabalho"
            : null;

        for (var d = origem; d <= fim; d = d.AddDays(1))
        {
            Dias.Add(new DiaViewModel
            {
                Data = d,
                EhUtil = calendario.EhDiaUtil(d),
                EhFolgaMarcada = calendario.EhFolgaMarcada(d),
                EhHoje = d == hoje,
                Altura = AlturaTotal,
                Largura = LarguraDia,
                MostrarNumero = LarguraDia >= 16,
                MostrarInicial = LarguraDia >= 24,
                Dica = dica
            });
        }

        // Rótulo por semana, alinhado às segundas
        var cursor = origem;
        while (cursor <= fim)
        {
            var fimSemana = cursor;
            while (fimSemana < fim && fimSemana.AddDays(1).DayOfWeek != DayOfWeek.Monday)
                fimSemana = fimSemana.AddDays(1);

            var dias = fimSemana.DayNumber - cursor.DayNumber + 1;
            Semanas.Add(new SemanaViewModel
            {
                Rotulo = cursor.ToString("dd MMM").ToUpperInvariant(),
                Largura = dias * LarguraDia
            });

            cursor = fimSemana.AddDays(1);
        }
    }

    /// <summary>
    /// Liga cada barra à da tarefa anterior. Uma seta por dependente: duas
    /// tarefas ligadas à mesma anterior geram duas setas, saindo do mesmo ponto.
    /// </summary>
    protected void LigarBarras(Func<Guid, Guid?> anteriorDe)
    {
        var posicao = Barras.ToDictionary(b => b.Id);

        foreach (var barra in Barras)
        {
            if (anteriorDe(barra.Id) is not { } anteriorId) continue;
            if (!posicao.TryGetValue(anteriorId, out var de)) continue;

            Ligacoes.Add(new LigacaoViewModel
            {
                X1 = de.Direita,
                Y1 = de.Y + AlturaLinha / 2,
                X2 = barra.X,
                Y2 = barra.Y + AlturaLinha / 2
            });
        }
    }
}
