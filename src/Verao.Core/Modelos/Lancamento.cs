namespace Verao.Core.Modelos;

/// <summary>
/// Dinheiro entrando ou saindo do escritório: honorário recebido, boleto
/// pago, conta de consumo. A maior parte chega pelo robô de WhatsApp que lê
/// comprovante de Pix/boleto e confirma com a pessoa antes de gravar — por
/// isso <see cref="Origem"/> e <see cref="TextoOcr"/>, que servem de trilha
/// caso a leitura automática precise ser conferida depois.
/// </summary>
public sealed class Lancamento
{
    public Guid Id { get; set; }
    public TipoLancamento Tipo { get; set; }
    public double Valor { get; set; }
    public string Descricao { get; set; } = "";

    /// <summary>Quem pagou (numa entrada) ou quem recebeu (numa saída).</summary>
    public string NomeContraparte { get; set; } = "";
    public string BancoOrigem { get; set; } = "";
    public DateTime? DataTransacao { get; set; }

    /// <summary>"manual" (digitado na tela) ou "whatsapp" (lido de comprovante).</summary>
    public string Origem { get; set; } = "manual";

    /// <summary>Só existe em lançamentos vindos do WhatsApp — o texto bruto que a
    /// leitura automática extraiu do comprovante, guardado para conferência.</summary>
    public string TextoOcr { get; set; } = "";

    public DateTime CriadoEm { get; set; }

    /// <summary>A categoria que a pessoa deu a este lançamento. Nulo é o caso
    /// normal — o robô de WhatsApp só lê o comprovante, e quem classifica é a
    /// pessoa na tela.</summary>
    public Guid? CategoriaId { get; set; }

    /// <summary>Ainda não aconteceu: a parcela que o cliente vai pagar, a conta
    /// fixa do mês que vem. É uma entrada ou saída de verdade, só marcada — e a
    /// pessoa a troca por realizada quando o dinheiro entra ou sai. Não conta no
    /// saldo de hoje, só no projetado.</summary>
    public bool Previsto { get; set; }
}

/// <summary>
/// Um grupo de lançamentos do escritório (Equipe, Marcenaria, Casa...). O
/// gráfico de pizza separa as saídas por elas.
/// </summary>
public sealed class CategoriaLancamento
{
    /// <summary>Quantas cores da lista do aplicativo as categorias oferecem.</summary>
    public const int CoresNaPaleta = CoresDoAplicativo.ParaCategorias;

    public Guid Id { get; set; }
    public string Nome { get; set; } = "";

    /// <summary>De 1 a <see cref="CoresNaPaleta"/>: a posição na lista, e não
    /// a cor em si, que muda com a hora do dia. Ou uma cor personalizada, no
    /// formato descrito em <see cref="CoresDoAplicativo"/>.</summary>
    public int Cor { get; set; } = 1;
}

public enum TipoLancamento { Entrada, Saida }

/// <summary>Converte entre o enum e o texto gravado no banco ('entrada'/'saida') —
/// o mesmo texto que o robô de WhatsApp grava direto no servidor, então os
/// dois lados precisam concordar exatamente com essas duas palavras.</summary>
public static class TipoLancamentoTexto
{
    public static TipoLancamento DoBanco(string valor) => valor switch
    {
        "saida" => TipoLancamento.Saida,
        _ => TipoLancamento.Entrada
    };

    public static string ParaBanco(TipoLancamento tipo) =>
        tipo == TipoLancamento.Saida ? "saida" : "entrada";
}
