using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>Como o modelo aberto está sendo visto.</summary>
public enum VisaoModelo
{
    /// <summary>Lista agrupada por etapa. É onde se escreve.</summary>
    Lista,

    /// <summary>As mesmas tarefas em barras, para ver o tempo que dão.</summary>
    Cronograma
}

/// <summary>
/// Os modelos de projeto do escritório.
///
/// A tela tem dois estados: a lista de modelos e um modelo aberto. Com um
/// modelo aberto dá para ver as tarefas em lista, que é onde se escreve, ou em
/// cronograma, que é onde se enxerga quanto tempo aquilo tudo leva.
/// </summary>
public partial class ModelosViewModel : ViewModelBase
{
    private readonly Repositorio _repo;

    public ModelosViewModel() : this(RepositorioDePrevia()) { }

    public ModelosViewModel(Repositorio repo)
    {
        _repo = repo;
        Gantt = new CronogramaDoModeloViewModel(repo, IrPara, Recarregar);
        Carregar();
    }

    /// <summary>
    /// O cronograma do template, que é o mesmo gráfico da tela de Cronograma.
    /// Vive num objeto separado porque o controle do desenho espera um
    /// <see cref="GanttViewModel"/> no contexto, e esta tela é muito mais que o
    /// gráfico.
    /// </summary>
    public CronogramaDoModeloViewModel Gantt { get; }

    /// <summary>A tela usa para importar e exportar arquivos.</summary>
    public Repositorio Repositorio => _repo;

