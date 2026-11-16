using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using System.Threading.Tasks;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

public partial class ProjetosViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly Sessao? _sessao;

    /// <summary>Avisa o quadro de tarefas quando a lista de projetos muda.</summary>
    private readonly Action? _aoMudarProjetos;

    public ObservableCollection<ProjetoCardViewModel> Projetos { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemProjetos))]
    public partial int Total { get; set; }

    // Quais situações aparecem na grade. Arquivado começa desligado: é o
    // estado de quem já saiu do radar.
    [ObservableProperty] public partial bool MostrarAtivos { get; set; } = true;
    [ObservableProperty] public partial bool MostrarPausados { get; set; } = true;
    [ObservableProperty] public partial bool MostrarConcluidos { get; set; } = true;
    [ObservableProperty] public partial bool MostrarArquivados { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PainelAberto))]
    public partial EdicaoProjetoViewModel? Edicao { get; set; }

    public bool PainelAberto => Edicao is not null;
    public bool TemProjetos => Total > 0;

    /// <summary>Quem está com cada ficha. Sem servidor, ninguém trava nada.</summary>
    public TravaDeFicha Trava { get; }

    public ProjetosViewModel(Repositorio repo, Action? aoMudarProjetos = null, Sessao? sessao = null)
    {
        Trava = new TravaDeFicha("projeto", sessao);
        _repo = repo;
        _sessao = sessao;
        _aoMudarProjetos = aoMudarProjetos;
        Carregar();
    }

    public void Carregar()
    {
        Projetos.Clear();

        var cores = _repo.CoresDosProjetos();

        // Uma leitura só para todos os cartões (não uma por projeto).
        var acompanhamentos = _repo.ListarAcompanhamentos();
        var reunioes = _repo.ContarReunioesPorProjeto();

        foreach (var p in _repo.ListarProjetosDoPainel().Where(p => Visivel(p.Projeto.Situacao)))
            Projetos.Add(new ProjetoCardViewModel(p, cores.GetValueOrDefault(p.Projeto.Id), _repo.AlterarCorDoProjeto)
            {
                Acompanhamento = acompanhamentos.GetValueOrDefault(p.Projeto.Id),
                Reunioes = reunioes.GetValueOrDefault(p.Projeto.Id),
            });

        Total = Projetos.Count;
    }

    private bool Visivel(SituacaoProjeto situacao) => situacao switch
    {
        SituacaoProjeto.Ativo => MostrarAtivos,
        SituacaoProjeto.Pausado => MostrarPausados,
        SituacaoProjeto.Concluido => MostrarConcluidos,
        _ => MostrarArquivados
    };

    partial void OnMostrarAtivosChanged(bool value) => Carregar();
    partial void OnMostrarPausadosChanged(bool value) => Carregar();
    partial void OnMostrarConcluidosChanged(bool value) => Carregar();
    partial void OnMostrarArquivadosChanged(bool value) => Carregar();

    /// <summary>(modelo, projeto): quem monta a janela principal leva a pessoa à tela Documentos.</summary>
    public Action<Guid, Guid>? UsarModeloNoProjeto { get; set; }

    /// <summary>A conversa de um projeto passou a estar à vista (aba aberta): a janela principal marca como lida.</summary>
    public Action? AoAbrirConversa { get; set; }

    /// <summary>A conversa que a pessoa está VENDO agora: o painel do projeto aberto, na aba Conversa. Nula se nenhuma.</summary>
    public ConversaViewModel? ConversaVisivel =>
        PainelAberto && Edicao is { NaAbaConversa: true, ConversaDoProjeto: { } c } ? c : null;

    [RelayCommand]
    private void NovoProjeto()
    {
        var id = _repo.CriarProjeto("Novo projeto");
        Carregar();
        _aoMudarProjetos?.Invoke();

        var criado = _repo.ObterProjeto(id);
        if (criado is not null)
            Edicao = new EdicaoProjetoViewModel(criado, _repo, RecarregarMantendoPainel, _sessao)
            {
                UsarModeloNoProjeto = UsarModeloNoProjeto,
                AoAbrirConversa = () => AoAbrirConversa?.Invoke()
            };
    }

    public void Abrir(ProjetoCardViewModel cartao) => AbrirPorId(cartao.Id);

    /// <summary>Abre o painel do projeto. É também por onde o aviso do Windows leva à conversa dele.</summary>
    public void AbrirPorId(Guid id)
    {
        Edicao?.Encerrar();

        var projeto = _repo.ObterProjeto(id);
        if (projeto is null)
        {
            Carregar();
            return;
        }

        Edicao = new EdicaoProjetoViewModel(projeto, _repo, RecarregarMantendoPainel, _sessao)
        {
            UsarModeloNoProjeto = UsarModeloNoProjeto,
            AoAbrirConversa = () => AoAbrirConversa?.Invoke()
        };
        _ = Trava.AbrirAsync(id);
    }

    public void FecharPainel()
    {
        Edicao?.Encerrar();
        Edicao = null;
        _ = Trava.FecharAsync();
        _aoMudarProjetos?.Invoke();
    }

    private void RecarregarMantendoPainel()
    {
        var aberto = Edicao;
        Carregar();
        Edicao = aberto;
        _aoMudarProjetos?.Invoke();
    }

    /// <summary>Quantas tarefas ficariam sem projeto se este for excluído.</summary>
    public int ContarTarefas(Guid projetoId) => _repo.ContarTarefasDoProjeto(projetoId);

    public void Excluir(Guid projetoId)
    {
        if (Edicao?.Id == projetoId)
        {
            Edicao.Encerrar();
            Edicao = null;
        }

        _repo.ExcluirProjeto(projetoId);
        Carregar();
        _aoMudarProjetos?.Invoke();
    }
}
