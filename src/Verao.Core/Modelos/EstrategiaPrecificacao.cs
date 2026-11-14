namespace Verao.Core.Modelos;

/// <summary>
/// As três formas de o formulário público chegar à área de um projeto deste
/// tipo, para multiplicar por <see cref="TipoProjeto.PrecoPorM2"/>.
/// </summary>
public enum EstrategiaPrecificacao
{
    /// <summary>O cliente informa a área total direto.</summary>
    AreaDireta,

    /// <summary>O cliente informa quantos de cada ambiente do catálogo
    /// quer, e a área total sai da soma de quantidade × área média.</summary>
    ComposicaoDeAmbientes,

    /// <summary>O cliente arrasta um controle deslizante escolhendo a área
    /// média da unidade; o sistema estima os ambientes que caberiam ali.</summary>
    Slider
}

/// <summary>Conversão para o texto gravado no banco — o mesmo vocabulário
/// do protótipo original ("area" | "rooms" | "slider"), só para não
/// inventar um terceiro nome para a mesma ideia.</summary>
public static class EstrategiaPrecificacaoTexto
{
    public static string ParaBanco(EstrategiaPrecificacao e) => e switch
    {
        EstrategiaPrecificacao.ComposicaoDeAmbientes => "rooms",
        EstrategiaPrecificacao.Slider => "slider",
        _ => "area"
    };

    public static EstrategiaPrecificacao DoBanco(string texto) => texto switch
    {
        "rooms" => EstrategiaPrecificacao.ComposicaoDeAmbientes,
        "slider" => EstrategiaPrecificacao.Slider,
        _ => EstrategiaPrecificacao.AreaDireta
    };
}