    public ObservableCollection<ModeloNaLista> Modelos { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemModelos), nameof(TemConteudo), nameof(SemConteudo))]
    public partial int Total { get; set; }

    public bool TemModelos => Total > 0;

    // ------------------------------------------------------------ modelo aberto

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstaAberto), nameof(MostrandoLista),
                              nameof(MostrandoTarefas), nameof(MostrandoCronograma))]
    public partial ModeloProjeto? Aberto { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrandoTarefas), nameof(MostrandoCronograma),
                              nameof(EmLista), nameof(EmCronograma))]
    public partial VisaoModelo Visao { get; set; } = VisaoModelo.Lista;

    public bool EstaAberto => Aberto is not null;
    public bool MostrandoLista => Aberto is null;
    public bool MostrandoTarefas => Aberto is not null && Visao == VisaoModelo.Lista;
    public bool MostrandoCronograma => Aberto is not null && Visao == VisaoModelo.Cronograma;

    public bool EmLista => Visao == VisaoModelo.Lista;
    public bool EmCronograma => Visao == VisaoModelo.Cronograma;

    [ObservableProperty]
    public partial string NomeAberto { get; set; } = "";

    /// <summary>As tarefas do modelo aberto, na ordem, com a etapa marcada.</summary>
    public ObservableCollection<ModeloTarefaViewModel> Tarefas { get; } = [];

    /// <summary>As mesmas tarefas agrupadas por etapa, que é como a tela mostra.</summary>
    public ObservableCollection<EtapaDoModeloViewModel> Etapas { get; } = [];

    /// <summary>
    /// Quais etapas estão dobradas, pelo nome. Fica aqui e não dentro da etapa
    /// porque a lista inteira é refeita a cada gravação: se o estado morasse no
    /// grupo, digitar um número de dias reabriria tudo que a pessoa fechou.
    /// </summary>
    private readonly HashSet<string> _recolhidas = [];

    /// <summary>
    /// A tela precisa levar a pessoa até uma tarefa — a que acabou de ser
    /// criada, ou a que se pediu para editar vindo do cronograma. Quem sabe
    /// rolar e pôr o cursor no campo é a View.
    /// </summary>
    public event Action<Guid>? PedirFoco;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemRecado))]
    public partial string Recado { get; set; } = "";

    public bool TemRecado => Recado.Length > 0;

    // ------------------------------------------------------------------- lista

    // -------------------------------------------------------- fases (M4)

    /// <summary>Uma opção da caixa "Fase" do template aberto. Id nulo = sem fase.</summary>
    public sealed record OpcaoDeFase(Guid? Id, string Nome);

    /// <summary>As fases do escritório (grupos de templates), para criar, renomear e apagar.</summary>
    public ObservableCollection<FaseDoTemplateViewModel> Fases { get; } = [];

    /// <summary>
    /// O que a tela mostra: cada fase com os templates dela dentro (a hierarquia) e, no fim, o grupo "Sem fase" com os
    /// templates que não pertencem a nenhuma. É a mesma lista de <see cref="Fases"/> mais o "Sem fase".
    /// </summary>
    public ObservableCollection<FaseDoTemplateViewModel> Grupos { get; } = [];

    public bool TemFases => Fases.Count > 0;

    /// <summary>Há o que mostrar na lista: algum template ou alguma fase (uma fase vazia também é lugar onde soltar).</summary>
    public bool TemConteudo => Total > 0 || Fases.Count > 0;
    public bool SemConteudo => !TemConteudo;

    /// <summary>"Sem fase" mais as fases, para a caixa de escolha do template aberto.</summary>
    public ObservableCollection<OpcaoDeFase> OpcoesDeFase { get; } = [];

    private bool _silenciosoFase;

    [ObservableProperty] public partial OpcaoDeFase? FaseDoAberto { get; set; }

    partial void OnFaseDoAbertoChanged(OpcaoDeFase? value)
    {
        if (_silenciosoFase || Aberto is not { } m || value is null) return;

        _repo.DefinirGrupoDoModelo(m.Id, value.Id);
        Recado = value.Id is null
            ? $"“{m.Nome}” ficou sem fase."
            : $"“{m.Nome}” agora é da fase “{value.Nome}”.";
    }

    private void CarregarFases()
    {
        var grupos = _repo.ListarGruposDeModelo();
        var porGrupo = _repo.ModelosPorGrupo();

        var modelosPorId = Modelos.ToDictionary(m => m.Id);

        Fases.Clear();
        Grupos.Clear();
        var jaColocados = new HashSet<Guid>();
        foreach (var g in grupos)
        {
            var fase = new FaseDoTemplateViewModel(g, RenomearFase, ExcluirFase);
            foreach (var id in porGrupo.GetValueOrDefault(g.Id) ?? [])
                if (modelosPorId.TryGetValue(id, out var m) && jaColocados.Add(id))
                    fase.Modelos.Add(m);
            fase.AtualizarResumo();
            Fases.Add(fase);
            Grupos.Add(fase);
        }

        // O que não está em nenhuma fase (ou está numa que sumiu de outra máquina) cai em "Sem fase".
        var semFase = FaseDoTemplateViewModel.SemFase();
        foreach (var m in Modelos)
            if (!jaColocados.Contains(m.Id)) semFase.Modelos.Add(m);
        semFase.AtualizarResumo();
        Grupos.Add(semFase);

        // Com uma fase ou mais, "Sem fase" ganha o título; sem nenhuma, a lista é só a lista de templates, como antes.
        foreach (var g in Grupos) g.CabecalhoVisivel = !g.EhSemFase || Fases.Count > 0;

        OnPropertyChanged(nameof(TemFases));
        OnPropertyChanged(nameof(TemConteudo));
        OnPropertyChanged(nameof(SemConteudo));

        CarregarOpcoesDeFase(grupos);
    }

    /// <summary>"Sem fase" mais as fases, na caixa de escolha do template aberto. Não mexe na lista de fases da tela.</summary>
    private void CarregarOpcoesDeFase(List<ModeloGrupo> grupos)
    {
        _silenciosoFase = true;
        OpcoesDeFase.Clear();
        OpcoesDeFase.Add(new OpcaoDeFase(null, "Sem fase"));
        foreach (var g in grupos) OpcoesDeFase.Add(new OpcaoDeFase(g.Id, g.Nome));
        SelecionarFaseDoAberto();
        _silenciosoFase = false;
    }

    private void SelecionarFaseDoAberto()
    {
        if (Aberto is not { } m) { FaseDoAberto = null; return; }
        var grupo = _repo.ObterGrupoDoModelo(m.Id);
        FaseDoAberto = OpcoesDeFase.FirstOrDefault(o => o.Id == grupo) ?? OpcoesDeFase.FirstOrDefault();
    }

    [RelayCommand]
    private void NovaFase()
    {
        _repo.CriarGrupoDeModelo("Nova fase");
        Carregar();
    }

    /// <summary>
    /// Chamado de DENTRO do campo de nome da fase (Enter ou sair do campo). A lista de fases NÃO se refaz aqui: refazê-la
    /// destrói a caixa de texto que está tratando a tecla, e o Avalonia derrubava o aplicativo (NullReferenceException).
    /// O nome novo já está na linha da tela; só as opções da caixa de escolha de fase do template precisam saber dele.
    /// </summary>
    private void RenomearFase(Guid id, string nome)
    {
        _repo.RenomearGrupoDeModelo(id, nome);
        CarregarOpcoesDeFase(_repo.ListarGruposDeModelo());
    }

    /// <summary>
    /// Passa um template para uma fase (ou, com o grupo "Sem fase", tira dele a fase). Grava e muda a lista NO LUGAR, sem
    /// refazê-la: quem chama é o fim de um arrastar, e refazer a lista destrói as linhas que acabaram de ser arrastadas.
    /// Devolve falso se nada mudou (já estava ali, ou o template não existe mais).
    /// </summary>
    public bool MoverModeloParaFase(Guid modeloId, FaseDoTemplateViewModel destino)
    {
        var origem = Grupos.FirstOrDefault(g => g.Modelos.Any(m => m.Id == modeloId));
        if (origem is null || ReferenceEquals(origem, destino) || !Grupos.Contains(destino)) return false;

        var item = origem.Modelos.First(m => m.Id == modeloId);
        _repo.DefinirGrupoDoModelo(modeloId, destino.EhSemFase ? null : destino.Id);

        origem.Modelos.Remove(item);
        destino.InserirOrdenado(item);
        origem.AtualizarResumo();
        destino.AtualizarResumo();

        Recado = destino.EhSemFase
            ? $"“{item.Nome}” ficou sem fase."
            : $"“{item.Nome}” agora é da fase “{destino.Nome}”.";
        return true;
    }

    private void ExcluirFase(Guid id)
    {
        _repo.ExcluirGrupoDeModelo(id);
        Recado = "Fase apagada. Os templates dela não foram apagados: ficaram sem fase.";
        Carregar();
    }

    public void Carregar()
    {
        Modelos.Clear();

        foreach (var m in _repo.ListarModelos())
        {
            var tarefas = _repo.ListarTarefasDoModelo(m.Id);
            var itens = tarefas.Sum(t => _repo.ListarItensDoModelo(t.Id).Count);
            var etapas = tarefas.Select(t => t.Etapa).Distinct().Count(e => e.Length > 0);

            Modelos.Add(new ModeloNaLista(m, etapas, tarefas.Count, itens));
        }

        Total = Modelos.Count;
        CarregarFases();

        // Um modelo aberto que sumiu de outra máquina não pode continuar aberto.
        if (Aberto is { } a && !Modelos.Any(m => m.Id == a.Id))
            Fechar();
        else if (Aberto is not null)
            CarregarTarefas();
    }

    [RelayCommand]
    private void NovoModelo()
    {
        var id = _repo.CriarModelo("Novo template");
        Carregar();
        Abrir(id);
    }

    public void Abrir(Guid id)
    {
        Aberto = _repo.ObterModelo(id);
        _silenciosoFase = true;
        SelecionarFaseDoAberto();
        _silenciosoFase = false;
        Gantt.ModeloId = Aberto?.Id;
        NomeAberto = Aberto?.Nome ?? "";
        Visao = VisaoModelo.Lista;
        Recado = "";
        CarregarTarefas();
    }

    [RelayCommand]
    private void Fechar()
    {
        GravarNome();
        Aberto = null;
        Gantt.ModeloId = null;
        Tarefas.Clear();
        Etapas.Clear();
        Gantt.Carregar();
        Carregar();
    }

    /// <summary>O nome é editado direto no cabeçalho, e grava ao sair do campo.</summary>
    public void GravarNome()
    {
        if (Aberto is not { } m) return;

        var nome = NomeAberto.Trim();
        if (nome.Length == 0 || nome == m.Nome) return;

        m.Nome = nome;
        _repo.SalvarModelo(m);
    }

    [RelayCommand]
    private void Duplicar()
    {
        if (Aberto is not { } m) return;

        GravarNome();
        var id = _repo.DuplicarModelo(m.Id, $"{m.Nome} (cópia)");
        Carregar();
        Abrir(id);
    }

    public void Excluir(Guid id)
    {
        _repo.ExcluirModelo(id);
        if (Aberto?.Id == id) Aberto = null;
        Carregar();
    }

    // ---------------------------------------------------------------- tarefas

    private void CarregarTarefas()
    {
        Tarefas.Clear();
        Etapas.Clear();
        Gantt.Carregar();
        if (Aberto is not { } m) return;

        var lista = _repo.ListarTarefasDoModelo(m.Id);

        // Agrupa na ordem em que as tarefas estão, e não em ordem alfabética:
        // a sequência das etapas é a do trabalho, não a do dicionário.
        foreach (var grupo in lista.GroupBy(t => t.Etapa))
        {
            var etapa = new EtapaDoModeloViewModel(
                grupo.Key, [.. grupo], _repo, Recarregar,
                _recolhidas.Contains(grupo.Key));

            etapa.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(EtapaDoModeloViewModel.Recolhida)) return;

                if (etapa.Recolhida) _recolhidas.Add(etapa.Original);
                else _recolhidas.Remove(etapa.Original);
            };

            foreach (var t in grupo)
            {
                var tarefa = new ModeloTarefaViewModel(t, _repo, lista, Recarregar);

                Tarefas.Add(tarefa);
                etapa.Tarefas.Add(tarefa);
            }

            Etapas.Add(etapa);
        }
    }

    private void Recarregar()
    {
        CarregarTarefas();
        Carregar();
    }

    [RelayCommand]
    private void NovaTarefa()
    {
        if (Aberto is not { } m) return;

        // Entra na etapa da última: o normal é continuar a fase em que se está.
        var etapa = _repo.ListarTarefasDoModelo(m.Id).LastOrDefault()?.Etapa ?? "";
        var id = _repo.CriarTarefaDoModelo(m.Id, "Nova tarefa", etapa);

        // A tarefa nasce no fim de uma lista que pode ter trinta linhas, fora
        // da tela. Se a etapa dela estiver dobrada, abre antes: mandar o foco
        // para um campo invisível é pior do que não mandar.
        _recolhidas.Remove(etapa);
        Recarregar();

        PedirFoco?.Invoke(id);
    }

    /// <summary>
    /// Leva a tela até uma tarefa, abrindo a etapa dela e voltando para a
    /// lista. É por aqui que o cronograma manda editar uma tarefa.
    /// </summary>
    public void IrPara(Guid tarefaId)
    {
        var etapa = Etapas.FirstOrDefault(e => e.Tarefas.Any(t => t.Id == tarefaId));
        if (etapa is null) return;

        etapa.Recolhida = false;
        Visao = VisaoModelo.Lista;
        PedirFoco?.Invoke(tarefaId);
    }

    /// <summary>
    /// Liga cada tarefa à anterior, na ordem da lista. Serve para transformar
    /// um modelo importado — que vem sem corrente nenhuma — num cronograma de
    /// uma vez, para depois soltar o que corre em paralelo.
    /// </summary>
    [RelayCommand]
    private void EncadearEmFila()
    {
        if (Aberto is not { } m) return;

        var lista = _repo.ListarTarefasDoModelo(m.Id);
        for (var i = 0; i < lista.Count; i++)
        {
            lista[i].DependeDe = i == 0 ? null : lista[i - 1].Id;
            _repo.SalvarTarefaDoModelo(lista[i]);
        }

        Recado = lista.Count == 0
            ? ""
            : $"{lista.Count} tarefas ligadas em sequência. Solte as que correm juntas.";

        Recarregar();
    }

    [RelayCommand]
    private void SoltarCorrente()
    {
        if (Aberto is not { } m) return;

        foreach (var t in _repo.ListarTarefasDoModelo(m.Id))
        {
            t.DependeDe = null;
            _repo.SalvarTarefaDoModelo(t);
        }

        Recado = "Todas as tarefas soltas. Elas passam a começar no mesmo dia.";
        Recarregar();
    }

    // ------------------------------------------------------------------ apoio

    /// <summary>Um modelo na lista, com os números que o cartão mostra.</summary>
    public sealed record ModeloNaLista(ModeloProjeto Modelo, int Etapas, int Tarefas, int Itens)
    {
        public Guid Id => Modelo.Id;
        public string Nome => Modelo.Nome;
        public string Descricao => Modelo.Descricao;

        public string Resumo =>
            $"{Frase(Etapas, "etapa", "etapas")} · "
            + $"{Frase(Tarefas, "tarefa", "tarefas")} · "
            + $"{Frase(Itens, "item de checklist", "itens de checklist")}";

        private static string Frase(int n, string um, string varios) =>
            $"{n} {(n == 1 ? um : varios)}";
    }

    private static Repositorio RepositorioDePrevia()
    {
        var banco = new Banco(Path.Combine(Path.GetTempPath(), "gea-previa.db"));
        using (var con = banco.Abrir()) Verao.Data.Servidor.EsquemaEspelho.Criar(con);
        return new Repositorio(banco);
    }
}


