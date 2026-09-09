namespace Verao.Core.Modelos;

public enum SituacaoProjeto
{
    /// <summary>Em execução.</summary>
    Ativo = 0,

    /// <summary>Parado por decisão do cliente, aprovação ou pagamento.</summary>
    Pausado = 1,

    /// <summary>Entregue.</summary>
    Concluido = 2,

    /// <summary>Fora da vista, mas sem perder o histórico.</summary>
    Arquivado = 3
}
