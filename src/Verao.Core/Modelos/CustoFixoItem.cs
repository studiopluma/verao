namespace Verao.Core.Modelos;

/// <summary>
/// Uma linha de custo fixo mensal: aluguel, pró-labore, salário, licença de
/// software. Passo 1 da Calculadora de Custo Fixo Inicial — a soma destas
/// linhas é o Custo Total Mensal que alimenta o Valor da Hora Técnica.
///
/// Dado financeiro sensível: só administrador lê e altera (mesma razão de
/// `valor_hora` nunca ter virado coluna simples em `membro`).
/// </summary>
public sealed class CustoFixoItem
{
    public Guid Id { get; set; }
    public string Descricao { get; set; } = "";
    public double ValorMensal { get; set; }
    public int Ordem { get; set; }
}
