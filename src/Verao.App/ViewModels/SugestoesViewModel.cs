using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>Uma sugestão na lista, com os votos e o que a pessoa que olha pode fazer com ela.</summary>
public sealed partial class SugestaoItem : ObservableObject
{
    public SugestaoItem(Repositorio.SugestaoNaLista s, bool podeApagar)
    {
        Id = s.Id;
        Texto = s.Texto;
        CriadoEm = s.CriadoEm;
        Likes = s.Likes;
        Deslikes = s.Deslikes;
        MeuVoto = s.MeuVoto;
        PodeApagar = podeApagar;
    }

    public Guid Id { get; }
    public string Texto { get; }

    /// <summary>Só ordena "mais recentes": a tela não mostra autor nem data.</summary>
    public DateTime CriadoEm { get; }
    public bool PodeApagar { get; }

    public int Likes { get; }
    public int Deslikes { get; }

    /// <summary>1 curti, -1 não curti, 0 sem voto — de quem está olhando.</summary>
    public int MeuVoto { get; }

    public bool Curti => MeuVoto == 1;
    public bool NaoCurti => MeuVoto == -1;

    /// <summary>Likes menos deslikes: é o que ordena "mais votadas".</summary>
    public int Saldo => Likes - Deslikes;
}

/// <summary>
/// A tela de sugestões: um campo para escrever a sua e a lista das de todos que
/// usam o Verão (de qualquer escritório, sem nome de autor), com like e deslike. Um voto por pessoa por sugestão: votar de novo
/// no mesmo lado tira o voto, e votar no outro lado troca.
/// </summary>
public sealed partial class SugestoesViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly Guid _usuarioId;

    public ObservableCollection<SugestaoItem> Itens { get; } = [];

    public int LimiteDeCaracteres => Repositorio.TamanhoMaximoDaSugestao;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeEnviar), nameof(ContadorTexto))]
    public partial string Texto { get; set; } = "";

    [ObservableProperty] public partial string Recado { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemItens), nameof(Resumo))]
    public partial int Total { get; set; }

    /// <summary>Mais votadas primeiro, ou mais recentes primeiro.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PorVotos), nameof(PorData))]
    public partial bool OrdenarPorData { get; set; }

    public bool PorData => OrdenarPorData;
    public bool PorVotos => !OrdenarPorData;

    public bool TemItens => Total > 0;
    public string Resumo => Total == 1 ? "1 sugestão" : $"{Total} sugestões";
    public bool PodeEnviar => Texto.Trim().Length > 0 && _usuarioId != Guid.Empty;
    public string ContadorTexto => $"{Texto.Length}/{LimiteDeCaracteres}";

    /// <summary>Pergunta (título, mensagem, texto do botão); quem liga é a tela. Sem ela, vale "sim".</summary>
    public Func<string, string, string, Task<bool>>? Confirmar { get; set; }

    /// <param name="usuario">Só para o pré-visualizador e os testes, que não têm sessão.</param>
    public SugestoesViewModel(Repositorio repo, Sessao? sessao = null, Guid? usuario = null)
    {
        _repo = repo;
        _usuarioId = sessao?.Usuario?.Id ?? usuario ?? Guid.Empty;
        Carregar();
    }

    /// <summary>Leitura pura, como todo carregamento de tela.</summary>
    public void Carregar()
    {
        var lista = _repo.ListarSugestoes(_usuarioId)
            // Só quem escreveu apaga: administrador de um escritório não tem poder
            // sobre o texto de gente de outro.
            .Select(s => new SugestaoItem(s, podeApagar: s.AutorId is { } a && a == _usuarioId));

        var ordenada = OrdenarPorData
            ? lista.OrderByDescending(s => s.CriadoEm)
            : lista.OrderByDescending(s => s.Saldo).ThenByDescending(s => s.Likes).ThenByDescending(s => s.CriadoEm);

        Itens.Clear();
        foreach (var s in ordenada) Itens.Add(s);
        Total = Itens.Count;
    }

    partial void OnOrdenarPorDataChanged(bool value) => Carregar();

    [RelayCommand]
    private void Ordenar(string como) => OrdenarPorData = como == "data";

    [RelayCommand]
    private void Enviar()
    {
        if (!PodeEnviar) return;

        if (_repo.CriarSugestao(_usuarioId, Texto) is null) return;

        Texto = "";
        Recado = "Sugestão enviada. Obrigado!";
        Carregar();
    }

    [RelayCommand]
    private void Curtir(SugestaoItem? item) => Votar(item, 1);

    [RelayCommand]
    private void NaoCurtir(SugestaoItem? item) => Votar(item, -1);

    private void Votar(SugestaoItem? item, int valor)
    {
        if (item is null || _usuarioId == Guid.Empty) return;

        _repo.Votar(item.Id, _usuarioId, valor);
        Recado = "";
        Carregar();
    }

    [RelayCommand]
    private async Task Apagar(SugestaoItem? item)
    {
        if (item is null || !item.PodeApagar) return;

        if (Confirmar is not null
            && !await Confirmar("Apagar esta sugestão?",
                    "A sugestão some da lista de todo mundo que usa o Verão.", "Apagar"))
            return;

        _repo.ExcluirSugestao(item.Id);
        Recado = "";
        Carregar();
    }
}
