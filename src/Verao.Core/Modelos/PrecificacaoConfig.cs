namespace Verao.Core.Modelos;

/// <summary>
/// Passo 4 da Calculadora de Custo Fixo Inicial: o fator que eleva o Custo
/// Seco para cobrir impostos variáveis, margem de negociação e lucro real.
/// Uma linha só por escritório.
///
/// Mesma sensibilidade do Custo Fixo: só administrador lê e altera.
/// </summary>
public sealed class PrecificacaoConfig
{
    public Guid Id { get; set; }
    public double Markup { get; set; } = 2.0;
}
