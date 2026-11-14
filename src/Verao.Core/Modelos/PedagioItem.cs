namespace Verao.Core.Modelos;

/// <summary>
/// Uma tarefa que acontece em todo e qualquer projeto, do tamanho que for:
/// briefing, visita técnica, levantamento métrico, prancha de prefeitura.
/// Passo 3 da Calculadora de Custo Fixo Inicial — a soma das horas destas
/// linhas, vezes o Valor da Hora Técnica, é o Custo Seco de "ligar os
/// motores" de qualquer projeto, antes de saber o tamanho da obra.
///
/// Mesma sensibilidade do Custo Fixo: só administrador lê e altera.
/// </summary>
public sealed class PedagioItem
{
    public Guid Id { get; set; }
    public string Nome { get; set; } = "";
    public double Horas { get; set; }
    public int Ordem { get; set; }
}
