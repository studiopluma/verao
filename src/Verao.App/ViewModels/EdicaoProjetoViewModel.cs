using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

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

    public Guid Id => _projeto.Id;

    [ObservableProperty] public partial string Nome { get; set; } = "";
    [ObservableProperty] public partial string Codigo { get; set; } = "";
    /// <summary>
    /// Texto digitado no campo de cliente. Pode ser um contato escolhido da
    /// lista ou um nome solto — as duas coisas continuam valendo.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeCriarContato), nameof(SituacaoCliente))]
    public partial string Cliente { get; set; } = "";

    /// <summary>Contatos marcados como cliente, oferecidos na busca.</summary>
    public ObservableCollection<Contato> Clientes { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeCriarContato), nameof(SituacaoCliente))]
    public partial Contato? ClienteSelecionado { get; set; }
    [ObservableProperty] public partial SituacaoProjeto Situacao { get; set; }
    [ObservableProperty] public partial DateTime? Inicio { get; set; }
    [ObservableProperty] public partial DateTime? Entrega { get; set; }

    // ------------------------------------------------------- aplicar modelo

    /// <summary>
    /// Os modelos do escritório, para acrescentar as tarefas de um deles a
    /// este projeto. Fica no painel do projeto, e não na tela de modelos,
    /// porque é aqui que se está quando se pensa "isto vai precisar de tudo".
    /// </summary>
    public List<ModeloProjeto> Modelos { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeAplicar))]
    public partial ModeloProjeto? ModeloEscolhido { get; set; }

    public bool TemModelos => Modelos.Count > 0;
    public bool PodeAplicar => ModeloEscolhido is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemRecadoModelo))]
    public partial string RecadoModelo { get; set; } = "";

    public bool TemRecadoModelo => RecadoModelo.Length > 0;

    /// <summary>
    /// Cria no projeto as tarefas do modelo escolhido. Acrescenta ao que já
    /// existe — nunca substitui: apagar o trabalho de alguém para aplicar um
    /// modelo seria a pior forma de perder um dia.
    /// </summary>
    public void AplicarModelo()
    {
        if (ModeloEscolhido is not { } m) return;

        // A data de início do projeto manda; sem ela, hoje.
        var inicio = Inicio is { } i
            ? DateOnly.FromDateTime(i)
            : DateOnly.FromDateTime(DateTime.Today);

        var r = _repo.AplicarModelo(m.Id, _projeto.Id, inicio);

        RecadoModelo = r.Tarefas == 0
            ? "Esse template está vazio."
            : $"{Contar(r.Tarefas, "tarefa", "tarefas")} e "
              + $"{Contar(r.Itens, "item de checklist", "itens de checklist")} "
              + $"a partir de {inicio:dd/MM/yyyy}.";

        ModeloEscolhido = null;
        _aoMudar();

        static string Contar(int n, string um, string varios) =>
            $"{n} {(n == 1 ? um : varios)}";
    }

    public EdicaoProjetoViewModel(Projeto projeto, Repositorio repo, Action aoMudar)
    {
        _projeto = projeto;
        _repo = repo;
        _aoMudar = aoMudar;

        Nome = projeto.Nome;
        Codigo = projeto.Codigo;

        Modelos = repo.ListarModelos();
        RecarregarClientes();
        Cliente = projeto.Cliente;
        ClienteSelecionado = Clientes.FirstOrDefault(c => c.Id == projeto.ContatoId);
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

        // Digitar o nome exato de um contato vale como escolher da lista.
        ClienteSelecionado ??= Clientes.FirstOrDefault(
            c => string.Equals(c.Nome, Cliente, StringComparison.CurrentCultureIgnoreCase));

        // Apagar o texto desfaz o vínculo.
        if (string.IsNullOrEmpty(Cliente))
            ClienteSelecionado = null;

        Gravar();
    }

    partial void OnClienteSelecionadoChanged(Contato? value)
    {
        if (value is not null)
            Cliente = value.Nome;

        Gravar();
    }

    public bool ClienteVinculado => ClienteSelecionado is not null;

    public bool PodeCriarContato =>
        !string.IsNullOrWhiteSpace(Cliente) && ClienteSelecionado is null;

    public string SituacaoCliente => ClienteSelecionado is not null
        ? "ligado ao cadastro de contatos"
        : string.IsNullOrWhiteSpace(Cliente)
            ? ""
            : "não está no cadastro";

    /// <summary>
    /// Cadastra o nome digitado como contato cliente e já o vincula. Evita a
    /// ida e volta até o módulo de Contatos no meio da criação de um projeto.
    /// </summary>
    [RelayCommand]
    private void CriarContatoCliente()
    {
        var nome = Cliente.Trim();
        if (string.IsNullOrEmpty(nome))
            return;

        var id = _repo.CriarContato(nome);
        RecarregarClientes();
        ClienteSelecionado = Clientes.FirstOrDefault(c => c.Id == id);
    }

    private void RecarregarClientes()
    {
        Clientes.Clear();
        foreach (var c in _repo.ListarContatosPorPapel(PapelContato.Cliente))
            Clientes.Add(c);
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
        _projeto.Cliente = ClienteSelecionado?.Nome ?? Cliente;
        _projeto.ContatoId = ClienteSelecionado?.Id;
        _projeto.Situacao = Situacao;
        _projeto.Inicio = Inicio is { } i ? DateOnly.FromDateTime(i) : null;
        _projeto.Entrega = Entrega is { } e ? DateOnly.FromDateTime(e) : null;

        _repo.SalvarProjeto(_projeto);
        _aoMudar();
    }
}
