using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>
/// Uma linha do catálogo de Tipos de Projeto: o nome, o fator m²/hora em
/// uso, e a sugestão que o histórico de projetos concluídos calcularia.
///
/// Diferente do Custo Fixo, esta tela é visível a qualquer membro — o fator
/// não é dinheiro, é produtividade. Só a criação e a exclusão do tipo (e a
/// aplicação da sugestão) exigem administrador, e é a tela que esconde os
/// botões, não o repositório: quem tenta mesmo assim esbarra na política do
/// servidor. O preço por m² (<see cref="PrecoPorM2Texto"/>) segue a mesma
/// regra da sugestão de fator: todo mundo vê, só um administrador aciona o
/// recálculo — ver <see cref="TiposDeProjetoViewModel.PodeRecalcularPrecos"/>.
/// </summary>
public partial class TipoProjetoLinhaViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly TipoProjeto _tipo;

    /// <summary>Só chamado ao excluir — editar um campo não pede recarga da lista inteira.</summary>
    private readonly Action<TipoProjetoLinhaViewModel> _aoExcluir;
    private bool _silencioso = true;

    public Guid Id => _tipo.Id;

    [ObservableProperty] public partial string Nome { get; set; } = "";
    [ObservableProperty] public partial string FatorTexto { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemSugestao))]
    public partial string SugestaoTexto { get; set; } = "";

    public bool TemSugestao => SugestaoTexto.Length > 0;

    // ------------------------------------------------------- formulário público

    /// <summary>
    /// Só leitura para qualquer membro: VHT × Markup ÷ Fator m²/hora deste
    /// tipo, na última vez que um administrador recalculou (ver
    /// <see cref="Verao.Data.Repositorio.RecalcularPrecosDosTipos"/>). Não é
    /// mais digitado aqui — quem quiser mudar o valor muda o Fator m²/hora,
    /// o Custo Fixo ou o Markup, e recalcula.
    /// </summary>
    [ObservableProperty] public partial string PrecoPorM2Texto { get; set; } = "";
    [ObservableProperty] public partial string AreaDiretaTexto { get; set; } = "";
    [ObservableProperty] public partial string AreaSliderTexto { get; set; } = "";
    [ObservableProperty] public partial string QuantidadeTipologiasTexto { get; set; } = "";
    [ObservableProperty] public partial bool MultiplasTipologias { get; set; }

    public bool EhAreaDireta => _tipo.Estrategia == EstrategiaPrecificacao.AreaDireta;
    public bool EhComposicaoDeAmbientes => _tipo.Estrategia == EstrategiaPrecificacao.ComposicaoDeAmbientes;
    public bool EhSlider => _tipo.Estrategia == EstrategiaPrecificacao.Slider;

    /// <summary>Nome do grupo dos três radiobutões de estratégia desta
    /// linha — um por tipo, para não desmarcar o de outro (mesmo motivo do
    /// Fixo/Por hora em <see cref="ProdutividadeLinhaViewModel"/>).</summary>
    public string GrupoEstrategia => Id.ToString();

    /// <summary>Os ambientes usam "composição de ambientes" e "slider".</summary>
    public bool UsaAmbientes => EhComposicaoDeAmbientes || EhSlider;

    public ObservableCollection<AmbienteLinhaViewModel> Ambientes { get; } = [];
    public bool TemAmbientes => Ambientes.Count > 0;

    public TipoProjetoLinhaViewModel(TipoProjeto tipo, Repositorio repo, Action<TipoProjetoLinhaViewModel> aoExcluir)
    {
        _tipo = tipo;
        _repo = repo;
        _aoExcluir = aoExcluir;

        Nome = tipo.Nome;
        FatorTexto = Numeros.ComVirgula(tipo.FatorM2Hora, 2);
        AtualizarSugestaoTexto();

        PrecoPorM2Texto = Numeros.ComVirgula(tipo.PrecoPorM2, 2);
        AreaDiretaTexto = Numeros.ComVirgula(tipo.AreaDireta, 1);
        AreaSliderTexto = Numeros.ComVirgula(tipo.AreaSlider, 1);
        QuantidadeTipologiasTexto = Math.Max(1, tipo.QuantidadeTipologias).ToString();
        MultiplasTipologias = tipo.MultiplasTipologias;

        foreach (var a in tipo.Ambientes)
            Ambientes.Add(new AmbienteLinhaViewModel(a, Gravar, RemoverAmbiente));

        _silencioso = false;
    }

    private void AtualizarSugestaoTexto()
    {
        SugestaoTexto = _tipo.FatorSugerido is not { } s
            ? ""
            : _tipo.TemSugestaoParaAplicar
                ? $"Sugestão: {Numeros.ComVirgula(s, 2)} m²/h, a partir dos últimos " +
                  $"{_tipo.FatorSugeridoAmostra} projetos concluídos."
                : "";
    }

    public void ConfirmarNome()
    {
        Nome = Nome.Trim();
        if (Nome.Length == 0) Nome = _tipo.Nome;
        Gravar();
    }

    public void ConfirmarFator()
    {
        var v = Numeros.Ler(FatorTexto, _tipo.FatorM2Hora);
        FatorTexto = Numeros.ComVirgula(v, 2);
        Gravar();
    }

    /// <summary>
    /// Olha o histórico de projetos concluídos deste tipo e propõe um fator
    /// novo. Não muda nada sozinho — só preenche <see cref="SugestaoTexto"/>
    /// para a pessoa decidir.
    /// </summary>
    [RelayCommand]
    private void RecalcularSugestao()
    {
        _repo.RecalcularSugestaoDeFator(_tipo.Id);
        RecarregarDoBanco();
    }

    [RelayCommand]
    private void AplicarSugestao()
    {
        _repo.AplicarFatorSugerido(_tipo.Id);
        RecarregarDoBanco();
    }

    [RelayCommand]
    private void DefinirEstrategia(string qual)
    {
        _tipo.Estrategia = qual switch
        {
            "rooms" => EstrategiaPrecificacao.ComposicaoDeAmbientes,
            "slider" => EstrategiaPrecificacao.Slider,
            _ => EstrategiaPrecificacao.AreaDireta
        };
        OnPropertyChanged(nameof(EhAreaDireta));
        OnPropertyChanged(nameof(EhComposicaoDeAmbientes));
        OnPropertyChanged(nameof(EhSlider));
        OnPropertyChanged(nameof(UsaAmbientes));
        Gravar();
    }

    public void ConfirmarAreaDireta()
    {
        var v = Numeros.Ler(AreaDiretaTexto, _tipo.AreaDireta);
        AreaDiretaTexto = Numeros.ComVirgula(v, 1);
        Gravar();
    }

    public void ConfirmarAreaSlider()
    {
        var v = Numeros.Ler(AreaSliderTexto, _tipo.AreaSlider);
        AreaSliderTexto = Numeros.ComVirgula(v, 1);
        Gravar();
    }

    public void ConfirmarQuantidadeTipologias()
    {
        var v = (int)Numeros.Ler(QuantidadeTipologiasTexto, _tipo.QuantidadeTipologias);
        v = Math.Clamp(v, 1, 20);
        QuantidadeTipologiasTexto = v.ToString();
        Gravar();
    }

    partial void OnMultiplasTipologiasChanged(bool value)
    {
        if (_silencioso) return;
        Gravar();
    }

    [RelayCommand]
    private void NovoAmbiente()
    {
        var ambiente = new AmbientePrecificacao { Nome = "Novo ambiente", AreaMedia = 10 };
        _tipo.Ambientes.Add(ambiente);
        Ambientes.Add(new AmbienteLinhaViewModel(ambiente, Gravar, RemoverAmbiente));
        Gravar();
        OnPropertyChanged(nameof(TemAmbientes));
    }

    private void RemoverAmbiente(AmbienteLinhaViewModel linha)
    {
        _tipo.Ambientes.RemoveAll(a => a.Id == linha.Id);
        Ambientes.Remove(linha);
        Gravar();
        OnPropertyChanged(nameof(TemAmbientes));
    }

    [RelayCommand]
    private void Excluir()
    {
        _silencioso = true;
        _repo.ExcluirTipoDeProjeto(_tipo.Id);
        _aoExcluir(this);
    }

    /// <summary>Relê o tipo do banco — a sugestão e o fator vigente mudam por fora dos campos.</summary>
    private void RecarregarDoBanco()
    {
        if (_repo.ObterTipoDeProjeto(_tipo.Id) is not { } atualizado)
            return;

        _tipo.FatorM2Hora = atualizado.FatorM2Hora;
        _tipo.FatorSugerido = atualizado.FatorSugerido;
        _tipo.FatorSugeridoAmostra = atualizado.FatorSugeridoAmostra;
        _tipo.FatorSugeridoCalculadoEm = atualizado.FatorSugeridoCalculadoEm;
        _tipo.PrecoPorM2 = atualizado.PrecoPorM2;

        _silencioso = true;
        FatorTexto = Numeros.ComVirgula(_tipo.FatorM2Hora, 2);
        PrecoPorM2Texto = Numeros.ComVirgula(_tipo.PrecoPorM2, 2);
        _silencioso = false;

        AtualizarSugestaoTexto();
    }

    private void Gravar()
    {
        if (_silencioso) return;

        _tipo.Nome = Nome;
        _tipo.FatorM2Hora = Numeros.Ler(FatorTexto, _tipo.FatorM2Hora);
        // PrecoPorM2 não é mais gravado daqui: é só leitura na tela, gravado
        // exclusivamente por RecalcularPrecosDosTipos.
        _tipo.AreaDireta = Numeros.Ler(AreaDiretaTexto, _tipo.AreaDireta);
        _tipo.AreaSlider = Numeros.Ler(AreaSliderTexto, _tipo.AreaSlider);
        _tipo.MultiplasTipologias = MultiplasTipologias;
        _tipo.QuantidadeTipologias = Math.Max(1, (int)Numeros.Ler(QuantidadeTipologiasTexto, _tipo.QuantidadeTipologias));
        _repo.SalvarTipoDeProjeto(_tipo);
    }
}
