using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>
/// O catálogo de Tipos de Projeto: nome, o fator m²/hora que converte o
/// Valor da Hora Técnica em valor por metro quadrado, e as regras de preço
/// do formulário público (área direta / composição de ambientes / slider).
/// Visível a qualquer membro — ver <see cref="TipoProjetoLinhaViewModel"/>
/// para o porquê.
///
/// O preço por m² de cada tipo e o Piso de Venda vigente são só leitura
/// para quem não administra: quem grava esses dois números é sempre
/// <see cref="Repositorio.RecalcularPrecosDosTipos"/>, acionado pelo botão
/// "recalcular preços" — visível só para <see cref="PodeRecalcularPrecos"/>.
/// A proteção de verdade não está aqui (o repositório aceita a chamada de
/// qualquer um): é a tela que esconde o botão de quem não deveria vê-lo.
///
/// O resto do formulário público — cabeçalho, campos do cliente, perguntas
/// e tema — mora em Clientes › Briefing (<see cref="BriefingViewModel"/>),
/// não aqui: ver o comentário de
/// <see cref="Verao.Core.Modelos.FormularioPrecificacao"/> para o porquê da
/// divisão. O bloco "Selecionar tipo de projeto" de lá depende deste
/// catálogo, então todo tipo criado ou excluído aqui avisa o Briefing pelo
/// callback recebido no construtor.
/// </summary>
public partial class TiposDeProjetoViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly Sessao? _sessao;
    private readonly Action? _aoCatalogoMudar;

    public ObservableCollection<TipoProjetoLinhaViewModel> Tipos { get; } = [];

    public bool TemTipos => Tipos.Count > 0;

    public bool PodeRecalcularPrecos => _sessao?.EhAdministrador ?? false;

    [ObservableProperty] public partial string PisoDeVendaVigenteTexto { get; set; } = "";

    public TiposDeProjetoViewModel(Repositorio repo, Action? aoCatalogoMudar = null, Sessao? sessao = null)
    {
        _repo = repo;
        _sessao = sessao;
        _aoCatalogoMudar = aoCatalogoMudar;
        Carregar();
    }

    public void Carregar()
    {
        Tipos.Clear();
        foreach (var t in _repo.ListarTiposDeProjeto(incluirInativos: true))
            Tipos.Add(new TipoProjetoLinhaViewModel(t, _repo, Remover));

        PisoDeVendaVigenteTexto = Numeros.FormatarMoeda(_repo.PisoDeVendaVigente());

        OnPropertyChanged(nameof(TemTipos));
    }

    /// <summary>
    /// Recalcula, para todo o catálogo, o preço por m² e o Piso de Venda
    /// vigente a partir da Calculadora de Custo Fixo Inicial — e relê cada
    /// linha para a tela mostrar o número novo. Só existe para quem
    /// administra; o botão que chama isto já vem escondido dos demais.
    /// </summary>
    [RelayCommand]
    private void RecalcularPrecos()
    {
        if (!PodeRecalcularPrecos) return;

        _repo.RecalcularPrecosDosTipos();
        Carregar();
    }

    [RelayCommand]
    private void NovoTipo()
    {
        var id = _repo.CriarTipoDeProjeto("Novo tipo");
        var criado = _repo.ObterTipoDeProjeto(id)!;
        Tipos.Add(new TipoProjetoLinhaViewModel(criado, _repo, Remover));
        OnPropertyChanged(nameof(TemTipos));

        // O bloco "Selecionar tipo de projeto" do Briefing precisa saber do
        // tipo novo.
        _aoCatalogoMudar?.Invoke();
    }

    private void Remover(TipoProjetoLinhaViewModel linha)
    {
        Tipos.Remove(linha);
        OnPropertyChanged(nameof(TemTipos));
        _aoCatalogoMudar?.Invoke();
    }
}
