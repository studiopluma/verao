using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GEA.Core.Modelos;
using GEA.Data;

namespace GEA.App.ViewModels;

/// <summary>
/// Painel de edição de um projeto. Mesma regra do painel de tarefa: nenhum
/// botão salvar, cada campo grava ao sair dele.
/// </summary>
public partial class EdicaoProjetoViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly Projeto _projeto;
    private readonly Action _aoMudar;

    /// <summary>
    /// Mesma proteção do painel de tarefas: durante a carga e depois de
    /// encerrado, mudanças vindas dos controles não são gravadas.
    /// </summary>
    private bool _silencioso = true;

    public int Id => _projeto.Id;

    [ObservableProperty] public partial string Nome { get; set; } = "";
    [ObservableProperty] public partial string Codigo { get; set; } = "";
    [ObservableProperty] public partial string Cliente { get; set; } = "";
    [ObservableProperty] public partial SituacaoProjeto Situacao { get; set; }
    [ObservableProperty] public partial DateTime? Inicio { get; set; }
    [ObservableProperty] public partial DateTime? Entrega { get; set; }

    public EdicaoProjetoViewModel(Projeto projeto, Repositorio repo, Action aoMudar)
    {
        _projeto = projeto;
        _repo = repo;
        _aoMudar = aoMudar;

        Nome = projeto.Nome;
        Codigo = projeto.Codigo;
        Cliente = projeto.Cliente;
        Situacao = projeto.Situacao;
        Inicio = projeto.Inicio?.ToDateTime(TimeOnly.MinValue);
        Entrega = projeto.Entrega?.ToDateTime(TimeOnly.MinValue);

        _silencioso = false;
    }

    // ------------------------------------------------------------- situação

    public bool EhAtivo => Situacao == SituacaoProjeto.Ativo;
    public bool EhPausado => Situacao == SituacaoProjeto.Pausado;
    public bool EhConcluido => Situacao == SituacaoProjeto.Concluido;
    public bool EhArquivado => Situacao == SituacaoProjeto.Arquivado;

    [RelayCommand]
    private void DefinirSituacao(string qual)
    {
        Situacao = qual switch
        {
            "pausado" => SituacaoProjeto.Pausado,
            "concluido" => SituacaoProjeto.Concluido,
            "arquivado" => SituacaoProjeto.Arquivado,
            _ => SituacaoProjeto.Ativo
        };
    }

    partial void OnSituacaoChanged(SituacaoProjeto value)
    {
        OnPropertyChanged(nameof(EhAtivo));
        OnPropertyChanged(nameof(EhPausado));
        OnPropertyChanged(nameof(EhConcluido));
        OnPropertyChanged(nameof(EhArquivado));
        Gravar();
    }

    partial void OnInicioChanged(DateTime? value) => Gravar();
    partial void OnEntregaChanged(DateTime? value) => Gravar();

    [RelayCommand] private void LimparInicio() => Inicio = null;
    [RelayCommand] private void LimparEntrega() => Entrega = null;

    // --------------------------------------- campos de texto, ao sair do foco

    public void ConfirmarNome()
    {
        var texto = Nome.Trim();
        if (string.IsNullOrEmpty(texto))
        {
            Nome = _projeto.Nome;
            return;
        }

        Nome = texto;
        Gravar();
    }

    public void ConfirmarCodigo()
    {
        Codigo = Codigo.Trim().ToUpperInvariant();
        Gravar();
    }

    public void ConfirmarCliente()
    {
        Cliente = Cliente.Trim();
        Gravar();
    }

    public void ConfirmarTudo()
    {
        if (_silencioso)
            return;

        ConfirmarNome();
        ConfirmarCodigo();
        ConfirmarCliente();
    }

    public void Encerrar()
    {
        ConfirmarTudo();
        _silencioso = true;
    }

    private void Gravar()
    {
        if (_silencioso)
            return;

        _projeto.Nome = Nome;
        _projeto.Codigo = Codigo;
        _projeto.Cliente = Cliente;
        _projeto.Situacao = Situacao;
        _projeto.Inicio = Inicio is { } i ? DateOnly.FromDateTime(i) : null;
        _projeto.Entrega = Entrega is { } e ? DateOnly.FromDateTime(e) : null;

        _repo.SalvarProjeto(_projeto);
        _aoMudar();
    }
}
