using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;

namespace Verao.App.ViewModels;

/// <summary>
/// Uma categoria de Entradas/Saídas, como a tela a enxerga: serve ao seletor de
/// cada linha e à lista de categorias que a pessoa edita. "Sem categoria" é
/// uma delas (de <see cref="Id"/> nulo), para o seletor ter sempre uma opção
/// que desfaz a escolha.
/// </summary>
public partial class CategoriaItem : ViewModelBase
{
    private readonly Action<CategoriaItem>? _aoRenomear;
    private readonly Action<CategoriaItem>? _aoExcluir;
    private readonly Action<CategoriaItem>? _aoMudarCor;
    private string _nomeGravado;

    /// <summary>Nulo em "Sem categoria".</summary>
    public Guid? Id { get; }

    public bool EhNenhuma => Id is null;

    /// <summary>Posição na lista de cores (1 a 10), ou uma cor personalizada
    /// (ver <see cref="CoresDoAplicativo"/>). Zero em "Sem categoria".</summary>
    [ObservableProperty] public partial int Cor { get; set; }

    [ObservableProperty] public partial string Nome { get; set; }

    /// <summary>A faixa de cores aberta embaixo desta categoria, no painel de edição.</summary>
    [ObservableProperty] public partial bool EscolhendoCor { get; set; }

    public CategoriaItem(Guid? id, string nome, int cor,
        Action<CategoriaItem>? aoRenomear = null, Action<CategoriaItem>? aoExcluir = null,
        Action<CategoriaItem>? aoMudarCor = null)
    {
        Id = id;
        Cor = cor;
        _nomeGravado = nome;
        Nome = nome;
        _aoRenomear = aoRenomear;
        _aoExcluir = aoExcluir;
        _aoMudarCor = aoMudarCor;
    }

    /// <summary>Ao sair do campo do nome. Nome vazio volta ao anterior em vez de
    /// apagar a categoria — apagar tem botão próprio.</summary>
    public void ConfirmarNome()
    {
        var novo = Nome.Trim();
        if (novo.Length == 0) novo = _nomeGravado;

        Nome = novo;
        if (novo == _nomeGravado) return;

        _nomeGravado = novo;
        _aoRenomear?.Invoke(this);
    }

    [RelayCommand]
    private void AlternarCores() => EscolhendoCor = !EscolhendoCor;

    /// <summary>Grava a cor escolhida e fecha a faixa. Duas categorias podem
    /// ter a mesma cor se a pessoa quiser — só a pizza fica mais difícil de ler.</summary>
    [RelayCommand]
    private void DefinirCor(int cor)
    {
        EscolhendoCor = false;
        if (cor == Cor) return;

        Cor = cor;
        _aoMudarCor?.Invoke(this);
    }

    [RelayCommand]
    private void Excluir() => _aoExcluir?.Invoke(this);
}

/// <summary>Uma linha da legenda da pizza, já com os textos prontos.</summary>
public sealed record LegendaLinha(string Nome, int Cor, string ValorTexto, string PercentualTexto);
