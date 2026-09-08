using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>
/// Uma etapa do modelo, com as tarefas dela dentro.
///
/// Existe por dois motivos que são o mesmo: o nome da etapa precisava ser
/// editável — quem importa um CSV com a etapa escrita errada não tinha como
/// consertar dentro do Verão — e um modelo de trinta tarefas precisava poder ser
/// dobrado, senão achar a fase que interessa é rolar a tela até encontrar.
///
/// A etapa não é uma linha no banco: é o texto repetido em cada tarefa.
/// Renomear é, por isso, gravar todas as tarefas do grupo.
/// </summary>
public partial class EtapaDoModeloViewModel : ViewModelBase
{
    private readonly List<ModeloTarefa> _tarefas;
    private readonly Repositorio _repo;
    private readonly Action _aoMudar;

    public EtapaDoModeloViewModel(string nome, List<ModeloTarefa> tarefas,
                                  Repositorio repo, Action aoMudar, bool recolhida)
    {
        _tarefas = tarefas;
        _repo = repo;
        _aoMudar = aoMudar;

        Nome = nome;
        Original = nome;
        Recolhida = recolhida;
    }

    /// <summary>O nome com que a etapa foi carregada — o que está no banco.</summary>
    public string Original { get; }

    [ObservableProperty] public partial string Nome { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Aberta))]
    public partial bool Recolhida { get; set; }

    public bool Aberta => !Recolhida;

    public ObservableCollection<ModeloTarefaViewModel> Tarefas { get; } = [];

    /// <summary>
    /// O que o cabeçalho diz quando a etapa está dobrada. Sem isto, dobrar
    /// esconderia também a informação de que havia algo ali.
    /// </summary>
    public string Resumo
    {
        get
        {
            var dias = _tarefas.Sum(t => Math.Max(1, t.DuracaoDias));
            return $"{Frase(_tarefas.Count, "tarefa", "tarefas")} · "
                   + $"{Frase(dias, "dia", "dias")}";

            static string Frase(int n, string um, string varios) =>
                $"{n} {(n == 1 ? um : varios)}";
        }
    }

    [RelayCommand]
    private void Alternar() => Recolhida = !Recolhida;

    /// <summary>
    /// Renomeia a etapa em todas as tarefas do grupo. Chamado ao sair do campo,
    /// como todo o resto do aplicativo.
    /// </summary>
    public void Confirmar()
    {
        var nome = Nome.Trim();
        Nome = nome;

        if (nome == Original) return;

        foreach (var t in _tarefas)
        {
            t.Etapa = nome;
            _repo.SalvarTarefaDoModelo(t);
        }

        _aoMudar();
    }
}
