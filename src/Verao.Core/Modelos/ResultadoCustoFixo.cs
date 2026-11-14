namespace Verao.Core.Modelos;

/// <summary>
/// O resultado de ponta a ponta da Calculadora de Custo Fixo Inicial: dos
/// custos mensais e da produtividade da equipe até o Piso de Venda. Nunca é
/// gravado no banco — é sempre recalculado na hora a partir dos itens, para
/// nunca existir um número desatualizado esquecido numa coluna.
/// </summary>
public readonly record struct ResultadoCustoFixo(
    double CustoTotalMensal,
    double HorasProdutivasMes,

    /// <summary>Valor da Hora Técnica: Custo Total Mensal ÷ Horas Produtivas.</summary>
    double Vht,

    double HorasPedagio,

    /// <summary>Horas de Pedágio × VHT — o custo de "ligar os motores".</summary>
    double CustoSeco,

    double Markup,

    /// <summary>Custo Seco × Markup — o mínimo que cobre qualquer projeto.</summary>
    double PisoDeVenda)
{
    /// <summary>
    /// Valor do metro quadrado para um tipo de projeto, já com a mesma
    /// margem do Piso embutida — a parte variável do orçamento não pode
    /// vender a metragem no custo puro enquanto o resto carrega markup.
    /// Nulo quando o tipo não tem fator definido ainda.
    /// </summary>
    public double? ValorPorM2(TipoProjeto tipo) =>
        tipo.FatorM2Hora > 0 ? Vht * Markup / tipo.FatorM2Hora : null;

    /// <summary>Piso de Venda + (área construída × valor do m² do tipo).</summary>
    public double? PrecoMinimo(TipoProjeto tipo, double areaConstruida) =>
        ValorPorM2(tipo) is { } valorM2 ? PisoDeVenda + areaConstruida * valorM2 : null;
}
