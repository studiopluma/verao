using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Data;
using Verao.Data.Servidor;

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
    private readonly Guid _empresaId;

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

    // ---------------------------------------------------------- financeiro

    /// <summary>
    /// Catálogo de tipos de projeto, para o combo desta ficha. É o mesmo
    /// catálogo usado no módulo Financeiro — só o vínculo muda de tela.
    /// </summary>
    public List<TipoProjeto> TiposDeProjeto { get; private set; } = [];

    [ObservableProperty] public partial TipoProjeto? TipoSelecionado { get; set; }

    /// <summary>
    /// Área construída, a mesma do formulário de precificação — mas editável
    /// depois de pronto, para virar a área real do projeto entregue.
    /// </summary>
    [ObservableProperty] public partial string AreaTexto { get; set; } = "";

    // ----------------------------------------------------------------- drive

    /// <summary>
    /// Guarda o nome de pasta usado na criação — não é mais um id do Google
    /// (a integração agora é por pasta local sincronizada, ver
    /// <see cref="ArquivosViewModel"/>), mas o nome continua nesta coluna
    /// porque a migração já rodou e trocar de coluna não ganharia nada. Ele
    /// existe pra sobreviver a um projeto ser renomeado depois: a pasta já
    /// criada continua sendo achada pelo nome antigo.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemPastaDrive))]
    public partial string? PastaDriveId { get; set; }

    public bool TemPastaDrive => PastaDriveId is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemRecadoDrive))]
    public partial string RecadoDrive { get; set; } = "";

    public bool TemRecadoDrive => RecadoDrive.Length > 0;

    /// <summary>
    /// Cria a pasta deste projeto dentro da raiz escolhida na tela de
    /// Arquivos, com o próprio nome do projeto — a mesma amarração de
    /// sempre entre nome do projeto e nome da pasta, sem precisar digitar
    /// de novo. Sem rede: é só criar uma pasta no disco, porque quem leva
    /// isso para a nuvem é o Google Drive para Computador, sozinho.
    /// </summary>
    public void CriarPastaDoProjeto()
    {
        RecadoDrive = "";
        try
        {
            var raiz = ArquivosViewModel.LerRaizLocal(_empresaId)
                ?? throw new InvalidOperationException(
                    "Ainda não foi escolhida a pasta de projetos. Abra Arquivos e escolha onde ela fica.");

            Directory.CreateDirectory(Path.Combine(raiz, Nome));

            PastaDriveId = Nome;
            _projeto.PastaDriveId = Nome;
            _repo.SalvarProjeto(_projeto);
        }
        catch (Exception e)
        {
            RecadoDrive = e.Message;
        }
    }

    // ------------------------------------------------------------------ abas

    /// <summary>A aba aberta na tela do projeto: "dados" ou "templates". Sempre abre em Dados.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NaAbaDados), nameof(NaAbaTemplates), nameof(NaAbaAcompanhamento), nameof(NaAbaDocumentos), nameof(NaAbaConversa))]
    public partial string AbaAtual { get; set; } = "dados";

    public bool NaAbaDados => AbaAtual == "dados";
    public bool NaAbaTemplates => AbaAtual == "templates";
    public bool NaAbaAcompanhamento => AbaAtual == "acompanhamento";
    public bool NaAbaDocumentos => AbaAtual == "documentos";
    public bool NaAbaConversa => AbaAtual == "conversa";

    /// <summary>A conversa deste projeto (os comentários). Só existe com alguém logado: mensagem precisa de autor.</summary>
    public ConversaViewModel? ConversaDoProjeto { get; }

    public bool TemConversa => ConversaDoProjeto is not null;

    /// <summary>Quem monta a janela principal quer saber quando a conversa passa a estar à vista (para marcar como lida).</summary>
    public Action? AoAbrirConversa { get; set; }

    [RelayCommand]
    private void SelecionarAba(string? aba)
    {
        if (aba is "dados" or "templates" or "acompanhamento" or "documentos" or "conversa") AbaAtual = aba;
        if (aba == "acompanhamento") Acompanhamento.AtualizarCliente();
        if (aba == "documentos") CarregarDocumentos();
        if (aba == "templates") AtualizarEstadosDasFases();
        if (aba == "conversa")
        {
            ConversaDoProjeto?.Carregar();
            AoAbrirConversa?.Invoke();
        }
    }

    // ------------------------------------------------------- aba Documentos

    /// <summary>
    /// Os modelos de documento do escritório, para gerar um deles NESTE projeto. Quem gera é a tela
    /// Documentos, que já sabe pedir o que falta e guardar na pasta do projeto: aqui só se escolhe o modelo
    /// e se vai para lá com o projeto e o cliente já escolhidos.
    /// </summary>
    public ObservableCollection<ModeloDocumentoItem> ModelosDeDocumento { get; } = [];

    /// <summary>O que já foi gerado para este projeto (os mais recentes primeiro).</summary>
    public ObservableCollection<DocumentoDoProjetoItem> DocumentosDoProjeto { get; } = [];

    public bool TemModelosDeDocumento => ModelosDeDocumento.Count > 0;
    public bool SemModelosDeDocumento => ModelosDeDocumento.Count == 0;
    public bool TemDocumentosDoProjeto => DocumentosDoProjeto.Count > 0;

    /// <summary>(modelo, projeto): quem monta a janela principal leva a pessoa para a tela Documentos.</summary>
    public Action<Guid, Guid>? UsarModeloNoProjeto { get; set; }

    private void CarregarDocumentos()
    {
        ModelosDeDocumento.Clear();
        foreach (var m in _repo.ListarModelosDeDocumento())
            ModelosDeDocumento.Add(new ModeloDocumentoItem(m));

        DocumentosDoProjeto.Clear();
        foreach (var g in _repo.ListarDocumentosGerados(_projeto.Id, limite: 30))
            DocumentosDoProjeto.Add(new DocumentoDoProjetoItem(g.NomeArquivo, g.ModeloNome, g.GeradoEm.ToString("dd/MM/yyyy HH:mm")));

        OnPropertyChanged(nameof(TemModelosDeDocumento));
        OnPropertyChanged(nameof(SemModelosDeDocumento));
        OnPropertyChanged(nameof(TemDocumentosDoProjeto));
    }

    [RelayCommand]
    private void UsarModelo(ModeloDocumentoItem? modelo)
    {
        if (modelo is not null) UsarModeloNoProjeto?.Invoke(modelo.Id, _projeto.Id);
    }

    // ----------------------------------------- vincular uma pasta que já existe

    /// <summary>
    /// As pastas que já existem dentro da raiz de projetos e ainda não pertencem a outro
    /// projeto: o que dá para vincular em vez de criar uma pasta nova (item N2).
    /// </summary>
    public ObservableCollection<string> PastasExistentes { get; } = [];

    public bool TemPastasExistentes => PastasExistentes.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeVincularPasta))]
    public partial string? PastaParaVincular { get; set; }

    public bool PodeVincularPasta => !string.IsNullOrEmpty(PastaParaVincular);

    /// <summary>
    /// Lê as subpastas da raiz. Só lê o disco: não cria nem muda nada. Pastas que outro projeto
    /// já usa ficam de fora, para duas fichas não apontarem para a mesma pasta por engano.
    /// </summary>
    public void CarregarPastasExistentes()
    {
        PastasExistentes.Clear();
        PastaParaVincular = null;

        try
        {
            var raiz = ArquivosViewModel.LerRaizLocal(_empresaId);
            if (raiz is null) { OnPropertyChanged(nameof(TemPastasExistentes)); return; }

            var emUso = _repo.ListarProjetos(incluirArquivados: true)
                .Where(p => p.Id != _projeto.Id && !string.IsNullOrEmpty(p.PastaDriveId))
                .Select(p => p.PastaDriveId!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var nome in Directory.EnumerateDirectories(raiz)
                         .Select(d => Path.GetFileName(d))
                         .Where(n => !string.IsNullOrEmpty(n) && !n.StartsWith('.') && !emUso.Contains(n))
                         .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase))
                PastasExistentes.Add(nome);
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("EdicaoProjetoViewModel", ex_);
        }

        OnPropertyChanged(nameof(TemPastasExistentes));
    }

    /// <summary>Liga este projeto à pasta escolhida (que já existe). Não mexe no conteúdo da pasta.</summary>
    public void VincularPastaExistente()
    {
        RecadoDrive = "";

        if (PastaParaVincular is not { Length: > 0 } nome) return;

        try
        {
            // Só nomes de pasta, nunca caminhos: a pasta tem de estar DENTRO da raiz de projetos.
            if (Path.GetFileName(nome) != nome)
                throw new InvalidOperationException("Escolha uma das pastas da lista.");

            var raiz = ArquivosViewModel.LerRaizLocal(_empresaId)
                ?? throw new InvalidOperationException(
                    "Ainda não foi escolhida a pasta de projetos. Abra Arquivos e escolha onde ela fica.");

            if (!Directory.Exists(Path.Combine(raiz, nome)))
                throw new InvalidOperationException($"A pasta “{nome}” não existe mais.");

            PastaDriveId = nome;
            _projeto.PastaDriveId = nome;
            _repo.SalvarProjeto(_projeto);
            PastasExistentes.Clear();
            OnPropertyChanged(nameof(TemPastasExistentes));
        }
        catch (Exception e)
        {
            RecadoDrive = e.Message;
        }
    }

    // ------------------------------------------------------- aplicar modelo

    /// <summary>
    /// Os modelos do escritório, um por linha com uma caixa de marcar — mais
    /// de um pode estar ligado no mesmo projeto ao mesmo tempo. Fica no
    /// painel do projeto, e não na tela de modelos, porque é aqui que se
    /// está quando se pensa "isto vai precisar de tudo".
    /// </summary>
    public ObservableCollection<ModeloAplicavelViewModel> Modelos { get; } = [];

    public bool TemModelos => Modelos.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemRecadoModelo))]
    public partial string RecadoModelo { get; set; } = "";

    public bool TemRecadoModelo => RecadoModelo.Length > 0;

    private void CarregarModelos()
    {
        var aplicados = _repo.ModelosAplicados(_projeto.Id);

        Modelos.Clear();
        foreach (var m in _repo.ListarModelos())
            Modelos.Add(new ModeloAplicavelViewModel(m, aplicados.Contains(m.Id), AlternarModelo));

        CarregarFases();
    }

    // --------------------------------------------------------------- fases (M4)

    /// <summary>
    /// Os templates agrupados por fase, cada fase com a caixa "contratada" e o estado dela neste
    /// projeto. Os templates sem fase ficam num grupo à parte, sempre liberados. Os itens são OS
    /// MESMOS objetos de <see cref="Modelos"/>, só reorganizados.
    /// </summary>
    public ObservableCollection<FaseNoProjetoViewModel> Fases { get; } = [];

    public bool TemFases => Fases.Any(f => f.TemFase);

    private void CarregarFases()
    {
        Fases.Clear();

        var grupos = _repo.ListarGruposDeModelo();
        var contratadas = _repo.FasesContratadas(_projeto.Id);
        var porGrupo = _repo.ModelosPorGrupo();
        var daFase = new HashSet<Guid>();

        foreach (var g in grupos)
        {
            var itens = (porGrupo.GetValueOrDefault(g.Id) ?? [])
                .Select(id => Modelos.FirstOrDefault(m => m.Id == id))
                .OfType<ModeloAplicavelViewModel>()
                .ToList();
            foreach (var i in itens) daFase.Add(i.Id);

            Fases.Add(new FaseNoProjetoViewModel(g, itens, contratadas.Contains(g.Id), AlternarFaseContratada));
        }

        // Templates sem fase: sempre liberados.
        var soltos = Modelos.Where(m => !daFase.Contains(m.Id)).ToList();
        if (soltos.Count > 0)
            Fases.Add(new FaseNoProjetoViewModel(null, soltos, contratada: true, AlternarFaseContratada));

        AtualizarEstadosDasFases();
        OnPropertyChanged(nameof(TemFases));
    }

    /// <summary>Recalcula o estado de cada fase pelas tarefas do projeto (leitura pura).</summary>
    public void AtualizarEstadosDasFases()
    {
        var contagem = _repo.ContarTarefasPorFase(_projeto.Id);
        foreach (var f in Fases.Where(f => f.TemFase))
        {
            var (tarefas, concluidas) = contagem.GetValueOrDefault(f.Id!.Value);
            f.DefinirEstado(Verao.Core.Modelos.Fases.Estado(f.Contratada, tarefas, concluidas));
        }
    }

    private void AlternarFaseContratada(FaseNoProjetoViewModel fase)
    {
        if (fase.Id is not { } grupo) return;

        _repo.DefinirFaseContratada(_projeto.Id, grupo, fase.Contratada);
        RecadoModelo = fase.Contratada
            ? $"“{fase.Nome}” contratada: os templates dela já podem ser aplicados."
            : $"“{fase.Nome}” não está mais contratada. As tarefas que já existem ficam; só não dá para aplicar mais templates dela.";
        AtualizarEstadosDasFases();
        _aoMudar();
    }

    /// <summary>
    /// Marcar aplica as tarefas do template (some ao que já existe — nunca
    /// substitui). Desmarcar só é aceito se nenhuma tarefa dele já tiver
    /// tempo registrado; senão a caixa volta a marcar sozinha e a tela
    /// explica o motivo, em vez de apagar hora de trabalho de alguém.
    /// </summary>
    private void AlternarModelo(ModeloAplicavelViewModel item)
    {
        if (item.Aplicado)
        {
            // Fase não contratada: o template não é aplicado (M4). A caixa volta sozinha.
            if (!_repo.PodeAplicarModelo(_projeto.Id, item.Id))
            {
                item.Aplicado = false;   // desfaz o clique
                RecadoModelo = $"“{item.Nome}” é de uma fase que este projeto não contratou. " +
                               "Marque a fase como contratada para poder aplicar.";
                return;
            }

            // A data de início do projeto manda; sem ela, hoje.
            var inicio = Inicio is { } i
                ? DateOnly.FromDateTime(i)
                : DateOnly.FromDateTime(DateTime.Today);

            var r = _repo.AplicarModelo(item.Id, _projeto.Id, inicio);

            RecadoModelo = r.Tarefas == 0
                ? $"“{item.Nome}” está vazio."
                : $"“{item.Nome}”: {Contar(r.Tarefas, "tarefa", "tarefas")} e "
                  + $"{Contar(r.Itens, "item de checklist", "itens de checklist")} "
                  + $"a partir de {inicio:dd/MM/yyyy}.";
        }
        else
        {
            if (!_repo.PodeRemoverModelo(_projeto.Id, item.Id))
            {
                item.Aplicado = true;   // desfaz o clique
                RecadoModelo = $"“{item.Nome}” não pode ser desligado: pelo menos uma "
                    + "tarefa dele já tem tempo registrado. Tarefas com trabalho contado "
                    + "não podem ser removidas assim.";
                return;
            }

            var quantas = _repo.RemoverModelo(_projeto.Id, item.Id);
            RecadoModelo = $"“{item.Nome}” desligado: {Contar(quantas, "tarefa removida", "tarefas removidas")}.";
        }

        AtualizarEstadosDasFases();
        _aoMudar();

        static string Contar(int n, string um, string varios) =>
            $"{n} {(n == 1 ? um : varios)}";
    }

    public EdicaoProjetoViewModel(Projeto projeto, Repositorio repo, Action aoMudar, Sessao? sessao = null)
    {
        _projeto = projeto;
        _repo = repo;
        _aoMudar = aoMudar;
        _empresaId = sessao?.EmpresaId ?? Guid.Empty;
        PastaDriveId = projeto.PastaDriveId;
        if (PastaDriveId is null) CarregarPastasExistentes();

        Nome = projeto.Nome;
        Codigo = projeto.Codigo;

        CarregarModelos();
        RecarregarClientes();
        Cliente = projeto.Cliente;
        ClienteSelecionado = Clientes.FirstOrDefault(c => c.Id == projeto.ContatoId);
        Situacao = projeto.Situacao;
        Inicio = projeto.Inicio?.ToDateTime(TimeOnly.MinValue);
        Entrega = projeto.Entrega?.ToDateTime(TimeOnly.MinValue);

        TiposDeProjeto = repo.ListarTiposDeProjeto();
        TipoSelecionado = TiposDeProjeto.FirstOrDefault(t => t.Id == projeto.TipoProjetoId);
        AreaTexto = projeto.AreaConstruida is { } area ? Numeros.ComVirgula(area, 2) : "";

        // A aba Conversa: os comentários do projeto, o mesmo componente do chat da equipe.
        if (sessao?.Usuario is { } eu)
            ConversaDoProjeto = new ConversaViewModel(repo, eu.Id, Verao.Core.Modelos.Conversa.DoProjeto(projeto.Id),
                "Conversa do projeto", "Comentários deste projeto. Todo o escritório lê.");

        // A aba Acompanhamento. As funções leem o nome do projeto e do cliente de AGORA: eles podem
        // mudar na aba Dados com a ficha aberta.
        Acompanhamento = new AcompanhamentoProjetoViewModel(
            projeto.Id, repo, () => ClienteSelecionado, () => Nome, () => Cliente, aoMudar);

        _silencioso = false;
    }

    /// <summary>Reuniões, propostas de layout e o e-mail mensal deste projeto.</summary>
    public AcompanhamentoProjetoViewModel Acompanhamento { get; }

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

    partial void OnTipoSelecionadoChanged(TipoProjeto? value) => Gravar();

    /// <summary>
    /// Campo em branco desvincula a área — nem todo projeto começa com o
    /// número definido. Fora isso, mesma regra dos campos do Custo Fixo.
    /// </summary>
    public void ConfirmarArea()
    {
        var texto = AreaTexto.Trim();
        if (texto.Length == 0)
        {
            AreaTexto = "";
            Gravar();
            return;
        }

        var valor = Numeros.Ler(texto, _projeto.AreaConstruida ?? 0);
        AreaTexto = Numeros.ComVirgula(valor, 2);
        Gravar();
    }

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
        Acompanhamento?.AtualizarCliente();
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
        ConfirmarArea();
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
        _projeto.TipoProjetoId = TipoSelecionado?.Id;
        _projeto.AreaConstruida = AreaTexto.Trim().Length == 0
            ? null
            : Numeros.Ler(AreaTexto, _projeto.AreaConstruida ?? 0);

        _repo.SalvarProjeto(_projeto);
        _aoMudar();
    }
}

