using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>
/// O quadro Kanban do Acompanhamento (CRM): os leads que o formulário
/// público de Briefing recebeu, um cartão por resposta, organizados nas
/// etapas do funil que o escritório mesmo desenha — mesmo padrão de
/// <see cref="TarefasViewModel"/>, mas para leads em vez de tarefas.
///
/// A diferença de fundo: quem grava uma resposta nova é sempre o visitante
/// anônimo do site (nunca esta tela), então <see cref="Carregar"/> primeiro
/// garante que toda resposta sem lead ainda ganhe um, na primeira coluna —
/// ver <see cref="Repositorio.SincronizarLeadsComBriefing"/>.
/// </summary>
public sealed partial class AcompanhamentoBriefingViewModel : ViewModelBase
{
    private readonly Repositorio _repo;

    /// <summary>Avisa a janela principal que um projeto nasceu daqui, para
    /// ela trocar de tela e abrir a ficha dele — ver MainViewModel.</summary>
    private readonly Action<Guid>? _aoCriarProjeto;

    public ObservableCollection<ColunaCrmViewModel> Colunas { get; } = [];

    [ObservableProperty] public partial bool SemLeads { get; set; }

    /// <summary>O lead aberto no painel lateral — a ficha com pergunta e
    /// resposta, a mesma que a tela mostrava antes de virar quadro.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PainelAberto))]
    public partial LeadBriefingViewModel? Aberto { get; set; }

    public bool PainelAberto => Aberto is not null;

    public AcompanhamentoBriefingViewModel(Repositorio repo, Action<Guid>? aoCriarProjeto = null)
    {
        _repo = repo;
        _aoCriarProjeto = aoCriarProjeto;
        Carregar();
    }

    [RelayCommand]
    public void Carregar()
    {
        _repo.SincronizarLeadsComBriefing();

        var formulario = _repo.LerFormularioPrecificacao();
        var porColuna = _repo.ListarLeadsDoQuadro()
            .Select(l => new LeadCrmViewModel(l, formulario))
            .GroupBy(l => l.ColunaId ?? Guid.Empty)
            .ToDictionary(g => g.Key, g => g.ToList());

        Colunas.Clear();
        foreach (var c in _repo.ListarColunasCrm())
        {
            var vm = new ColunaCrmViewModel(c.Id, c.Nome);
            if (porColuna.TryGetValue(c.Id, out var leads))
                foreach (var l in leads)
                    vm.Leads.Add(l);
            Colunas.Add(vm);
        }

        SemLeads = Colunas.SelectMany(c => c.Leads).Count() == 0;
    }

    // ------------------------------------------------------------------ colunas

    [RelayCommand]
    private void AdicionarColuna()
    {
        var id = _repo.CriarColunaCrm("Nova etapa");
        Colunas.Add(new ColunaCrmViewModel(id, "Nova etapa") { Editando = true });
    }

    public void ConfirmarNomeColuna(ColunaCrmViewModel coluna)
    {
        coluna.Editando = false;

        var nome = coluna.Nome.Trim();
        if (string.IsNullOrEmpty(nome))
        {
            Carregar();
            return;
        }

        coluna.Nome = nome;
        _repo.RenomearColunaCrm(coluna.Id, nome);
    }

    public int ContarLeads(ColunaCrmViewModel coluna) =>
        _repo.ContarLeadsDaColuna(coluna.Id);

    public void ExcluirColuna(ColunaCrmViewModel coluna)
    {
        if (_repo.ExcluirColunaCrmSeVazia(coluna.Id))
            Colunas.Remove(coluna);
    }

    // --------------------------------------------------------------------- leads

    /// <summary>Move um cartão para outra etapa do funil.</summary>
    public void MoverLead(LeadCrmViewModel lead, ColunaCrmViewModel destino)
    {
        if (lead.ColunaId == destino.Id)
            return;

        _repo.MoverLead(lead.Id, destino.Id);
        Carregar();
    }

    public void AbrirLead(LeadCrmViewModel cartao)
    {
        var formulario = _repo.LerFormularioPrecificacao();
        var catalogo = _repo.ListarTiposDeProjeto(incluirInativos: true);
        var pisoDeVenda = _repo.PisoDeVendaVigente();

        var dados = _repo.ListarLeadsDoQuadro()
            .FirstOrDefault(l => l.Lead.Id == cartao.Id);
        if (dados is null) return;

        Aberto = new LeadBriefingViewModel(_repo, dados.Lead, dados.Resposta, formulario, catalogo, pisoDeVenda,
            CriarProjetoDoLead);
    }

