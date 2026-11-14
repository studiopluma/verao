using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>
/// Uma linha do fluxo de caixa, editável na própria lista — mesmo padrão das
/// linhas do Custo Fixo Inicial. Um lançamento vindo do WhatsApp
/// (<see cref="VeioDoWhatsapp"/>) pode ser corrigido aqui do mesmo jeito que
/// um digitado à mão; a diferença aparece só como um selo na tela.
/// </summary>
public partial class LancamentoLinhaViewModel : ViewModelBase
{
    private readonly Lancamento _lancamento;
    private readonly Repositorio _repo;
    private readonly Action _aoMudar;
    private readonly Action<LancamentoLinhaViewModel> _aoExcluir;

    public Guid Id => _lancamento.Id;
    public bool VeioDoWhatsapp => _lancamento.Origem == "whatsapp";
    public string TextoOcr => _lancamento.TextoOcr;

    /// <summary>Nome do grupo dos dois RadioButton (Entrada/Saída) desta
    /// linha — precisa ser único por linha, senão marcar uma desmarca a de
    /// outro lançamento na lista inteira.</summary>
    public string GrupoTipo => Id.ToString();

    [ObservableProperty] public partial bool EhSaida { get; set; }

    /// <summary>Ainda não aconteceu (a parcela do cliente, a conta fixa do mês que
    /// vem). Não entra no saldo de hoje, só no projetado.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TipoTexto))]
    public partial bool Previsto { get; set; }
    [ObservableProperty] public partial string Descricao { get; set; } = "";
    [ObservableProperty] public partial string NomeContraparte { get; set; } = "";
    [ObservableProperty] public partial string BancoOrigem { get; set; } = "";
    [ObservableProperty] public partial string ValorTexto { get; set; } = "";
    [ObservableProperty] public partial string DataTexto { get; set; } = "";

    public double ValorAtual => Numeros.Ler(ValorTexto, _lancamento.Valor);
    public bool EhEntradaAtual => !EhSaida;
    public string TipoTexto => (EhSaida ? "Saída" : "Entrada") + (Previsto ? " prev." : "");
    public DateTime CriadoEm => _lancamento.CriadoEm;

    /// <summary>A data como está na tela agora (ainda que não gravada): é por
    /// ela que o filtro de período e o gráfico enxergam a linha.</summary>
    public DateTime? DataAtual =>
        DateTime.TryParse(DataTexto, out var d) ? d.Date : _lancamento.DataTransacao;

    /// <summary>O que a busca procura: descrição, nome e banco, sem acento nem
    /// diferença entre maiúscula e minúscula.</summary>
    public string TextoDeBusca =>
        Normalizar($"{Descricao} {NomeContraparte} {BancoOrigem} {(EhSaida && Categoria is { EhNenhuma: false } c ? c.Nome : "")}");

    /// <summary>As categorias do escritório, a mesma lista para todas as linhas.
    /// A primeira é "Sem categoria".</summary>
    public IReadOnlyList<CategoriaItem> Categorias { get; }

    /// <summary>Escolher outra grava na hora, como trocar entrada por saída.</summary>
    [ObservableProperty] public partial CategoriaItem? Categoria { get; set; }

    private bool _pronta;

    /// <summary>
    /// Nulo nunca é uma escolha da pessoa — "Sem categoria" é um item da lista.
    /// Nulo é o seletor avisando que o item dele saiu da lista (ao recarregar,
    /// ou ao apagar a categoria). Gravar isso apagaria a categoria do
    /// lançamento, em silêncio, a cada atualização da tela.
    /// </summary>
    partial void OnCategoriaChanged(CategoriaItem? value)
    {
        if (_pronta && value is not null) Confirmar();
    }

    /// <summary>A categoria foi apagada: a linha fica sem ela, sem gravar de novo —
    /// o repositório já soltou o lançamento ao excluir.</summary>
    public void SoltarCategoria(CategoriaItem nenhuma)
    {
        _pronta = false;
        Categoria = nenhuma;
        _pronta = true;
    }

    public static string Normalizar(string texto)
    {
        var decomposto = texto.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(decomposto.Length);
        foreach (var c in decomposto)
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)
                != System.Globalization.UnicodeCategory.NonSpacingMark)
                sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    public LancamentoLinhaViewModel(Lancamento l, Repositorio repo, IReadOnlyList<CategoriaItem> categorias,
        Action aoMudar,
        Action<LancamentoLinhaViewModel> aoExcluir)
    {
        _lancamento = l;
        _repo = repo;
        _aoMudar = aoMudar;
        _aoExcluir = aoExcluir;

        EhSaida = l.Tipo == TipoLancamento.Saida;
        Previsto = l.Previsto;
        Descricao = l.Descricao;
        NomeContraparte = l.NomeContraparte;
        BancoOrigem = l.BancoOrigem;
        ValorTexto = Numeros.ComVirgula(l.Valor, 2);
        DataTexto = l.DataTransacao?.ToString("dd/MM/yyyy") ?? "";

        Categorias = categorias;
        Categoria = categorias.FirstOrDefault(c => c.Id == l.CategoriaId) ?? categorias[0];
        _pronta = true;
    }

    /// <summary>
    /// As quatro opções do botão de tipo: entrada, saída, entrada prevista e
    /// saída prevista. Trocar uma prevista por "entrada" ou "saída" é o que a
    /// marca como realizada — o dinheiro entrou, ou saiu, de fato.
    /// </summary>
    [RelayCommand]
    private void DefinirTipo(string qual)
    {
        EhSaida = qual is "saida" or "saida_prevista";
        Previsto = qual is "entrada_prevista" or "saida_prevista";

        OnPropertyChanged(nameof(EhEntradaAtual));
        OnPropertyChanged(nameof(TipoTexto));
        Confirmar();
    }

    /// <summary>Grava a linha como está na tela agora. Chamado pelo
    /// code-behind da View ao perder o foco de qualquer campo — mesmo padrão
    /// das linhas do Custo Fixo Inicial.</summary>
    public void Confirmar()
    {
        var valor = Numeros.Ler(ValorTexto, _lancamento.Valor);
        ValorTexto = Numeros.ComVirgula(valor, 2);

        DateTime? data = DateTime.TryParse(DataTexto, out var d) ? d.Date : null;
        DataTexto = data?.ToString("dd/MM/yyyy") ?? "";

        _lancamento.Tipo = EhSaida ? TipoLancamento.Saida : TipoLancamento.Entrada;
        _lancamento.Previsto = Previsto;
        _lancamento.Descricao = Descricao;
        _lancamento.NomeContraparte = NomeContraparte;
        _lancamento.BancoOrigem = BancoOrigem;
        _lancamento.Valor = valor;
        _lancamento.DataTransacao = data;
        // Nulo aqui é o seletor que perdeu o item (ver OnCategoriaChanged): a
        // categoria que o lançamento já tinha continua valendo.
        if (Categoria is not null)
            _lancamento.CategoriaId = Categoria.Id;

        _repo.SalvarLancamento(_lancamento);
        _aoMudar();
    }

    [RelayCommand]
    private void Excluir()
    {
        _repo.ExcluirLancamento(Id);
        _aoExcluir(this);
    }
}