/// <summary>Uma linha da lista de templates do painel do projeto: o
/// template mais a caixa que diz se ele está ligado neste projeto.</summary>
public partial class ModeloAplicavelViewModel : ViewModelBase
{
    private readonly Action<ModeloAplicavelViewModel> _aoAlternar;

    /// <summary>Evita que desfazer o clique (recolocar a caixa marcada
    /// depois de uma recusa) dispare de novo o próprio alternar — sem isto,
    /// "recusar e remarcar" viraria "recusar, remarcar, aplicar de novo".</summary>
    private bool _silencioso;

    public Guid Id { get; }
    public string Nome { get; }

    [ObservableProperty] public partial bool Aplicado { get; set; }

    /// <summary>
    /// Falso quando o template é de uma fase que o projeto não contratou. Quem já está aplicado
    /// continua podendo ser desmarcado (a regra de tempo registrado vale); só não dá para aplicar.
    /// </summary>
    [ObservableProperty] public partial bool Habilitado { get; set; } = true;

    public ModeloAplicavelViewModel(ModeloProjeto modelo, bool aplicado, Action<ModeloAplicavelViewModel> aoAlternar)
    {
        Id = modelo.Id;
        Nome = modelo.Nome;
        _aoAlternar = aoAlternar;

        _silencioso = true;
        Aplicado = aplicado;
        _silencioso = false;
    }