    public void FecharPainel()
    {
        // A temperatura manual pode ter mudado com o painel aberto — sem
        // recarregar, o cartão do quadro ficaria mostrando a cor antiga até
        // o próximo "atualizar".
        var mudou = Aberto is not null;
        Aberto = null;
        if (mudou) Carregar();
    }

    public void ExcluirLeadAberto()
    {
        if (Aberto is not { } lead) return;

        _repo.ExcluirLead(lead.LeadId, lead.BriefingRespostaId);
        Aberto = null;
        Carregar();
    }

    private void CriarProjetoDoLead(Guid projetoId)
    {
        Aberto = null;
        Carregar();
        _aoCriarProjeto?.Invoke(projetoId);
    }

    // ------------------------------------------------------ pasta automática

    private static bool _processandoLeads;

    /// <summary>
    /// Roda sozinho depois de todo sincronismo (ver App.axaml.cs) — nenhuma
    /// tela de Acompanhamento precisa estar aberta. Garante um lead_crm para
    /// toda resposta nova e, para quem já trouxe arquivo de verdade, cria a
    /// pasta (com a subpasta de cada pergunta), baixa tudo sozinho e apaga o
    /// original do Storage assim que a cópia local está confirmada — o dono
    /// já tem backup próprio da pasta local, então não faz sentido o mesmo
    /// arquivo continuar ocupando o bucket (20 MB por arquivo, plano
    /// gratuito) depois de entregue.
    ///
    /// Só nasce pasta para lead que trouxe arquivo — um lead sem upload
    /// nenhum não ganha pasta vazia à toa.
    /// </summary>
    public static async Task ProcessarLeadsAutomaticamenteAsync(Repositorio repo, Sessao? sessao)
    {
        if (sessao is null || sessao.EmpresaId is not { } empresaId || _processandoLeads) return;
        _processandoLeads = true;
        try
        {
            repo.SincronizarLeadsComBriefing();

            // Ainda não escolhida (Arquivos, "escolher pasta") — sem erro
            // nenhum, só tenta de novo no próximo sincronismo.
            var raiz = ArquivosViewModel.LerRaizLocal(empresaId);
            if (raiz is null) return;

            var formulario = repo.LerFormularioPrecificacao();
            var catalogo = repo.ListarTiposDeProjeto(incluirInativos: true);

            foreach (var (lead, resposta) in repo.ListarLeadsDoQuadro())
            {
                var respostas = FormatadorRespostaBriefing.Formatar(formulario, catalogo, resposta.RespostasJson);
                var arquivos = respostas.SelectMany(r => r.Arquivos).ToList();
                if (arquivos.Count == 0) continue;

                try
                {
                    var nomePasta = lead.PastaLocal;
                    if (nomePasta is null)
                    {
                        var nomeCliente = string.IsNullOrWhiteSpace(resposta.Nome) ? "(sem nome)" : resposta.Nome;
                        var sugestao = SugestorNomeProjeto.Sugerir(nomeCliente, formulario, catalogo, resposta.RespostasJson);
                        nomePasta = NomeDePastaDisponivel(raiz, sugestao.Nome);
                        Directory.CreateDirectory(Path.Combine(raiz, nomePasta));
                        repo.SalvarPastaLocalDoLead(lead.Id, nomePasta);
                    }

                    foreach (var arquivo in arquivos)
                    {
                        var pastaDestino = Path.Combine(raiz, nomePasta, arquivo.SubpastaUpload);
                        var destino = Path.Combine(pastaDestino, arquivo.Nome);

                        if (!File.Exists(destino)) // já baixado numa volta anterior?
                        {
                            var bytes = await sessao.BaixarArquivoAsync("briefing-arquivos", arquivo.Caminho);
                            Directory.CreateDirectory(pastaDestino);
                            await File.WriteAllBytesAsync(destino, bytes);
                        }

                        try
                        {
                            // Sem estado próprio de "já apagado": tenta de
                            // novo em toda volta enquanto o arquivo local
                            // existir. Sai caro só se a exclusão continuar
                            // falhando por muito tempo — improvável, e ainda
                            // assim inofensivo (a cópia local já está feita).
                            await sessao.ApagarArquivoAsync("briefing-arquivos", arquivo.Caminho);
                        }
                        catch (Exception ex_)
                        {
                            global::Verao.Data.Registro.Erro("AcompanhamentoBriefingViewModel", ex_);
                            // Rede fora do ar, ou alguém já apagou por outro
                            // caminho — tenta de novo no próximo sincronismo.
                        }
                    }
                }
                catch (Exception ex_)
                {
                    global::Verao.Data.Registro.Erro("AcompanhamentoBriefingViewModel", ex_);
                    // Uma falha (rede, um arquivo específico) não pode
                    // impedir os outros leads de serem processados — este
                    // aqui tenta de novo no próximo sincronismo.
                }
            }
        }
        finally
        {
            _processandoLeads = false;
        }
    }

