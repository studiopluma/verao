namespace Verao.Core.Modelos;

/// <summary>
/// Uma pessoa (ou papel) que compõe as horas produtivas do escritório —
/// Passo 2 da Calculadora de Custo Fixo Inicial. Não é o custo dela: é
/// quanto tempo ela disponibiliza e a que ritmo, para chegar às Horas
/// Produtivas do Mês que dividem o Custo Total Mensal.
///
/// Pode apontar para o cadastro de Equipe, ou ficar solta com um nome
/// digitado — nem toda linha da conta precisa ser uma pessoa cadastrada.
///
/// Mesma sensibilidade do Custo Fixo: só administrador lê e altera.
/// </summary>
public sealed class LinhaProdutividade
{
    public Guid Id { get; set; }
    public Guid? MembroId { get; set; }
    public string Nome { get; set; } = "";

    public double JornadaHorasDia { get; set; } = 8;
    public int DiasSemana { get; set; } = 5;

    /// <summary>
    /// Fração do tempo de fato disponível para projeto, de 0 a 100. O resto
    /// é WhatsApp, marketing, gestão — tempo real, mas que os projetos não
    /// podem pagar como se fosse desenho.
    /// </summary>
    public double ProdutividadePct { get; set; } = 100;

    public int Ordem { get; set; }

    /// <summary>
    /// Falso = valor fixo por mês (pró-labore, salário). Verdadeiro = valor
    /// por hora, multiplicado pelas horas produtivas dela no mês para virar
    /// custo mensal — a mesma conta de quem fatura por hora.
    /// </summary>
    public bool RemuneracaoPorHora { get; set; }

    /// <summary>Só usado quando <see cref="RemuneracaoPorHora"/> é falso (pró-labore fixo).</summary>
    public double ValorRemuneracao { get; set; }

    /// <summary>
    /// Só usados quando <see cref="RemuneracaoPorHora"/> é verdadeiro. Dois
    /// valores, não um, porque o local muda quanto a hora vale — e a pessoa
    /// diz qual dos dois valeu em cada cronômetro, ao apertar "Iniciar"
    /// (ver servidor/24_hora_extra_local_trabalho.sql: a localização nunca é
    /// adivinhada sozinha).
    /// </summary>
    public double ValorHoraRemoto { get; set; }
    public double ValorHoraPresencial { get; set; }

    /// <summary>
    /// Quanto a hora além da jornada do dia vale a mais — 1 é "nada a mais",
    /// até o administrador decidir outro número. Multiplica o valor que
    /// estava valendo na hora (remoto ou presencial), não um terceiro valor
    /// à parte.
    /// </summary>
    public double MultiplicadorHoraExtra { get; set; } = 1;

    /// <summary>Semanas por mês tratadas como constante: 52 ÷ 12.</summary>
    private const double SemanasPorMes = 52.0 / 12.0;

    public double HorasProdutivasMes =>
        JornadaHorasDia * DiasSemana * SemanasPorMes * (ProdutividadePct / 100.0);

    /// <summary>
    /// O que esta pessoa custa por mês, pronto para entrar no Custo Total
    /// Mensal — é isto, e não o valor digitado direto, que a conta usa. No
    /// modo por hora, os dois valores (remoto e presencial) não têm como
    /// dizer sozinhos qual pesa mais no mês sem saber quantas horas de cada
    /// tipo — a média dos dois é a estimativa que não exige adivinhar isso.
    /// </summary>
    public double CustoMensal => RemuneracaoPorHora
        ? (ValorHoraRemoto + ValorHoraPresencial) / 2.0 * HorasProdutivasMes
        : ValorRemuneracao;
}
