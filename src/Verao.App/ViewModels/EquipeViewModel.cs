using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Threading.Tasks;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

public partial class EquipeViewModel : ViewModelBase
{
    private readonly Repositorio _repo;

    /// <summary>Avisa o quadro quando a equipe muda, para o responsável acompanhar.</summary>
    private readonly Action? _aoMudarEquipe;

    /// <summary>Só existe quando há servidor: é dele que sai o convite.</summary>
    private readonly Sessao? _sessao;

    public ObservableCollection<MembroViewModel> Membros { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemMembros))]
    public partial int Total { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstaEditando), nameof(MostrandoLista),
                              nameof(MostrandoConvite))]
    public partial MembroViewModel? Editando { get; set; }

    public bool EstaEditando => Editando is not null;
    public bool MostrandoLista => Editando is null;
    public bool TemMembros => Total > 0;

    /// <summary>Quem está com cada ficha. Sem servidor, ninguém trava nada.</summary>
    public TravaDeFicha Trava { get; }

    public EquipeViewModel(Repositorio repo, Action? aoMudarEquipe = null, Sessao? sessao = null)
    {
        Trava = new TravaDeFicha("membro", sessao);
        _repo = repo;
        _aoMudarEquipe = aoMudarEquipe;
        _sessao = sessao;
        Carregar();
    }

    // ------------------------------------------------------------------ convite

    /// <summary>
    /// Convidar cria um código de uso único, amarrado ao e-mail e com prazo.
    /// O envio é seu: o servidor gratuito não manda e-mail, e prometer que
    /// manda seria pior do que dizer que não manda.
    /// </summary>
    public bool PodeConvidar => _sessao?.EhAdministrador ?? false;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrandoConvite))]
    public partial bool ConviteAberto { get; set; }

    public bool MostrandoConvite => ConviteAberto && MostrandoLista;

    [ObservableProperty]
    public partial string EmailConvite { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemCodigo))]
    public partial string CodigoConvite { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemRecadoConvite))]
    public partial string RecadoConvite { get; set; } = "";

    public bool TemCodigo => CodigoConvite.Length > 0;
    public bool TemRecadoConvite => RecadoConvite.Length > 0;

    [RelayCommand]
    private void AbrirConvite()
    {
        ConviteAberto = !ConviteAberto;
        if (!ConviteAberto) return;

        EmailConvite = "";
        CodigoConvite = "";
        RecadoConvite = "";
    }

    public async Task GerarConviteAsync()
    {
        if (_sessao is null) return;

        CodigoConvite = "";
        RecadoConvite = "";

        var email = EmailConvite.Trim();
        if (email.IndexOf('@') < 1 || email.Length < 6)
        {
            RecadoConvite = "Confira o e-mail de quem vai ser convidado.";
            return;
        }

        try
        {
            CodigoConvite = await _sessao.CriarConviteAsync(email);
        }
        catch (ErroServidor e)
        {
            RecadoConvite = e.Message;
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("EquipeViewModel", ex_);
            RecadoConvite = "Não consegui falar com o servidor. Verifique a conexão.";
        }
    }

    public void Carregar()
    {
        Membros.Clear();

        // Desligados continuam à vista aqui, e só somem das listas de escolha.
        foreach (var m in _repo.ListarMembros(incluirInativos: true))
            Membros.Add(new MembroViewModel(m, _repo, _sessao, _aoMudarEquipe, _aoMudarEquipe));

        Total = Membros.Count;
        _ = AtualizarAdministradoresAsync();
    }

    /// <summary>
    /// Quem é admin não está no espelho local — vem do servidor. Roda à
    /// parte do Carregar() para a lista aparecer na hora; o selo de
    /// administrador chega um instante depois, quando a rede responder.
    /// </summary>
    private async Task AtualizarAdministradoresAsync()
    {
        if (_sessao is null) return;

        try
        {
            var perfis = await _sessao.ListarPerfisAsync();
            var porId = perfis.ToDictionary(p => p.Id);

            foreach (var membro in Membros)
                membro.AplicarPerfil(porId, _sessao.EhAdministrador, _sessao.Usuario?.Id);
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("EquipeViewModel", ex_);
            // O selo de administrador é informativo; falha de rede aqui não
            // deve travar a tela de Equipe, que já funciona pelo espelho local.
        }
    }

    [RelayCommand]
    private void NovoMembro()
    {
        var id = _repo.CriarMembro();
        Carregar();
        _aoMudarEquipe?.Invoke();

        Editando = Membros.FirstOrDefault(m => m.Id == id);
    }

    public void Abrir(MembroViewModel membro)
    {
        Editando = membro;
        _ = Trava.AbrirAsync(membro.Id);
    }

    [RelayCommand]
    private void Voltar()
    {
        Editando?.ConfirmarTudo();
        Editando = null;
        _ = Trava.FecharAsync();
        Carregar();
        _aoMudarEquipe?.Invoke();
    }

    public int ContarTarefas(Guid membroId) => _repo.ContarTarefasDoMembro(membroId);

    public void Excluir(MembroViewModel membro)
    {
        if (Editando?.Id == membro.Id)
            Editando = null;

        _repo.ExcluirMembro(membro.Id);
        Carregar();
        _aoMudarEquipe?.Invoke();
    }
}
