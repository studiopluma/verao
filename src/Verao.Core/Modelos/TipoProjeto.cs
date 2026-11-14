namespace Verao.Core.Modelos;

/// <summary>
/// Um tipo de projeto do escritório: "Residencial", "Comercial", "Reforma".
/// Guarda o fator de produtividade que converte o Valor da Hora Técnica em
/// valor por metro quadrado — quantos m² a equipe entrega, em média, por
/// hora de trabalho.
///
/// É o mesmo catálogo que o gerador de formulário público de precificação
/// vai usar quando chegar a vez dele: nasce aqui, no financeiro, para não
/// existir duas listas de tipos de projeto dizendo coisas diferentes.
/// </summary>
public sealed class TipoProjeto
{
    public Guid Id { get; set; }
    public string Nome { get; set; } = "";

    /// <summary>O fator em uso agora. Só muda quando alguém aplica a sugestão.</summary>
    public double FatorM2Hora { get; set; }

    /// <summary>
    /// O que o histórico de projetos concluídos deste tipo indicaria, se
    /// recalibrasse agora. Nulo enquanto não há projetos concluídos o
    /// bastante — nunca é aplicado sozinho, é sempre uma sugestão à espera
    /// de alguém decidir.
    /// </summary>
    public double? FatorSugerido { get; set; }

    /// <summary>Quantos projetos concluídos entraram na média da sugestão.</summary>
    public int FatorSugeridoAmostra { get; set; }

    public DateTime? FatorSugeridoCalculadoEm { get; set; }

    /// <summary>Desligado some das listas de escolha, sem perder o histórico.</summary>
    public bool Ativo { get; set; } = true;

    public DateTime CriadoEm { get; set; } = DateTime.Now;

    /// <summary>Há uma sugestão pronta e ela difere do que está em uso.</summary>
    public bool TemSugestaoParaAplicar =>
        FatorSugerido is { } f && Math.Abs(f - FatorM2Hora) > 0.0001;

    // ------------------------------------------------------- formulário público

    /// <summary>Como o formulário público chega à área do projeto, para
    /// multiplicar por <see cref="PrecoPorM2"/>.</summary>
    public EstrategiaPrecificacao Estrategia { get; set; } = EstrategiaPrecificacao.AreaDireta;

    /// <summary>
    /// Preço por m² usado só pelo formulário público — uma estimativa que o
    /// cliente final vê no site, independente do fator m²/hora interno que
    /// alimenta o Custo Fixo. Os dois convivem porque respondem perguntas
    /// diferentes: um estima o preço de venda hoje, o outro mede a
    /// produtividade da equipe ao longo do tempo.
    /// </summary>
    public double PrecoPorM2 { get; set; }

    /// <summary>Área usada quando a estratégia é "área direta".</summary>
    public double AreaDireta { get; set; }

    /// <summary>Área média escolhida no controle deslizante da estratégia "slider".</summary>
    public double AreaSlider { get; set; }

    /// <summary>Este tipo aceita mais de uma planta no mesmo projeto — um
    /// prédio com apartamentos de dois e de três quartos, por exemplo.</summary>
    public bool MultiplasTipologias { get; set; }

    /// <summary>Quantas tipologias existem, quando <see cref="MultiplasTipologias"/> está ligado.</summary>
    public int QuantidadeTipologias { get; set; } = 1;

    /// <summary>Catálogo de ambientes usado pelas estratégias "composição de
    /// ambientes" e "slider" — ver <see cref="AmbientePrecificacao"/>.</summary>
    public List<AmbientePrecificacao> Ambientes { get; set; } = [];
}