    partial void OnAplicadoChanged(bool value)
    {
        if (_silencioso) return;

        // Fica marcado por toda a chamada, inclusive quando ela mesma
        // desfizer o clique (AlternarModelo reatribuindo Aplicado) — sem
        // isto, desfazer disparava este método de novo e reaplicava.
        _silencioso = true;
        _aoAlternar(this);
        _silencioso = false;
    }
}


/// <summary>
/// Uma fase (grupo de templates) na aba Templates do projeto: a caixa "contratada", o estado dela
/// neste projeto e os templates dela. Com <see cref="Id"/> nulo é o grupo "sem fase".
/// </summary>
public partial class FaseNoProjetoViewModel : ViewModelBase
{
    private readonly Action<FaseNoProjetoViewModel> _aoAlternar;
    private bool _silencioso;

    public Guid? Id { get; }
    public string Nome { get; }
    public bool TemFase => Id is not null;
    public ObservableCollection<ModeloAplicavelViewModel> Modelos { get; }

    [ObservableProperty] public partial bool Contratada { get; set; }

    [ObservableProperty] public partial string EstadoTexto { get; set; } = "";

    public bool TemEstado => EstadoTexto.Length > 0;

    public EstadoDaFase Estado { get; private set; }
    public bool Executada => Estado == EstadoDaFase.Executada;
    public bool EmAndamento => Estado == EstadoDaFase.EmAndamento;