/// <summary>Uma fase (grupo de templates) na tela Templates: o nome se edita ali e grava ao sair do campo.</summary>
public sealed partial class FaseDoTemplateViewModel : ViewModelBase
{
    private readonly Action<Guid, string> _renomear;
    private readonly Action<Guid> _excluir;
    private string _nomeGravado;

    public FaseDoTemplateViewModel(ModeloGrupo grupo, Action<Guid, string> renomear, Action<Guid> excluir)
    {
        Id = grupo.Id;
        Nome = _nomeGravado = grupo.Nome;
        _renomear = renomear;
        _excluir = excluir;
        Modelos.CollectionChanged += (_, _) => OnPropertyChanged(nameof(Vazia));
    }

    private FaseDoTemplateViewModel()
    {
        Nome = _nomeGravado = "Sem fase";
        EhSemFase = true;
        _renomear = (_, _) => { };
        _excluir = _ => { };
        Modelos.CollectionChanged += (_, _) => OnPropertyChanged(nameof(Vazia));
    }

    /// <summary>O grupo dos templates que não são de nenhuma fase. Não se renomeia, não se apaga: só recebe e entrega.</summary>
    public static FaseDoTemplateViewModel SemFase() => new();

    public Guid Id { get; }
    public bool EhSemFase { get; }
    public bool PodeEditar => !EhSemFase;