    /// <summary>"Fulano - Casa - Reforma", "Fulano - Casa - Reforma (2)"... —
    /// dois leads podem sugerir o mesmo nome (mesmo cliente respondendo de
    /// novo, ou coincidência), e a pasta de um não pode engolir a do outro.</summary>
    private static string NomeDePastaDisponivel(string raiz, string nomeSugerido)
    {
        var nome = nomeSugerido;
        var tentativa = 2;
        while (Directory.Exists(Path.Combine(raiz, nome)))
            nome = $"{nomeSugerido} ({tentativa++})";
        return nome;
    }
}

/// <summary>Um lead, já pronto para a tela: contato, quando chegou, o valor
/// estimado (quando dá para calcular) e a lista de pergunta/resposta.</summary>
public sealed partial class LeadBriefingViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly LeadCrm _leadCrm;
    private readonly BriefingResposta _lead;
    private readonly Action<Guid> _aoCriarProjeto;
    private readonly (string Nome, TipoProjeto? Tipo) _sugestaoProjeto;

    public Guid LeadId => _leadCrm.Id;
    public Guid BriefingRespostaId => _lead.Id;

    public string Nome => string.IsNullOrWhiteSpace(_lead.Nome) ? "(sem nome)" : _lead.Nome;
    public string Email => _lead.Email;
    public string Telefone => _lead.Telefone;
    public string Endereco => _lead.Endereco;
    public bool TemEmail => !string.IsNullOrWhiteSpace(Email);
    public bool TemTelefone => !string.IsNullOrWhiteSpace(Telefone);
    public bool TemEndereco => !string.IsNullOrWhiteSpace(Endereco);

    public string CriadoEmTexto => _lead.CriadoEm.ToString("dd/MM/yyyy 'às' HH:mm");

    private readonly double? _valorEstimado;

    public bool TemValorEstimado => _valorEstimado is not null;
    public string ValorEstimadoTexto => _valorEstimado is { } v
        ? Numeros.FormatarMoeda(v)
        : "sem estimativa (tipo de projeto ou área não informados)";

    /// <summary>O que as respostas com flag calculam sozinhas — mostrado
    /// mesmo quando há uma manual, para quem for revisar saber os dois.</summary>
    private readonly NivelTemperatura? _temperaturaCalculada;

    public IReadOnlyList<NivelTemperatura> NiveisDeTemperatura => TemperaturaLead.Niveis;

    /// <summary>Nulo enquanto ninguém corrigiu à mão — ver
    /// servidor/26_temperatura_manual_lead.sql. Escolher aqui já grava:
    /// não existe passo de "salvar" à parte nesta ficha.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemTemperaturaManual))]
    [NotifyPropertyChangedFor(nameof(TemTemperatura))]
    [NotifyPropertyChangedFor(nameof(TemperaturaTexto))]
    [NotifyPropertyChangedFor(nameof(TemperaturaMuitoFria))]
    [NotifyPropertyChangedFor(nameof(TemperaturaFria))]
    [NotifyPropertyChangedFor(nameof(TemperaturaQuente))]
    [NotifyPropertyChangedFor(nameof(TemperaturaMuitoQuente))]
    public partial NivelTemperatura? NivelManual { get; set; }

    public bool TemTemperaturaManual => NivelManual is not null;

    private NivelTemperatura? Efetiva => NivelManual ?? _temperaturaCalculada;

    public bool TemTemperatura => Efetiva is not null;
    public string TemperaturaTexto => Efetiva?.Nome ?? "sem flag respondida ainda";
    public string TemperaturaCalculadaTexto => _temperaturaCalculada?.Nome ?? "sem flag respondida ainda";

    /// <summary>Mesma escala de cor do cartão do quadro (ver <see cref="LeadCrmViewModel"/>).</summary>
    public bool TemperaturaMuitoFria => Efetiva?.MuitoFria ?? false;
    public bool TemperaturaFria => Efetiva?.Fria ?? false;
    public bool TemperaturaQuente => Efetiva?.Quente ?? false;
    public bool TemperaturaMuitoQuente => Efetiva?.MuitoQuente ?? false;

    public List<ItemRespostaBriefing> Respostas { get; }

    /// <summary>"Nome do cliente - Tipo de projeto - Tipo de obra" — o que
    /// já dá para saber sem perguntar de novo ao cliente.</summary>
    public string NomeProjetoSugerido => _sugestaoProjeto.Nome;

    /// <summary>Nulo enquanto este lead não tiver um projeto criado a
    /// partir dele. Esconde o botão de criar — sem isto, clicar de novo
    /// criaria um segundo projeto e o lead perderia o vínculo com o primeiro.</summary>
    public string? NomeProjetoVinculado { get; }

    public bool TemProjetoVinculado => NomeProjetoVinculado is not null;

    // ------------------------------------------------------- arquivos do lead

    /// <summary>Todo arquivo que chegou de verdade ao Storage, juntando
    /// todas as perguntas de upload desta resposta — ver
    /// servidor/29_briefing_upload_arquivo.sql.</summary>
    private List<ArquivoRecebidoBriefing> ArquivosRecebidos => Respostas.SelectMany(r => r.Arquivos).ToList();

    public bool TemArquivosParaBaixar => ArquivosRecebidos.Count > 0;

    public LeadBriefingViewModel(
        Repositorio repo, LeadCrm leadCrm, BriefingResposta lead, FormularioPrecificacao formulario,
        IReadOnlyList<TipoProjeto> catalogo, double pisoDeVenda, Action<Guid> aoCriarProjeto)
    {
        _repo = repo;
        _leadCrm = leadCrm;
        _lead = lead;
        _aoCriarProjeto = aoCriarProjeto;

        _valorEstimado = EstimadorPrecoBriefing.Estimar(formulario, catalogo, lead.RespostasJson, pisoDeVenda);
        _temperaturaCalculada = CalculadorTemperaturaBriefing.Calcular(formulario, lead.RespostasJson);
        Respostas = FormatadorRespostaBriefing.Formatar(formulario, catalogo, lead.RespostasJson);
        _sugestaoProjeto = SugestorNomeProjeto.Sugerir(Nome, formulario, catalogo, lead.RespostasJson);
        NomeProjetoVinculado = leadCrm.ProjetoId is { } id ? repo.ObterProjeto(id)?.Nome : null;

        // Sem gravar de volta: é a mesma correção que já veio do banco, só
        // virando o objeto que o ComboBox sabe mostrar.
        _silencioso = true;
        NivelManual = leadCrm.TemperaturaManual is { } valor
            ? TemperaturaLead.Niveis.First(n => n.Valor == valor)
            : null;
        _silencioso = false;
    }

    private bool _silencioso;

    partial void OnNivelManualChanged(NivelTemperatura? value)
    {
        if (!_silencioso)
            _repo.DefinirTemperaturaManual(LeadId, value?.Valor);
    }

    [RelayCommand]
    private void LimparTemperaturaManual() => NivelManual = null;

    /// <summary>
    /// Cria o projeto já com o nome sugerido e, quando o lead respondeu
    /// "tipo de projeto", já vinculado a ele — a mesma amarração que se
    /// faria abrindo o projeto na mão depois.
    /// </summary>
    [RelayCommand]
    private void CriarProjeto()
    {
        var id = _repo.CriarProjeto(_sugestaoProjeto.Nome, cliente: Nome);

        if (_repo.ObterProjeto(id) is { } projeto)
        {
            if (_sugestaoProjeto.Tipo is { } tipo)
                projeto.TipoProjetoId = tipo.Id;

            // Se o arquivo já chegou antes de alguém clicar aqui (o caminho
            // comum agora — ver AcompanhamentoBriefingViewModel.ProcessarLeadsAutomaticamenteAsync),
            // a pasta já existe com os arquivos dentro dela. O projeto herda
            // esse nome em vez de "Criar pasta no Drive" abrir uma segunda,
            // vazia, com o nome atual do projeto.
            if (_leadCrm.PastaLocal is { } pastaLocal)
                projeto.PastaDriveId = pastaLocal;

            _repo.SalvarProjeto(projeto);
        }

        // Sem isto, o Verão nunca saberia depois em qual pasta do Drive
        // colocar um arquivo que chegasse por este lead — o vínculo só
        // existe porque o projeto nasceu daqui, e não de outro jeito.
        _repo.VincularLeadAoProjeto(LeadId, id);

        _aoCriarProjeto(id);
    }
}