    public FaseNoProjetoViewModel(ModeloGrupo? grupo, IEnumerable<ModeloAplicavelViewModel> modelos,
                                  bool contratada, Action<FaseNoProjetoViewModel> aoAlternar)
    {
        Id = grupo?.Id;
        Nome = grupo?.Nome ?? "Sem fase";
        Modelos = new ObservableCollection<ModeloAplicavelViewModel>(modelos);
        _aoAlternar = aoAlternar;

        _silencioso = true;
        Contratada = contratada;
        _silencioso = false;
        AplicarHabilitado();
    }

    partial void OnContratadaChanged(bool value)
    {
        AplicarHabilitado();
        if (_silencioso) return;
        _aoAlternar(this);
    }

    private void AplicarHabilitado()
    {
        foreach (var m in Modelos)
            m.Habilitado = !TemFase || Contratada;
    }

    public void DefinirEstado(EstadoDaFase estado)
    {
        Estado = estado;
        EstadoTexto = Fases.Texto(estado);
        OnPropertyChanged(nameof(TemEstado));
        OnPropertyChanged(nameof(Executada));
        OnPropertyChanged(nameof(EmAndamento));
    }
}

/// <summary>Uma linha da lista "gerados neste projeto" (aba Documentos).</summary>
public sealed record DocumentoDoProjetoItem(string NomeArquivo, string ModeloNome, string Quando);