    /// <summary>Os templates desta fase, por nome (a hierarquia: a fase é o pai, eles são os filhos).</summary>
    public ObservableCollection<ModelosViewModel.ModeloNaLista> Modelos { get; } = [];

    public bool Vazia => Modelos.Count == 0;

    /// <summary>"Sem fase" só leva título quando existe alguma fase; sem nenhuma, a lista é só a lista de templates.</summary>
    [ObservableProperty] public partial bool CabecalhoVisivel { get; set; } = true;

    /// <summary>Verdadeiro enquanto um template está sendo arrastado por cima desta fase (para ela se acender).</summary>
    [ObservableProperty] public partial bool Destacada { get; set; }

    [ObservableProperty] public partial string Resumo { get; set; } = "";

    public void AtualizarResumo() =>
        Resumo = Modelos.Count switch { 0 => "nenhum template", 1 => "1 template", var n => $"{n} templates" };

    /// <summary>Põe o template na ordem alfabética dos que já estão aqui (a mesma ordem da lista inteira).</summary>
    public void InserirOrdenado(ModelosViewModel.ModeloNaLista item)
    {
        var posicao = 0;
        while (posicao < Modelos.Count
               && string.Compare(Modelos[posicao].Nome, item.Nome, StringComparison.CurrentCultureIgnoreCase) <= 0)
            posicao++;
        Modelos.Insert(posicao, item);
    }

    [ObservableProperty] public partial string Nome { get; set; }

    /// <summary>Chamado ao sair do campo: só grava se mudou e não ficou em branco.</summary>
    public void ConfirmarNome()
    {
        var nome = Nome.Trim();
        if (nome.Length == 0) { Nome = _nomeGravado; return; }
        if (nome == _nomeGravado) return;

        _renomear(Id, nome);
        _nomeGravado = nome;
        if (Nome != nome) Nome = nome;   // sem os espaços das pontas
    }

    [RelayCommand]
    private void Excluir() => _excluir(Id);
}
