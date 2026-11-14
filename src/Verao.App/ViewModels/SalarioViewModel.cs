using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Verao.Core.Modelos;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>
/// A tela de Salário. Quem administra vê a equipe inteira, com QR code de
/// PIX e o botão de confirmar pagamento; quem não administra vê só a própria
/// linha, sem QR nenhum — a chave PIX de um colega não é assunto de outro
/// colega, e o valor que cada um recebe também não.
/// </summary>
public partial class SalarioViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly Sessao? _sessao;

    public bool EhAdministrador => _sessao?.EhAdministrador ?? false;

    public ObservableCollection<SalarioLinhaViewModel> Linhas { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemLinhas))]
    public partial int Total { get; set; }

    public bool TemLinhas => Total > 0;

    /// <summary>Um pagamento virou lançamento no Entradas/Saídas: quem mostra aquela tela se refaz.</summary>
    public Action? AoLancarPagamento { get; set; }

    public SalarioViewModel(Repositorio repo, Sessao? sessao = null)
    {
        _repo = repo;
        _sessao = sessao;
        Carregar();
    }

    /// <summary>
    /// Atualiza quem já está na lista em vez de apagar tudo e recriar — o
    /// sincronismo chama isto em segundo plano, a qualquer momento, e recriar
    /// destruiria o controle do seletor de tipo de chave bem no meio do clique
    /// de alguém escolhendo uma opção. Foi assim que o menu passou a fechar
    /// sozinho: a linha inteira, com o controle e tudo, virava outra embaixo
    /// do menu aberto.
    /// </summary>
    public void Carregar()
    {
        var atuais = new List<Membro>();

        if (EhAdministrador)
        {
            atuais.AddRange(_repo.ListarMembros());
        }
        else if (_sessao?.Usuario?.Id is { } usuarioId &&
                 _repo.ObterMembroPorUsuario(usuarioId) is { } eu)
        {
            atuais.Add(eu);
        }

        var existentes = Linhas.ToDictionary(l => l.Id);
        var vistos = new HashSet<Guid>();

        foreach (var m in atuais)
        {
            vistos.Add(m.Id);
            if (existentes.TryGetValue(m.Id, out var linha))
                linha.Carregar();
            else
                Linhas.Add(new SalarioLinhaViewModel(m, _repo, _sessao, mostrarQrEBotao: EhAdministrador)
                {
                    AoLancarPagamento = () => AoLancarPagamento?.Invoke()
                });
        }

        foreach (var linha in Linhas.Where(l => !vistos.Contains(l.Id)).ToList())
            Linhas.Remove(linha);

        Total = Linhas.Count;
    }
}
