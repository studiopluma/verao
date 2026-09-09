using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>
/// O estado "esta ficha está com outra pessoa", do jeito que a tela precisa.
///
/// Cada tela tem a sua: abrir um contato não pode devolver a tarefa que ficou
/// aberta no quadro. São poucas telas e a trava é barata.
/// </summary>
public sealed partial class TravaDeFicha : ObservableObject
{
    private readonly Tranca? _tranca;
    private readonly string _tabela;

    public TravaDeFicha(string tabela, Sessao? sessao)
    {
        _tabela = tabela;
        _tranca = sessao is null ? null : new Tranca(sessao);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Travada), nameof(Liberada), nameof(Aviso))]
    public partial string? Dono { get; set; }

    public bool Travada => Dono is not null;
    public bool Liberada => !Travada;

    // Sem "ele" nem "ela": o nome de quem está editando vem do cadastro, e o
    // aplicativo não sabe — nem deveria precisar saber — o gênero de ninguém.
    public string Aviso => Dono is null
        ? ""
        : $"{Dono} está editando agora. Os campos ficam bloqueados até essa edição "
          + "terminar, ou até um minuto e meio depois de o aplicativo ser fechado.";

    /// <summary>
    /// Pede a ficha. Se outra pessoa estiver com ela, a tela abre assim mesmo,
    /// só que de leitura: quem chegou depois ainda precisa ver o conteúdo.
    /// </summary>
    public async Task AbrirAsync(Guid id)
    {
        if (_tranca is null) { Dono = null; return; }
        Dono = await _tranca.PegarAsync(_tabela, id);
    }

    public async Task FecharAsync()
    {
        Dono = null;
        if (_tranca is not null) await _tranca.SoltarAsync();
    }
}
