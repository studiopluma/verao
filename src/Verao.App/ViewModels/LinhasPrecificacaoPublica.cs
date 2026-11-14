using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>
/// As peças pequenas do formulário público de precificação (ver
/// claude/verao-financeiro-precificacao-base.md e o protótipo em
/// C:\Dev\Dados base\Precificador). O catálogo de tipos de projeto em si
/// mora em <see cref="TipoProjetoLinhaViewModel"/> — este arquivo é o resto:
/// os ambientes de cada tipo, e as perguntas/blocos do formulário com suas
/// opções, reunidos em <see cref="FormularioPrecificacaoViewModel"/>.
/// </summary>

/// <summary>Um ambiente do catálogo de um tipo de projeto — "Quarto", "Sala" —
/// usado pelas estratégias "composição de ambientes" e "slider".</summary>
public partial class AmbienteLinhaViewModel : ViewModelBase
{
    private readonly AmbientePrecificacao _ambiente;
    private readonly Action _aoMudar;
    private readonly Action<AmbienteLinhaViewModel> _aoExcluir;
    private bool _silencioso = true;

    public string Id => _ambiente.Id;

    [ObservableProperty] public partial string Nome { get; set; } = "";
    [ObservableProperty] public partial string AreaTexto { get; set; } = "";

    public AmbienteLinhaViewModel(AmbientePrecificacao ambiente, Action aoMudar,
        Action<AmbienteLinhaViewModel> aoExcluir)
    {
        _ambiente = ambiente;
        _aoMudar = aoMudar;
        _aoExcluir = aoExcluir;

        Nome = ambiente.Nome;
        AreaTexto = Numeros.ComVirgula(ambiente.AreaMedia, 1);

        _silencioso = false;
    }

    public void ConfirmarNome()
    {
        Nome = Nome.Trim();
        if (Nome.Length == 0) Nome = _ambiente.Nome;
        Gravar();
    }

    public void ConfirmarArea()
    {
        var v = Numeros.Ler(AreaTexto, _ambiente.AreaMedia);
        AreaTexto = Numeros.ComVirgula(v, 1);
        Gravar();
    }

    [RelayCommand]
    private void Excluir() => _aoExcluir(this);

    private void Gravar()
    {
        if (_silencioso) return;
        _ambiente.Nome = Nome;
        _ambiente.AreaMedia = Numeros.Ler(AreaTexto, _ambiente.AreaMedia);
        _aoMudar();
    }
}

/// <summary>Um ambiente do catálogo, na prévia do bloco "tamanho do projeto"
/// quando a estratégia é "composição de ambientes" — só de exibição/teste,
/// a quantidade digitada aqui não é gravada em lugar nenhum.</summary>
public partial class AmbientePreviaViewModel : ViewModelBase
{
    public string Nome { get; }
    public double AreaMedia { get; }

    /// <summary>Texto livre, como qualquer outro campo desta tela — não
    /// precisa validar número aqui porque nada além da própria prévia lê
    /// este valor.</summary>
    [ObservableProperty] public partial string QuantidadeTexto { get; set; } = "0";

    /// <summary>Cor de fundo do formulário, pra escurecer de leve o fundo
    /// deste campo — empurrada pelo bloco dono, não é gravada.</summary>
    [ObservableProperty] public partial string CorFundo { get; set; } = "#FFFFFF";

    /// <summary>Idem, o raio dos cantos do tema — empurrado pelo bloco
    /// dono, não é gravado.</summary>
    [ObservableProperty] public partial int Raio { get; set; }

    public AmbientePreviaViewModel(string nome, double areaMedia)
    {
        Nome = nome;
        AreaMedia = areaMedia;
    }
}

/// <summary>Uma resposta candidata a servir de condição de outra pergunta —
/// extraída tanto das opções de verdade de <see cref="OpcaoBlocoViewModel"/>
/// (múltipla escolha, tipo de obra) quanto dos tipos marcados em
/// <see cref="TipoIncluidoViewModel"/> (quando a pergunta é "selecionar tipo
/// de projeto"). É um record — compara por valor (Id), não por referência —
/// de propósito: a lista de opções de uma pergunta é recalculada toda vez
/// que qualquer coisa no formulário é salva, e um ComboBox preso a um Id que
/// só existe numa referência que muda de objeto a cada recálculo perde a
/// seleção no meio do clique. Com igualdade por valor, a mesma opção lógica
/// continua "igual" mesmo vindo de uma lista recém-criada.</summary>
public sealed record OpcaoCondicaoInfo(string Id, string Rotulo);

/// <summary>Uma opção dentro de um bloco de múltipla escolha — com ou sem
/// multiplicador de preço, com ou sem imagem, dependendo do tipo do bloco
/// dono (ver <see cref="BlocoFormularioViewModel"/>).</summary>
public partial class OpcaoBlocoViewModel : ViewModelBase
{
    private readonly OpcaoBloco _opcao;
    private readonly Action _aoMudar;
    private readonly Action<OpcaoBlocoViewModel> _aoExcluir;
    private readonly Action<OpcaoBlocoViewModel> _aoSelecionarNaPrevia;
    private readonly Sessao? _sessao;
    private bool _silencioso = true;

    public string Id => _opcao.Id;

    [ObservableProperty] public partial string Rotulo { get; set; } = "";
    [ObservableProperty] public partial string MultiplicadorTexto { get; set; } = "";

    /// <summary>Caminho do arquivo de imagem no computador de quem está
    /// montando o formulário — nunca é copiado pra dentro do app (só o
    /// caminho é gravado); a tela lê o arquivo direto dali pra mostrar a
    /// miniatura, e é isto que vai anexado quando o formulário for enviado.
    /// Escolhido por um botão de procurar arquivo, não digitado à mão.</summary>
    [ObservableProperty] public partial string Imagem { get; set; } = "";

    /// <summary>Não é gravado — só diz à tela se estes dois campos fazem
    /// sentido para o tipo de bloco atual. Quem mantém isto certo é o
    /// <see cref="BlocoFormularioViewModel"/> dono, toda vez que o tipo do
    /// bloco muda.</summary>
    [ObservableProperty] public partial bool MostrarMultiplicador { get; set; }
    [ObservableProperty] public partial bool MostrarImagem { get; set; }

    /// <summary>Idem — só aparece quando o bloco dono tem
    /// <see cref="BlocoFormulario.GeraFlag"/> ligado.</summary>
    [ObservableProperty] public partial bool MostrarTemperatura { get; set; }

    public IReadOnlyList<NivelTemperatura> NiveisDeTemperatura => TemperaturaLead.Niveis;

    /// <summary>Nulo = nenhuma temperatura escolhida ainda — a opção não
    /// entra na média de ninguém até o administrador decidir uma.</summary>
    [ObservableProperty] public partial int? TemperaturaValor { get; set; }

    /// <summary>O mesmo que <see cref="TemperaturaValor"/>, só que como o
    /// objeto que o ComboBox entende (SelectedItem) — mesmo padrão de
    /// <see cref="BlocoFormularioViewModel.TipoSelecionado"/> pra um enum.</summary>
    public NivelTemperatura? NivelSelecionado
    {
        get => TemperaturaLead.Niveis.FirstOrDefault(n => n.Valor == TemperaturaValor);
        set => TemperaturaValor = value?.Valor;
    }

    /// <summary>Cor do texto da prévia, empurrada pelo bloco dono (que por
    /// sua vez recebe do formulário) — não é gravado.</summary>
    [ObservableProperty] public partial string CorTexto { get; set; } = "#000000";

    partial void OnCorTextoChanged(string value) => OnPropertyChanged(nameof(CorBordaSelecao));

    /// <summary>Cor de fundo do formulário, empurrada pelo bloco dono — usada
    /// pro fundo do bloco quadrado (caixa de seleção com imagem), pra ele
    /// acompanhar o tema do formulário e não o tema do próprio app.</summary>
    [ObservableProperty] public partial string CorFundo { get; set; } = "#FFFFFF";

    /// <summary>Cor de destaque do formulário, empurrada pelo bloco dono —
    /// é com ela que a opção marcada na prévia se destaca (marcador
    /// preenchido, borda do bloco quadrado), em vez de uma cor fixa do app.</summary>
    [ObservableProperty] public partial string CorPrimaria { get; set; } = "#000000";

    /// <summary>Se esta é a opção marcada na resposta simulada da prévia —
    /// não é gravado, só serve pra testar o formulário e a condição. Em
    /// tipo de obra/caixa de seleção (rádio por trás) marcar uma desmarca as
    /// outras (o dono, <see cref="BlocoFormularioViewModel"/>, garante isso
    /// via <see cref="SincronizarSelecaoPrevia"/>); em caixa de seleção
    /// múltipla cada opção marca/desmarca por conta própria.</summary>
    [ObservableProperty] public partial bool SelecionadaNaPrevia { get; set; }

    partial void OnSelecionadaNaPreviaChanged(bool value)
    {
        OnPropertyChanged(nameof(CorMarcador));
        OnPropertyChanged(nameof(CorBordaSelecao));
        if (_silencioso) return;
        _aoSelecionarNaPrevia(this);
    }

    partial void OnCorPrimariaChanged(string value)
    {
        OnPropertyChanged(nameof(CorMarcador));
        OnPropertyChanged(nameof(CorBordaSelecao));
    }

    /// <summary>Fundo do quadradinho de marcação da caixa de seleção (sem
    /// imagem) — preenchido com a cor de destaque quando marcado,
    /// transparente quando não.</summary>
    public string CorMarcador => SelecionadaNaPrevia ? CorPrimaria : "#00000000";

    /// <summary>Borda do bloco quadrado (caixa de seleção com imagem) e do
    /// quadradinho de marcação — cor de destaque quando marcado, cor de
    /// texto do tema (mais discreta) quando não.</summary>
    public string CorBordaSelecao => SelecionadaNaPrevia ? CorPrimaria : CorTexto;

    /// <summary>Chamado pelo bloco dono pra refletir a resposta simulada
    /// atual sem disparar de volta <see cref="OnSelecionadaNaPreviaChanged"/>
    /// (que geraria um vaivém sem necessidade).</summary>
    internal void SincronizarSelecaoPrevia(bool selecionada)
    {
        var eraSilencioso = _silencioso;
        _silencioso = true;
        SelecionadaNaPrevia = selecionada;
        _silencioso = eraSilencioso;
    }

    public OpcaoBlocoViewModel(OpcaoBloco opcao, Action aoMudar, Action<OpcaoBlocoViewModel> aoExcluir,
        Action<OpcaoBlocoViewModel> aoSelecionarNaPrevia, bool mostrarMultiplicador = false, bool mostrarImagem = false,
        bool mostrarTemperatura = false, Sessao? sessao = null)
    {
        _opcao = opcao;
        _aoMudar = aoMudar;
        _aoExcluir = aoExcluir;
        _aoSelecionarNaPrevia = aoSelecionarNaPrevia;
        _sessao = sessao;

        Rotulo = opcao.Rotulo;
        MultiplicadorTexto = Numeros.ComVirgula(opcao.Multiplicador, 2);
        Imagem = opcao.Imagem;
        MostrarMultiplicador = mostrarMultiplicador;
        MostrarImagem = mostrarImagem;
        MostrarTemperatura = mostrarTemperatura;
        TemperaturaValor = opcao.TemperaturaValor;

        _silencioso = false;
    }

    /// <summary>
    /// Máximo aceito para uma imagem de opção — o mesmo limite configurado
    /// no bucket do Supabase Storage (<c>servidor/19_briefing_imagens_storage.sql</c>).
    /// Checado aqui também para não fazer a pessoa esperar um envio que o
    /// servidor ia recusar de qualquer jeito.
    /// </summary>
    public const long TamanhoMaximoImagemBytes = 5 * 1024 * 1024;

    /// <summary>
    /// Envia os bytes de uma imagem já escolhida (e, se preciso, já
    /// recortada) para o Storage do Supabase, e grava a URL pública
    /// devolvida em <see cref="Imagem"/> — um caminho de arquivo local não
    /// significa nada para o navegador de um cliente final em outro
    /// computador. Devolve falso, sem gravar nada, quando não há sessão
    /// (pré-visualizador do editor, ou aplicativo sem conexão) — quem chama
    /// decide o que fazer com isso.
    /// </summary>
    public async Task<bool> EnviarImagemAsync(byte[] conteudo, string extensao, string tipoConteudo,
        CancellationToken ct = default)
    {
        if (_sessao?.EmpresaId is not { } empresa) return false;

        // Sem ":N" de propósito: a política do Storage compara o primeiro
        // pedaço do caminho com empresa_do_usuario()::text, e um uuid do
        // Postgres em texto vem com hífen (minúsculo) — o formato padrão do
        // Guid.ToString(), não o compacto.
        var caminho = $"{empresa}/{_opcao.Id}.{extensao}";
        var url = await _sessao.EnviarArquivoAsync("briefing-imagens", caminho, conteudo, tipoConteudo, ct);
        Verao.App.Conversores.CaminhoParaImagem.Invalidar(url);
        Imagem = url;
        ConfirmarImagem();
        return true;
    }

    public void ConfirmarRotulo()
    {
        Rotulo = Rotulo.Trim();
        Gravar();
    }

    public void ConfirmarMultiplicador()
    {
        var v = Numeros.Ler(MultiplicadorTexto, _opcao.Multiplicador);
        MultiplicadorTexto = Numeros.ComVirgula(v, 2);
        Gravar();
    }

    public void ConfirmarImagem() => Gravar();

    partial void OnTemperaturaValorChanged(int? value)
    {
        OnPropertyChanged(nameof(NivelSelecionado));
        if (_silencioso) return;
        Gravar();
    }

    [RelayCommand]
    private void Excluir() => _aoExcluir(this);

    private void Gravar()
    {
        if (_silencioso) return;
        _opcao.Rotulo = Rotulo;
        _opcao.Multiplicador = Numeros.Ler(MultiplicadorTexto, _opcao.Multiplicador);
        _opcao.Imagem = Imagem;
        _opcao.TemperaturaValor = TemperaturaValor;
        _aoMudar();
    }
}

/// <summary>Um tipo de projeto do catálogo, com a marca de "entra neste
/// bloco de seleção" — só existe dentro de um bloco "Selecionar tipo de
/// projeto".</summary>
public partial class TipoIncluidoViewModel : ViewModelBase
{
    private readonly Action<TipoIncluidoViewModel> _aoMudar;
    private bool _silencioso = true;

    public Guid TipoId { get; }
    public string Nome { get; }

    /// <summary>Só pra virar <see cref="OpcaoCondicaoInfo"/> — quando este
    /// tipo está marcado aqui, ele é uma resposta possível do bloco
    /// "selecionar tipo de projeto", e pode virar condição de outra pergunta.</summary>
    public string Id => TipoId.ToString();
    public string Rotulo => Nome;

    [ObservableProperty] public partial bool Incluido { get; set; }

    public TipoIncluidoViewModel(Guid tipoId, string nome, bool incluido, Action<TipoIncluidoViewModel> aoMudar)
    {
        TipoId = tipoId;
        Nome = nome;
        _aoMudar = aoMudar;
        Incluido = incluido;
        _silencioso = false;
    }

    partial void OnIncluidoChanged(bool value)
    {
        if (_silencioso) return;
        _aoMudar(this);
    }
}

/// <summary>Um tipo de bloco disponível no seletor — o valor gravado e o
/// rótulo mostrado, para o ComboBox não exibir o nome cru do enum.</summary>
public sealed record OpcaoTipoBloco(TipoBloco Valor, string Rotulo);

public static class TiposDeBloco
{
    public static readonly IReadOnlyList<OpcaoTipoBloco> Todos =
    [
        new(TipoBloco.SelecionarTipoDeProjeto, "Selecionar tipo de projeto"),
        new(TipoBloco.TipoDeObra, "Tipo de obra (com multiplicador de preço)"),
        new(TipoBloco.TamanhoDoProjeto, "Tamanho do projeto"),
        new(TipoBloco.RespostaCurta, "Resposta curta"),
        new(TipoBloco.RespostaLonga, "Resposta longa"),
        new(TipoBloco.MultiplaEscolha, "Caixa de seleção"),
        new(TipoBloco.MultiplaEscolhaComImagem, "Caixa de seleção com imagem"),
        new(TipoBloco.CaixaSelecaoMultipla, "Caixa de seleção múltipla"),
        new(TipoBloco.CaixaSelecaoMultiplaComImagem, "Caixa de seleção múltipla com imagem"),
        new(TipoBloco.ListaSuspensa, "Lista suspensa"),
        new(TipoBloco.UploadDeArquivo, "Upload de arquivo"),
    ];
}

/// <summary>Uma pergunta ou bloco do formulário público, na ordem em que
/// aparece para o cliente final. O que aparece de campo extra (opções,
/// multiplicador, imagem, tipos incluídos) depende de <see cref="Tipo"/>.</summary>
public partial class BlocoFormularioViewModel : ViewModelBase
{
    private readonly BlocoFormulario _bloco;
    private readonly Action _aoMudar;
    private readonly Action<BlocoFormularioViewModel> _aoExcluir;
    private readonly Action<BlocoFormularioViewModel, int> _aoMover;
    private readonly Sessao? _sessao;
    private bool _silencioso = true;

    public string Id => _bloco.Id;

    /// <summary>Usado só pelo dono (<see cref="FormularioPrecificacaoViewModel"/>)
    /// para regravar a lista na ordem certa depois de mover um item.</summary>
    public BlocoFormulario Modelo => _bloco;

    [ObservableProperty] public partial string Rotulo { get; set; } = "";

    /// <summary>Se a resposta é obrigatória — grava e mostra um indicador
    /// junto do rótulo na prévia (ver <see cref="RotuloPrevia"/>).</summary>
    [ObservableProperty] public partial bool Obrigatorio { get; set; }

    partial void OnRotuloChanged(string value) => OnPropertyChanged(nameof(RotuloPrevia));
    partial void OnObrigatorioChanged(bool value)
    {
        OnPropertyChanged(nameof(RotuloPrevia));
        if (_silencioso) return;
        Gravar();
    }

    /// <summary>
    /// Liga a temperatura desta pergunta — cada resposta marcada
    /// (<see cref="OpcaoBlocoViewModel.TemperaturaValor"/>) passa a contar na
    /// média que decide a temperatura do lead no Acompanhamento. Só existe
    /// quando <see cref="MostraOpcoes"/> — dados do cliente, tipo de
    /// projeto, tamanho do projeto e upload de arquivo não têm uma resposta
    /// marcável fixa para amarrar a uma temperatura.
    /// </summary>
    [ObservableProperty] public partial bool GeraFlag { get; set; }

    partial void OnGeraFlagChanged(bool value)
    {
        foreach (var o in Opcoes)
            o.MostrarTemperatura = value;

        if (_silencioso) return;
        Gravar();
    }

    public bool MostraFlag => MostraOpcoes;

    /// <summary>Nome da subpasta que a pasta do projeto ganha para os
    /// arquivos desta pergunta — ver <see cref="BlocoFormulario.SubpastaUpload"/>.</summary>
    [ObservableProperty] public partial string SubpastaUpload { get; set; } = "";

    partial void OnSubpastaUploadChanged(string value)
    {
        if (_silencioso) return;
        Gravar();
    }

    /// <summary>O rótulo como aparece na prévia — com um "*" quando a
    /// resposta é obrigatória, só pra não montar isso repetido no XAML.</summary>
    public string RotuloPrevia => Obrigatorio ? $"{Rotulo} *" : Rotulo;

    /// <summary>Só de exibição na prévia — não é gravado, é o dono
    /// (<see cref="FormularioPrecificacaoViewModel"/>) quem empurra a cor do
    /// tema pra cá toda vez que ela muda, porque a pergunta em si não tem
    /// acesso direto ao formulário que a contém.</summary>
    [ObservableProperty] public partial string CorTexto { get; set; } = "#000000";

    partial void OnCorTextoChanged(string value)
    {
        // Repassa pras opções também — o texto delas na prévia (caixa de
        // seleção, tipo de obra) precisa da mesma cor do tema, e cada opção
        // não tem acesso direto ao formulário pra pegar sozinha.
        foreach (var o in Opcoes)
            o.CorTexto = value;
    }

    /// <summary>Idem <see cref="CorTexto"/>, mas a cor de fundo do formulário
    /// — usada pra escurecer de leve o fundo dos campos de texto da prévia
    /// (ver <see cref="Verao.App.Conversores.CorFundoEscurecida"/>) e pro
    /// fundo dos blocos quadrados de "caixa de seleção com imagem", que tem
    /// que seguir o tema do formulário, não o tema do próprio app.</summary>
    [ObservableProperty] public partial string CorFundo { get; set; } = "#FFFFFF";

    /// <summary>Cor de destaque do formulário — empurrada pras opções, pra
    /// marcar a escolhida na prévia com a mesma cor de destaque configurada
    /// em Tema visual, em vez de uma cor fixa do app.</summary>
    [ObservableProperty] public partial string CorPrimaria { get; set; } = "#000000";

    partial void OnCorPrimariaChanged(string value)
    {
        foreach (var o in Opcoes)
            o.CorPrimaria = value;
    }

    /// <summary>Em pixels — o raio dos cantos do tema do formulário, pros
    /// campos de texto da prévia acompanharem a configuração de Tema visual
    /// em vez de ficarem com um arredondado fixo.</summary>
    [ObservableProperty] public partial int Raio { get; set; }

    partial void OnRaioChanged(int value)
    {
        foreach (var a in AmbientesPrevia)
            a.Raio = value;
    }

    public IReadOnlyList<OpcaoTipoBloco> TiposDisponiveis => TiposDeBloco.Todos;

    /// <summary>Só de leitura — quem muda o tipo é <see cref="TipoSelecionado"/>,
    /// porque o ComboBox da tela escolhe pelo item da lista, não pelo enum
    /// cru (mesmo padrão do combo de template em ProjetosView.axaml).</summary>
    public TipoBloco Tipo => _bloco.Tipo;

    public OpcaoTipoBloco TipoSelecionado
    {
        get => TiposDeBloco.Todos.First(o => o.Valor == _bloco.Tipo);
        set
        {
            if (_bloco.Tipo == value.Valor) return;
            _bloco.Tipo = value.Valor;

            if (value.Valor == TipoBloco.TipoDeObra && Opcoes.Count == 0)
            {
                AdicionarOpcaoInterna(new OpcaoBloco { Rotulo = "Construção nova", Multiplicador = 1 });
                AdicionarOpcaoInterna(new OpcaoBloco { Rotulo = "Reforma", Multiplicador = 0.6 });
            }
            else if (value.Valor is TipoBloco.MultiplaEscolha or TipoBloco.MultiplaEscolhaComImagem or TipoBloco.ListaSuspensa
                     or TipoBloco.CaixaSelecaoMultipla or TipoBloco.CaixaSelecaoMultiplaComImagem && Opcoes.Count == 0)
            {
                AdicionarOpcaoInterna(new OpcaoBloco { Rotulo = "Opção 1" });
            }

            // Um tipo sem opções de verdade não tem como manter uma
            // temperatura ligada — some da tela, e some do dado também,
            // pra não sobrar uma flag escondida sem forma de desligar.
            if (!MostraOpcoes && GeraFlag) GeraFlag = false;

            AtualizarVisibilidadeDasOpcoes();
            RecalcularOpcoesParaCondicao();

            OnPropertyChanged();
            OnPropertyChanged(nameof(Tipo));
            OnPropertyChanged(nameof(MostraOpcoes));
            OnPropertyChanged(nameof(MostraFlag));
            OnPropertyChanged(nameof(MostraMultiplicador));
            OnPropertyChanged(nameof(MostraImagem));
            OnPropertyChanged(nameof(MostraTiposIncluidos));
            OnPropertyChanged(nameof(OpcoesParaCondicao));
            OnPropertyChanged(nameof(PodeCondicionar));
            OnPropertyChanged(nameof(RespostaPreviaSelecionadaIndice));
            OnPropertyChanged(nameof(EhListaSuspensa));
            OnPropertyChanged(nameof(EhEscolhaCheckbox));
            OnPropertyChanged(nameof(EhEscolhaCheckboxImagem));
            OnPropertyChanged(nameof(EhMultiplaResposta));
            OnPropertyChanged(nameof(EhTextoCurto));
            OnPropertyChanged(nameof(EhTextoLongo));
            OnPropertyChanged(nameof(EhArquivo));
            OnPropertyChanged(nameof(EhTamanhoDoProjeto));
            Gravar();
        }
    }

    /// <summary>As opções já existentes não sabem sozinhas que o tipo do
    /// bloco mudou — quem avisa é aqui.</summary>
    private void AtualizarVisibilidadeDasOpcoes()
    {
        foreach (var o in Opcoes)
        {
            o.MostrarMultiplicador = MostraMultiplicador;
            o.MostrarImagem = MostraImagem;
            o.MostrarTemperatura = GeraFlag;
        }
    }

    public bool MostraOpcoes => Tipo is TipoBloco.TipoDeObra or TipoBloco.MultiplaEscolha or TipoBloco.MultiplaEscolhaComImagem
        or TipoBloco.ListaSuspensa or TipoBloco.CaixaSelecaoMultipla or TipoBloco.CaixaSelecaoMultiplaComImagem;

    /// <summary>Lista suspensa de verdade — "Selecionar tipo de projeto"
    /// (que pode ter muitos tipos) e "Lista suspensa" propriamente dita.</summary>
    public bool EhListaSuspensa => Tipo is TipoBloco.SelecionarTipoDeProjeto or TipoBloco.ListaSuspensa;

    /// <summary>Tipo de obra, caixa de seleção e caixa de seleção múltipla
    /// (sem imagem) aparecem pro cliente final como uma lista vertical de
    /// caixas de seleção com o texto da opção escrito ao lado — a diferença
    /// entre elas é só se marcar uma desmarca as outras ou não, ver
    /// <see cref="EhMultiplaResposta"/>.</summary>
    public bool EhEscolhaCheckbox => Tipo is TipoBloco.TipoDeObra or TipoBloco.MultiplaEscolha or TipoBloco.CaixaSelecaoMultipla;

    /// <summary>Caixa de seleção (múltipla ou não) com imagem aparece como
    /// uma grade de blocos quadrados (imagem + legenda embaixo) — o próprio
    /// bloco é o "botão" que marca a opção, não uma caixinha separada.</summary>
    public bool EhEscolhaCheckboxImagem => Tipo is TipoBloco.MultiplaEscolhaComImagem or TipoBloco.CaixaSelecaoMultiplaComImagem;

    /// <summary>Se marcar uma opção não desmarca as outras — "caixa de
    /// seleção múltipla" de verdade, ao contrário das outras caixas de
    /// seleção (que por trás são rádio: só guardam uma resposta). Por não
    /// ter "uma resposta" única, não serve de condição de outra pergunta —
    /// ver <see cref="RecalcularOpcoesParaCondicao"/>.</summary>
    public bool EhMultiplaResposta => Tipo is TipoBloco.CaixaSelecaoMultipla or TipoBloco.CaixaSelecaoMultiplaComImagem;

    public bool EhTextoCurto => Tipo == TipoBloco.RespostaCurta;
    public bool EhTextoLongo => Tipo == TipoBloco.RespostaLonga;
    public bool EhArquivo => Tipo == TipoBloco.UploadDeArquivo;
    public bool EhTamanhoDoProjeto => Tipo == TipoBloco.TamanhoDoProjeto;

    /// <summary>As respostas possíveis desta pergunta, do jeito que o
    /// sistema de condição entende — as opções de verdade nos blocos de
    /// múltipla escolha e tipo de obra, ou os tipos de projeto marcados
    /// aqui quando a pergunta é "selecionar tipo de projeto". Uma lista
    /// gravada num campo (não recalculada a cada leitura): um ComboBox
    /// preso a um ItemsSource que muda de instância a cada acesso perde a
    /// seleção no meio do clique, então quem quer que isto mude de verdade
    /// chama <see cref="RecalcularOpcoesParaCondicao"/> explicitamente.</summary>
    public IReadOnlyList<OpcaoCondicaoInfo> OpcoesParaCondicao => _opcoesParaCondicaoCache;

    private List<OpcaoCondicaoInfo> _opcoesParaCondicaoCache = [];

    private void RecalcularOpcoesParaCondicao()
    {
        _opcoesParaCondicaoCache = Tipo == TipoBloco.SelecionarTipoDeProjeto
            ? [.. TiposIncluidos.Where(t => t.Incluido).Select(t => new OpcaoCondicaoInfo(t.Id, t.Rotulo))]
            : MostraOpcoes && !EhMultiplaResposta
                ? [.. Opcoes.Select(o => new OpcaoCondicaoInfo(o.Id, o.Rotulo))]
                : [];
    }

    /// <summary>Se esta pergunta tem alguma resposta marcável que sirva de
    /// condição pra outra — só essas entram na lista de candidatos de quem
    /// vem depois na lista.</summary>
    public bool PodeCondicionar => _opcoesParaCondicaoCache.Count > 0;

    public bool MostraMultiplicador => Tipo == TipoBloco.TipoDeObra;
    public bool MostraImagem => Tipo is TipoBloco.MultiplaEscolhaComImagem or TipoBloco.CaixaSelecaoMultiplaComImagem;
    public bool MostraTiposIncluidos => Tipo == TipoBloco.SelecionarTipoDeProjeto;

    public ObservableCollection<OpcaoBlocoViewModel> Opcoes { get; } = [];
    public ObservableCollection<TipoIncluidoViewModel> TiposIncluidos { get; } = [];

    // ------------------------------------------------------------ condição de aparecimento

    private readonly string? _condicaoBlocoIdPersistida;
    private readonly string? _condicaoOpcaoIdPersistida;
    private bool _condicaoHidratada;
    private IReadOnlyList<BlocoFormularioViewModel> _candidatosCondicao = [];

    /// <summary>Blocos anteriores a este, com opções de verdade — os únicos
    /// que servem de condição, porque só eles têm uma "resposta marcada"
    /// que faz sentido testar. Quem mantém isto atualizado é o dono
    /// (<see cref="FormularioPrecificacaoViewModel"/>), toda vez que a
    /// lista de blocos muda.</summary>
    public IReadOnlyList<BlocoFormularioViewModel> BlocosCondicionaveis => _candidatosCondicao;

    /// <summary>Só aparece a opção de condicionar quando existe pelo menos
    /// um bloco anterior que sirva de condição.</summary>
    public bool PodeTerCondicao => _candidatosCondicao.Count > 0;

    [ObservableProperty] public partial bool Condicional { get; set; }
    [ObservableProperty] public partial BlocoFormularioViewModel? BlocoCondicaoSelecionado { get; set; }
    [ObservableProperty] public partial OpcaoCondicaoInfo? OpcaoCondicaoSelecionada { get; set; }

    public IReadOnlyList<OpcaoCondicaoInfo> OpcoesDoBlocoCondicao => BlocoCondicaoSelecionado?.OpcoesParaCondicao ?? [];

    /// <summary>O mesmo que <see cref="OpcaoCondicaoSelecionada"/>, só que como
    /// posição na lista — o ComboBox usa isto (SelectedIndex), não o objeto
    /// direto (SelectedItem): um índice é só um número, não tem "identidade"
    /// pra comparar errado, e evita de vez qualquer capricho do controle em
    /// casar um objeto reconstruído com o que estava selecionado antes.</summary>
    public int OpcaoCondicaoSelecionadaIndice
    {
        get
        {
            if (OpcaoCondicaoSelecionada is null) return -1;
            var opcoes = OpcoesDoBlocoCondicao;
            for (var i = 0; i < opcoes.Count; i++)
                if (opcoes[i].Id == OpcaoCondicaoSelecionada.Id) return i;
            return -1;
        }
        set
        {
            var opcoes = OpcoesDoBlocoCondicao;
            OpcaoCondicaoSelecionada = value >= 0 && value < opcoes.Count ? opcoes[value] : null;
        }
    }

    /// <summary>A frase que a prévia mostra embaixo do bloco condicional —
    /// só existe pra não precisar montar texto com "Run" dentro do XAML.</summary>
    public string TextoCondicao =>
        Condicional && BlocoCondicaoSelecionado is not null && OpcaoCondicaoSelecionada is not null
            ? $"aparece só se “{BlocoCondicaoSelecionado.Rotulo}” = “{OpcaoCondicaoSelecionada.Rotulo}”"
            : "";

    /// <summary>Se esta pergunta aparece na prévia agora, dado o que foi
    /// respondido (na própria prévia) na pergunta usada como condição — sem
    /// condição, é sempre visível.</summary>
    public bool VisivelNaPrevia =>
        !Condicional || BlocoCondicaoSelecionado is null || OpcaoCondicaoSelecionada is null
            || BlocoCondicaoSelecionado.RespostaPreviaSelecionada?.Id == OpcaoCondicaoSelecionada.Id;

    partial void OnCondicionalChanged(bool value)
    {
        OnPropertyChanged(nameof(OpcoesDoBlocoCondicao));
        OnPropertyChanged(nameof(TextoCondicao));
        OnPropertyChanged(nameof(VisivelNaPrevia));
        if (_silencioso) return;

        if (!value)
        {
            BlocoCondicaoSelecionado = null;   // dispara OnBlocoCondicaoSelecionadoChanged, que já grava
            return;
        }

        if (BlocoCondicaoSelecionado is null)
            BlocoCondicaoSelecionado = BlocosCondicionaveis.FirstOrDefault();
        else
            GravarCondicao();
    }

    partial void OnBlocoCondicaoSelecionadoChanged(BlocoFormularioViewModel? value)
    {
        OnPropertyChanged(nameof(OpcoesDoBlocoCondicao));
        OnPropertyChanged(nameof(OpcaoCondicaoSelecionadaIndice));
        OnPropertyChanged(nameof(TextoCondicao));
        OnPropertyChanged(nameof(VisivelNaPrevia));
        if (_silencioso) return;

        OpcaoCondicaoSelecionada = value?.OpcoesParaCondicao.FirstOrDefault();
        GravarCondicao();
    }

    partial void OnOpcaoCondicaoSelecionadaChanged(OpcaoCondicaoInfo? value)
    {
        OnPropertyChanged(nameof(OpcaoCondicaoSelecionadaIndice));
        OnPropertyChanged(nameof(TextoCondicao));
        OnPropertyChanged(nameof(VisivelNaPrevia));
        if (_silencioso) return;
        GravarCondicao();
    }

    // ------------------------------------------------------------ resposta simulada na prévia

    private readonly Action _aoRespostaPreviaMudar;

    /// <summary>A resposta escolhida na prévia (não é gravada, é só pra
    /// testar o formulário) — quando esta pergunta é usada como condição de
    /// outra, é ela quem decide se a dependente aparece.</summary>
    [ObservableProperty] public partial OpcaoCondicaoInfo? RespostaPreviaSelecionada { get; set; }

    /// <summary>Idem, para perguntas de resposta em texto — não serve de
    /// condição (não tem "opção" pra comparar), mas a prévia ainda deixa
    /// digitar, pra mostrar como fica.</summary>
    [ObservableProperty] public partial string RespostaPreviaTexto { get; set; } = "";

    /// <summary>Idem <see cref="OpcaoCondicaoSelecionadaIndice"/>, mas para o
    /// dropdown da prévia — é isto que o ComboBox usa (SelectedIndex), não o
    /// objeto direto.</summary>
    public int RespostaPreviaSelecionadaIndice
    {
        get
        {
            if (RespostaPreviaSelecionada is null) return -1;
            var opcoes = OpcoesParaCondicao;
            for (var i = 0; i < opcoes.Count; i++)
                if (opcoes[i].Id == RespostaPreviaSelecionada.Id) return i;
            return -1;
        }
        set
        {
            var opcoes = OpcoesParaCondicao;
            RespostaPreviaSelecionada = value >= 0 && value < opcoes.Count ? opcoes[value] : null;
        }
    }

    partial void OnRespostaPreviaSelecionadaChanged(OpcaoCondicaoInfo? value)
    {
        OnPropertyChanged(nameof(RespostaPreviaSelecionadaIndice));

        // Mantém as caixas de seleção da prévia (tipo de obra, múltipla
        // escolha) em sincronia com a resposta escolhida — só uma marcada
        // por vez, já que só existe uma resposta guardada aqui.
        foreach (var o in Opcoes)
            o.SincronizarSelecaoPrevia(value?.Id == o.Id);

        _aoRespostaPreviaMudar();
    }

    /// <summary>Chamado quando o cliente final marca/desmarca uma caixa de
    /// seleção na prévia — clicar na já marcada desmarca (sem resposta),
    /// clicar em outra troca a resposta (é rádio por trás, mesmo sendo
    /// caixa de seleção visualmente).</summary>
    private void OpcaoPreviaClicada(OpcaoBlocoViewModel opcao)
    {
        // Caixa de seleção múltipla: cada opção marca/desmarca sozinha, sem
        // "rádio" por trás — o TwoWay binding já mudou SelecionadaNaPrevia
        // antes deste método rodar, não precisa fazer mais nada aqui.
        if (EhMultiplaResposta) return;

        RespostaPreviaSelecionadaIndice = RespostaPreviaSelecionada?.Id == opcao.Id
            ? -1
            : OpcoesParaCondicao.ToList().FindIndex(o => o.Id == opcao.Id);
    }

    /// <summary>Arquivos escolhidos na prévia do bloco "upload de arquivo" —
    /// só os caminhos no computador de quem está testando o formulário, não
    /// é gravado em lugar nenhum. Quando o formulário público de verdade
    /// existir, é daqui que os arquivos anexados ao envio virão; pra onde
    /// eles são enviados de fato ainda depende do módulo de arquivos.</summary>
    public ObservableCollection<string> ArquivosPreviaSelecionados { get; } = [];

    /// <summary>Chamado pelo dono quando a resposta simulada de qualquer
    /// pergunta muda — é assim que uma pergunta condicionada a esta sabe que
    /// precisa reavaliar se aparece ou não.</summary>
    internal void NotificarPreviaMudou() => OnPropertyChanged(nameof(VisivelNaPrevia));

    // ------------------------------------------------------------ tamanho do projeto na prévia

    /// <summary>Só existe quando <see cref="Tipo"/> é "Tamanho do projeto" —
    /// o tipo de projeto escolhido (de verdade ou simulado na prévia) em
    /// algum bloco "Selecionar tipo de projeto" anterior. É o dono
    /// (<see cref="FormularioPrecificacaoViewModel"/>) quem calcula e empurra
    /// isto pra cá, porque esta pergunta não enxerga as outras sozinha — ver
    /// <see cref="FormularioPrecificacaoViewModel.AtualizarTipoProjetoNaPrevia"/>.</summary>
    [ObservableProperty] public partial TipoProjeto? TipoProjetoPrevia { get; set; }

    /// <summary>Como o tipo de projeto escolhido chega à área — decide qual
    /// campo a prévia mostra para "tamanho do projeto". Nulo enquanto
    /// nenhum tipo foi escolhido ainda.</summary>
    public EstrategiaPrecificacao? EstrategiaPrevia => TipoProjetoPrevia?.Estrategia;

    public bool MostraAreaDiretaPrevia => EstrategiaPrevia == EstrategiaPrecificacao.AreaDireta;
    public bool MostraSliderPrevia => EstrategiaPrevia == EstrategiaPrecificacao.Slider;
    public bool MostraAmbientesPrevia => EstrategiaPrevia == EstrategiaPrecificacao.ComposicaoDeAmbientes;

    /// <summary>Nenhum tipo de projeto foi escolhido ainda (de verdade ou
    /// simulado) — a prévia mostra um aviso em vez do campo.</summary>
    public bool SemTipoProjetoNaPrevia => TipoProjetoPrevia is null;

    /// <summary>Valor do slider de área, quando a estratégia é "slider" —
    /// não é gravado, é só pra testar o formulário na prévia.</summary>
    [ObservableProperty] public partial double RespostaPreviaSlider { get; set; } = 60;

    /// <summary>O catálogo de ambientes do tipo escolhido, só pra a
    /// estratégia "composição de ambientes" — não é gravado, é sempre
    /// reconstruído do zero quando o tipo escolhido muda.</summary>
    public ObservableCollection<AmbientePreviaViewModel> AmbientesPrevia { get; } = [];

    partial void OnTipoProjetoPreviaChanged(TipoProjeto? value)
    {
        OnPropertyChanged(nameof(EstrategiaPrevia));
        OnPropertyChanged(nameof(MostraAreaDiretaPrevia));
        OnPropertyChanged(nameof(MostraSliderPrevia));
        OnPropertyChanged(nameof(MostraAmbientesPrevia));
        OnPropertyChanged(nameof(SemTipoProjetoNaPrevia));

        AmbientesPrevia.Clear();
        if (value is not null)
            foreach (var a in value.Ambientes)
                AmbientesPrevia.Add(new AmbientePreviaViewModel(a.Nome, a.AreaMedia) { CorFundo = CorFundo, Raio = Raio });
    }

    partial void OnCorFundoChanged(string value)
    {
        foreach (var a in AmbientesPrevia)
            a.CorFundo = value;

        // Repassa pras opções também — o fundo do bloco quadrado (caixa de
        // seleção com imagem) precisa acompanhar o tema do formulário.
        foreach (var o in Opcoes)
            o.CorFundo = value;
    }

    private void GravarCondicao()
    {
        _bloco.CondicaoBlocoId = Condicional ? BlocoCondicaoSelecionado?.Id : null;
        _bloco.CondicaoOpcaoId = Condicional ? OpcaoCondicaoSelecionada?.Id : null;
        Gravar();
    }

    /// <summary>Chamado pelo dono toda vez que a lista de blocos muda (um
    /// bloco criado, excluído ou movido) — recalcula quem pode servir de
    /// condição para este, e corrige sozinho se o bloco ou a opção
    /// escolhidos antes deixaram de existir. Na primeira chamada, também
    /// resolve a condição salva (gravada só como Id) nos objetos de
    /// verdade, já que os blocos irmãos só existem depois que todos foram
    /// construídos.</summary>
    internal void AtualizarCandidatosCondicao(IReadOnlyList<BlocoFormularioViewModel> candidatos)
    {

        // A CAUSA DO LOOP INFINITO: isto rodava incondicionalmente, mesmo
        // quando a lista de candidatos era exatamente a mesma de antes (o
        // caso comum — Salvar() roda a CADA edição em QUALQUER bloco do
        // formulário, não só quando algo muda de verdade pra este bloco em
        // particular). Notificar BlocosCondicionaveis troca o ItemsSource do
        // ComboBox "se" toda vez, e o Avalonia, ao trocar o ItemsSource de um
        // ComboBox com seleção, limpa e tenta re-resolver a seleção — o que
        // dispara SelectedItem = null e depois SelectedItem = valor de novo,
        // e como isso passa pelo binding TwoWay como se fosse o usuário
        // escolhendo de novo, chama GravarCondicao → Salvar → (agendado pro
        // próximo ciclo da UI) RevalidarCondicoes → notifica de novo → looping
        // sem parar (era isso que enchia o diag-condicao.log e travava a
        // interação: a UI ficava ocupada demais reagindo a si mesma pra
        // processar o próximo clique de verdade). Só notificar quando o
        // conjunto de candidatos realmente mudou resolve na raiz.
        var candidatosMudaram = !candidatos.SequenceEqual(_candidatosCondicao);
        _candidatosCondicao = candidatos;
        if (candidatosMudaram)
        {
            OnPropertyChanged(nameof(BlocosCondicionaveis));
            OnPropertyChanged(nameof(PodeTerCondicao));
        }

        // Nota: NÃO notifica OpcoesDoBlocoCondicao aqui — este método roda a
        // cada Salvar() de QUALQUER bloco do formulário (ver RevalidarCondicoes),
        // inclusive o próprio bloco sendo editado. Recriar o ItemsSource do
        // combo "= opção" no meio da própria seleção do usuário cancelava a
        // escolha antes de ela ser confirmada. Quem já avisa dessa mudança
        // quando ela de fato importa é OnBlocoCondicaoSelecionadoChanged, logo
        // abaixo, disparado só quando o bloco-condição muda de verdade.
        var eraSilencioso = _silencioso;
        _silencioso = true;
        try
        {
            if (!_condicaoHidratada)
            {
                _condicaoHidratada = true;
                BlocoCondicaoSelecionado = candidatos.FirstOrDefault(b => b.Id == _condicaoBlocoIdPersistida);
                OpcaoCondicaoSelecionada = BlocoCondicaoSelecionado?.OpcoesParaCondicao
                    .FirstOrDefault(o => o.Id == _condicaoOpcaoIdPersistida);
                Condicional = BlocoCondicaoSelecionado is not null;
                return;
            }

            // Comparação por Id, não por referência — cada bloco guarda sua
            // própria lista de opções num campo (ver RecalcularOpcoesParaCondicao),
            // então o objeto de agora pode não ser fisicamente o mesmo que o
            // guardado aqui antes, mesmo representando a mesma opção de sempre.
            if (BlocoCondicaoSelecionado is not null && !candidatos.Any(b => b.Id == BlocoCondicaoSelecionado.Id))
            {
                BlocoCondicaoSelecionado = null;
                Condicional = false;
                return;
            }

            if (BlocoCondicaoSelecionado is not null && OpcaoCondicaoSelecionada is not null
                && !BlocoCondicaoSelecionado.OpcoesParaCondicao.Any(o => o.Id == OpcaoCondicaoSelecionada.Id))
            {
                OpcaoCondicaoSelecionada = BlocoCondicaoSelecionado.OpcoesParaCondicao.FirstOrDefault();
            }
        }
        finally { _silencioso = eraSilencioso; }
    }

    public BlocoFormularioViewModel(BlocoFormulario bloco, IReadOnlyList<TipoProjeto> catalogo, Action aoMudar,
        Action<BlocoFormularioViewModel> aoExcluir, Action<BlocoFormularioViewModel, int> aoMover,
        Action aoRespostaPreviaMudar, Sessao? sessao = null)
    {
        _bloco = bloco;
        _aoMudar = aoMudar;
        _aoExcluir = aoExcluir;
        _aoMover = aoMover;
        _aoRespostaPreviaMudar = aoRespostaPreviaMudar;
        _sessao = sessao;

        Rotulo = bloco.Rotulo;
        Obrigatorio = bloco.Obrigatorio;
        GeraFlag = bloco.GeraFlag;
        SubpastaUpload = bloco.SubpastaUpload;
        _condicaoBlocoIdPersistida = bloco.CondicaoBlocoId;
        _condicaoOpcaoIdPersistida = bloco.CondicaoOpcaoId;

        foreach (var o in bloco.Opcoes)
            Opcoes.Add(new OpcaoBlocoViewModel(o, Gravar, RemoverOpcao, OpcaoPreviaClicada,
                MostraMultiplicador, MostraImagem, GeraFlag, _sessao)
                { CorTexto = CorTexto, CorFundo = CorFundo, CorPrimaria = CorPrimaria });

        // Lista vazia em IncluirTipoIds quer dizer "todos entram" — é assim
        // que um bloco novo, ou um criado antes de existir catálogo, começa
        // com tudo marcado em vez de tudo desmarcado.
        var todosIncluidos = bloco.IncluirTipoIds.Count == 0;
        foreach (var t in catalogo)
            TiposIncluidos.Add(new TipoIncluidoViewModel(t.Id, t.Nome,
                todosIncluidos || bloco.IncluirTipoIds.Contains(t.Id), MudarInclusao));

        RecalcularOpcoesParaCondicao();

        _silencioso = false;
    }

    public void ConfirmarRotulo()
    {
        Rotulo = Rotulo.Trim();
        if (Rotulo.Length == 0) Rotulo = _bloco.Rotulo;
        Gravar();
    }

    [RelayCommand]
    private void NovaOpcao()
    {
        var opcao = Tipo == TipoBloco.TipoDeObra
            ? new OpcaoBloco { Rotulo = "Opção", Multiplicador = 1 }
            : new OpcaoBloco { Rotulo = "Opção" };
        AdicionarOpcaoInterna(opcao);
        Gravar();
    }

    private void AdicionarOpcaoInterna(OpcaoBloco o)
    {
        _bloco.Opcoes.Add(o);
        Opcoes.Add(new OpcaoBlocoViewModel(o, Gravar, RemoverOpcao, OpcaoPreviaClicada,
            MostraMultiplicador, MostraImagem, GeraFlag, _sessao)
            { CorTexto = CorTexto, CorFundo = CorFundo, CorPrimaria = CorPrimaria });
        NotificarOpcoesParaCondicaoMudou();
    }

    private void RemoverOpcao(OpcaoBlocoViewModel linha)
    {
        _bloco.Opcoes.RemoveAll(o => o.Id == linha.Id);
        Opcoes.Remove(linha);
        NotificarOpcoesParaCondicaoMudou();
        Gravar();
    }

    private void MudarInclusao(TipoIncluidoViewModel _)
    {
        // Todo mundo marcado grava como lista vazia — é o mesmo "todos" que
        // um bloco novo já nasce tendo, e um tipo criado depois entra sozinho.
        var todosMarcados = TiposIncluidos.All(t => t.Incluido);
        _bloco.IncluirTipoIds = todosMarcados
            ? []
            : [.. TiposIncluidos.Where(t => t.Incluido).Select(t => t.TipoId)];
        NotificarOpcoesParaCondicaoMudou();
        Gravar();
    }

    /// <summary>Chamado toda vez que as opções de verdade ou os tipos
    /// incluídos mudam — quem depende desta pergunta como condição precisa
    /// saber que as respostas possíveis mudaram.</summary>
    private void NotificarOpcoesParaCondicaoMudou()
    {
        RecalcularOpcoesParaCondicao();
        OnPropertyChanged(nameof(OpcoesParaCondicao));
        OnPropertyChanged(nameof(PodeCondicionar));
        OnPropertyChanged(nameof(RespostaPreviaSelecionadaIndice));
    }

    [RelayCommand]
    private void Excluir() => _aoExcluir(this);

    [RelayCommand]
    private void MoverCima() => _aoMover(this, -1);

    [RelayCommand]
    private void MoverBaixo() => _aoMover(this, 1);

    private void Gravar()
    {
        if (_silencioso) return;
        _bloco.Rotulo = Rotulo;
        _bloco.Obrigatorio = Obrigatorio;
        _bloco.GeraFlag = GeraFlag;
        _bloco.SubpastaUpload = SubpastaUpload;
        _aoMudar();
    }
}

/// <summary>Um editor de cor completo: sliders de vermelho/verde/azul, um
/// hexadecimal ainda editável à mão, e a roda de matiz/saturação do
/// <see cref="global::Avalonia.Controls.ColorView"/> por trás do botão
/// "editor completo" — três jeitos de chegar na mesma cor, todos gravando
/// no mesmo lugar. Guarda a cor como hexadecimal por dentro (mesmo formato
/// do banco).</summary>
public partial class CorEditavelViewModel : ViewModelBase
{
    private readonly Action<string> _aoMudar;
    private bool _silencioso = true;

    [ObservableProperty] public partial int R { get; set; }
    [ObservableProperty] public partial int G { get; set; }
    [ObservableProperty] public partial int B { get; set; }

    /// <summary>O que o TextBox de hexadecimal mostra enquanto a pessoa
    /// digita — só vira cor de verdade quando confirmado (<see cref="ConfirmarHexTexto"/>),
    /// mesmo padrão de qualquer outro campo de texto da tela.</summary>
    [ObservableProperty] public partial string HexTexto { get; set; } = "";

    public string Hex => $"#{R:X2}{G:X2}{B:X2}";

    /// <summary>A mesma cor, como <see cref="Color"/> — é o que o
    /// ColorView do editor completo lê e escreve.</summary>
    public Color Cor
    {
        get => Color.FromRgb((byte)R, (byte)G, (byte)B);
        set
        {
            // Os três canais mudam juntos aqui — silencia cada Mudou()
            // individual pra gravar uma vez só no final, em vez de três.
            var eraSilencioso = _silencioso;
            _silencioso = true;
            R = value.R;
            G = value.G;
            B = value.B;
            _silencioso = eraSilencioso;
            Mudou();
        }
    }

    public CorEditavelViewModel(string hexInicial, Action<string> aoMudar)
    {
        _aoMudar = aoMudar;
        DefinirDeFora(hexInicial);
        _silencioso = false;
    }

    /// <summary>Recarrega os canais a partir de um hexadecimal sem disparar
    /// gravação — usado quando o formulário inteiro é recarregado do banco
    /// (por exemplo depois do sincronismo trazer uma mudança de outra
    /// máquina).</summary>
    public void DefinirDeFora(string hex)
    {
        var eraSilencioso = _silencioso;
        _silencioso = true;
        var cor = Color.TryParse(hex, out var c) ? c : Colors.Black;
        R = cor.R;
        G = cor.G;
        B = cor.B;
        HexTexto = Hex;
        _silencioso = eraSilencioso;
    }

    /// <summary>Aplica uma cor escolhida de fora — ao contrário de
    /// <see cref="DefinirDeFora"/>, este grava, porque é uma escolha de
    /// verdade da pessoa, não uma recarga.</summary>
    public void Aplicar(string hex)
    {
        if (Color.TryParse(hex, out var c)) Cor = c;
    }

    public void ConfirmarHexTexto()
    {
        if (Color.TryParse(HexTexto, out var c)) Cor = c;
        else HexTexto = Hex;   // hexadecimal inválido volta pro que já estava valendo
    }

    partial void OnRChanged(int value) => Mudou();
    partial void OnGChanged(int value) => Mudou();
    partial void OnBChanged(int value) => Mudou();

    private void Mudou()
    {
        OnPropertyChanged(nameof(Hex));
        OnPropertyChanged(nameof(Cor));
        HexTexto = Hex;
        if (_silencioso) return;
        _aoMudar(Hex);
    }
}

/// <summary>
/// O formulário público de precificação inteiro: cabeçalho, campos do
/// cliente, perguntas/blocos e tema visual. O catálogo de tipos de projeto
/// (as regras de preço) mora à parte, em <see cref="TiposDeProjetoViewModel"/> —
/// ver o comentário de <see cref="Verao.Core.Modelos.FormularioPrecificacao"/>
/// para o porquê da divisão.
/// </summary>
public partial class FormularioPrecificacaoViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly Sessao? _sessao;
    private FormularioPrecificacao _form = new();
    private IReadOnlyList<TipoProjeto> _catalogo = [];
    private bool _silencioso = true;

    [ObservableProperty] public partial string Titulo { get; set; } = "";
    [ObservableProperty] public partial string Descricao { get; set; } = "";

    [ObservableProperty] public partial bool ClienteNome { get; set; }
    [ObservableProperty] public partial bool ClienteEmail { get; set; }
    [ObservableProperty] public partial bool ClienteTelefone { get; set; }
    [ObservableProperty] public partial bool ClienteEndereco { get; set; }

    /// <summary>Um só interruptor de obrigatoriedade pra seção "Dados do
    /// cliente" inteira, em vez de um por campo — ver <see cref="RotuloPrevia"/>
    /// nos blocos comuns para a mesma ideia aplicada campo a campo.</summary>
    [ObservableProperty] public partial bool ClienteObrigatorio { get; set; }

    partial void OnClienteObrigatorioChanged(bool value)
    {
        OnPropertyChanged(nameof(PlaceholderNome));
        OnPropertyChanged(nameof(PlaceholderEmail));
        OnPropertyChanged(nameof(PlaceholderTelefone));
        OnPropertyChanged(nameof(PlaceholderEndereco));
        if (_silencioso) return;
        _form.ClienteObrigatorio = value;
        Salvar();
    }

    /// <summary>Os textos de exemplo dos campos de contato na prévia, com um
    /// "*" quando <see cref="ClienteObrigatorio"/> está marcado — só pra não
    /// montar essa concatenação repetida quatro vezes no XAML.</summary>
    public string PlaceholderNome => ClienteObrigatorio ? "Nome completo *" : "Nome completo";
    public string PlaceholderEmail => ClienteObrigatorio ? "E-mail *" : "E-mail";
    public string PlaceholderTelefone => ClienteObrigatorio ? "Telefone / WhatsApp *" : "Telefone / WhatsApp";
    public string PlaceholderEndereco => ClienteObrigatorio ? "Endereço do terreno / imóvel *" : "Endereço do terreno / imóvel";

    [ObservableProperty] public partial string CorPrimaria { get; set; } = "";
    [ObservableProperty] public partial string CorFundo { get; set; } = "";

    /// <summary>Não tem editor próprio — o texto do formulário público usa a
    /// mesma cor de destaque, pra não precisar escolher duas cores parecidas
    /// à toa. Continua gravado à parte só porque o formato do tema já era
    /// esse (ver <see cref="Verao.Core.Modelos.TemaFormulario"/>).</summary>
    [ObservableProperty] public partial string CorTexto { get; set; } = "";

    /// <summary>Os dois editores visuais por trás dos hexadecimais acima —
    /// ver <see cref="CorEditavelViewModel"/>.</summary>
    public CorEditavelViewModel CorPrimariaEditor { get; }
    public CorEditavelViewModel CorFundoEditor { get; }

    /// <summary>Em pixels, 0 a 40 — o slider da tela grava direto aqui a
    /// cada arraste, sem precisar do vaivém texto↔número de um TextBox.</summary>
    [ObservableProperty] public partial int Raio { get; set; }
    [ObservableProperty] public partial bool FonteSerifada { get; set; }

    // ===== Publicação — ver Verao.Core.Modelos.PublicacaoFormulario =====

    [ObservableProperty] public partial ModoDominioPublicacao ModoPublicacao { get; set; }

    /// <summary>As duas pontas de um par de RadioButton na tela — marcar uma
    /// desmarca a outra sozinho, porque as duas leem/escrevem o mesmo
    /// <see cref="ModoPublicacao"/> por baixo.</summary>
    public bool EhPadraoEstudio
    {
        get => ModoPublicacao == ModoDominioPublicacao.PadraoEstudio;
        set { if (value) ModoPublicacao = ModoDominioPublicacao.PadraoEstudio; }
    }

    public bool EhDominioProprio
    {
        get => ModoPublicacao == ModoDominioPublicacao.DominioProprio;
        set { if (value) ModoPublicacao = ModoDominioPublicacao.DominioProprio; }
    }

    /// <summary>Só em <see cref="ModoDominioPublicacao.PadraoEstudio"/> — a
    /// parte antes do domínio fixo do Studio Pluma. Ver o comentário de
    /// <see cref="Verao.Core.Modelos.PublicacaoFormulario.Subdominio"/>.</summary>
    [ObservableProperty] public partial string Subdominio { get; set; } = "";

    /// <summary>Só em <see cref="ModoDominioPublicacao.DominioProprio"/> — o
    /// endereço completo que o escritório já possui.</summary>
    [ObservableProperty] public partial string DominioProprio { get; set; } = "";

    /// <summary>Se o formulário está no ar. Ver o comentário de
    /// <see cref="Verao.Core.Modelos.PublicacaoFormulario.Publicado"/>.</summary>
    [ObservableProperty] public partial bool Publicado { get; set; }

    /// <summary>O endereço final que o cliente final vai abrir, pronto pra
    /// copiar — muda de cara conforme o modo escolhido acima.</summary>
    public string LinkPublico => ModoPublicacao switch
    {
        ModoDominioPublicacao.DominioProprio when DominioProprio.Length > 0 => $"https://{DominioProprio}",
        ModoDominioPublicacao.PadraoEstudio when Subdominio.Length > 0 => $"https://{Subdominio}.form.studiopluma.org",
        _ => ""
    };

    /// <summary>O CNAME que o escritório precisa cadastrar no provedor de
    /// DNS dele quando usa domínio próprio — mostrado na tela ao lado do
    /// campo, pra copiar sem precisar perguntar pra ninguém.</summary>
    public string InstrucaoDns => DominioProprio.Length > 0
        ? $"CNAME  {DominioProprio}  →  briefing.studiopluma.org"
        : "";

    public ObservableCollection<BlocoFormularioViewModel> Blocos { get; } = [];

    public FormularioPrecificacaoViewModel(Repositorio repo, Sessao? sessao = null)
    {
        _repo = repo;
        _sessao = sessao;

        // As cores nascem pretas aqui e ganham o valor de verdade já na
        // primeira Carregar() logo abaixo — precisam existir antes porque a
        // tela liga as duas de uma vez, na primeira renderização.
        CorPrimariaEditor = new CorEditavelViewModel("#000000", hex => CorPrimaria = hex);
        CorFundoEditor = new CorEditavelViewModel("#000000", hex => CorFundo = hex);

        Carregar();
    }

    public void Carregar(IReadOnlyList<TipoProjeto>? catalogo = null)
    {
        _silencioso = true;

        _form = _repo.LerFormularioPrecificacao();
        catalogo ??= _repo.ListarTiposDeProjeto(incluirInativos: true);
        _catalogo = catalogo;

        Titulo = _form.Titulo;
        Descricao = _form.Descricao;
        ClienteNome = _form.ClienteNome;
        ClienteEmail = _form.ClienteEmail;
        ClienteTelefone = _form.ClienteTelefone;
        ClienteEndereco = _form.ClienteEndereco;
        ClienteObrigatorio = _form.ClienteObrigatorio;

        CorPrimaria = _form.Tema.CorPrimaria;
        CorFundo = _form.Tema.CorFundo;
        CorTexto = CorPrimaria;
        CorPrimariaEditor.DefinirDeFora(CorPrimaria);
        CorFundoEditor.DefinirDeFora(CorFundo);
        Raio = _form.Tema.Raio;
        FonteSerifada = _form.Tema.FonteSerifada;

        ModoPublicacao = _form.Publicacao.Modo;
        Subdominio = _form.Publicacao.Subdominio;
        DominioProprio = _form.Publicacao.DominioProprio;
        Publicado = _form.Publicacao.Publicado;

        Blocos.Clear();
        foreach (var b in _form.Blocos)
            Blocos.Add(new BlocoFormularioViewModel(b, catalogo, Salvar, RemoverBloco, MoverBloco, RevalidarPrevia, _sessao));

        RevalidarCondicoes();
        AtualizarCorTextoNosBlocos();
        AtualizarCorFundoNosBlocos();
        AtualizarCorPrimariaNosBlocos();
        AtualizarRaioNosBlocos();
        AtualizarTipoProjetoNaPrevia();

        _silencioso = false;
    }

    /// <summary>Empurra a cor de texto atual pra cada pergunta — elas mesmas
    /// não enxergam o formulário que as contém, então é o dono quem avisa
    /// toda vez que a cor muda ou a lista é (re)carregada.</summary>
    private void AtualizarCorTextoNosBlocos()
    {
        foreach (var bloco in Blocos)
            bloco.CorTexto = CorTexto;
    }

    /// <summary>Idem, para a cor de fundo — mesma razão.</summary>
    private void AtualizarCorFundoNosBlocos()
    {
        foreach (var bloco in Blocos)
            bloco.CorFundo = CorFundo;
    }

    /// <summary>Idem, para a cor de destaque — é com ela que a prévia marca
    /// a opção escolhida (ver <see cref="OpcaoBlocoViewModel.CorBordaSelecao"/>),
    /// em vez de usar uma cor fixa do tema do app.</summary>
    private void AtualizarCorPrimariaNosBlocos()
    {
        foreach (var bloco in Blocos)
            bloco.CorPrimaria = CorPrimaria;
    }

    /// <summary>Idem, para o raio dos cantos — os campos de texto da prévia
    /// acompanham a configuração de Tema visual em vez de um arredondado fixo.</summary>
    private void AtualizarRaioNosBlocos()
    {
        foreach (var bloco in Blocos)
            bloco.Raio = Raio;
    }

    private bool _revalidando;

    /// <summary>Recalcula, para cada bloco, quem pode servir de condição
    /// para ele — só os blocos anteriores na lista, com opções de verdade.
    /// Roda toda vez que a lista de blocos muda (criar, excluir, mover) ou
    /// uma opção some, porque qualquer uma dessas coisas pode invalidar uma
    /// condição já configurada.</summary>
    private void RevalidarCondicoes()
    {
        if (_revalidando) return;
        _revalidando = true;
        try
        {
            for (var i = 0; i < Blocos.Count; i++)
            {
                var candidatos = Blocos.Take(i).Where(b => b.PodeCondicionar).ToList();
                Blocos[i].AtualizarCandidatosCondicao(candidatos);
            }
        }
        finally { _revalidando = false; }
    }

    /// <summary>Roda toda vez que a resposta simulada de alguma pergunta na
    /// prévia muda — avisa todo mundo pra reavaliar se ainda deve aparecer
    /// (só quem tem condição realmente muda de estado, o resto ignora), e
    /// também recalcula qual tipo de projeto está escolhido, pro campo de
    /// "tamanho do projeto" acompanhar.</summary>
    private void RevalidarPrevia()
    {
        foreach (var bloco in Blocos)
            bloco.NotificarPreviaMudou();

        AtualizarTipoProjetoNaPrevia();
    }

    /// <summary>Acha o tipo de projeto escolhido (de verdade, na resposta
    /// simulada) no primeiro bloco "Selecionar tipo de projeto" do
    /// formulário, e empurra pra cada bloco "Tamanho do projeto" — é assim
    /// que este último sabe se deve pedir área direta, composição de
    /// ambientes ou o slider, conforme a estratégia configurada em
    /// Financeiro › Precificação para aquele tipo.</summary>
    private void AtualizarTipoProjetoNaPrevia()
    {
        var blocoTipo = Blocos.FirstOrDefault(b => b.Tipo == TipoBloco.SelecionarTipoDeProjeto);
        var idEscolhido = blocoTipo?.RespostaPreviaSelecionada?.Id;
        var tipo = idEscolhido is not null && Guid.TryParse(idEscolhido, out var id)
            ? _catalogo.FirstOrDefault(t => t.Id == id)
            : null;

        foreach (var bloco in Blocos.Where(b => b.EhTamanhoDoProjeto))
            bloco.TipoProjetoPrevia = tipo;
    }

    public void ConfirmarTitulo()
    {
        Titulo = Titulo.Trim();
        if (Titulo.Length == 0) Titulo = _form.Titulo;
        _form.Titulo = Titulo;
        Salvar();
    }

    public void ConfirmarDescricao()
    {
        _form.Descricao = Descricao;
        Salvar();
    }

    partial void OnClienteNomeChanged(bool value) { if (_silencioso) return; _form.ClienteNome = value; Salvar(); }
    partial void OnClienteEmailChanged(bool value) { if (_silencioso) return; _form.ClienteEmail = value; Salvar(); }
    partial void OnClienteTelefoneChanged(bool value) { if (_silencioso) return; _form.ClienteTelefone = value; Salvar(); }
    partial void OnClienteEnderecoChanged(bool value) { if (_silencioso) return; _form.ClienteEndereco = value; Salvar(); }
    partial void OnFonteSerifadaChanged(bool value) { if (_silencioso) return; _form.Tema.FonteSerifada = value; Salvar(); }

    // As três cores vêm de um ColorPicker de verdade agora (ver
    // BriefingView.axaml) — o conversor CorHexValor já entrega um hexadecimal
    // válido, então não sobra normalização de texto digitado a fazer aqui.
    partial void OnCorPrimariaChanged(string value)
    {
        // O texto do formulário usa a mesma cor de destaque — sem editor
        // próprio, então quem muda uma muda a outra junto.
        CorTexto = value;
        AtualizarCorPrimariaNosBlocos();
        if (_silencioso) return;
        _form.Tema.CorPrimaria = value;
        Salvar();
    }

    partial void OnCorFundoChanged(string value)
    {
        AtualizarCorFundoNosBlocos();
        if (_silencioso) return;
        _form.Tema.CorFundo = value;
        Salvar();
    }

    partial void OnCorTextoChanged(string value)
    {
        AtualizarCorTextoNosBlocos();
        if (_silencioso) return;
        _form.Tema.CorTexto = value;
        Salvar();
    }

    partial void OnRaioChanged(int value)
    {
        AtualizarRaioNosBlocos();
        if (_silencioso) return;
        _form.Tema.Raio = value;
        Salvar();
    }

    /// <summary>Só letras minúsculas, números e hífen — o que qualquer
    /// provedor de DNS aceita num rótulo de subdomínio.</summary>
    private static string NormalizarSubdominio(string texto)
    {
        texto = texto.Trim().ToLowerInvariant();
        var limpo = new string([.. texto.Where(c => char.IsAsciiLetterOrDigit(c) || c == '-')]);
        return limpo.Trim('-');
    }

    /// <summary>Letras, números, hífen e ponto — um domínio completo tem
    /// vários rótulos separados por ponto, ao contrário do subdomínio
    /// isolado acima.</summary>
    private static string NormalizarDominio(string texto)
    {
        texto = texto.Trim().ToLowerInvariant();
        // Aceita colar a URL inteira ("https://orcamento.escritorio.com.br/")
        // sem quebrar — fica só o miolo, que é o que importa pro CNAME.
        texto = texto.Replace("https://", "").Replace("http://", "").TrimEnd('/');
        return new string([.. texto.Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.')]);
    }

    public void ConfirmarSubdominio()
    {
        if (_silencioso) return;
        Subdominio = NormalizarSubdominio(Subdominio);
        _form.Publicacao.Subdominio = Subdominio;
        OnPropertyChanged(nameof(LinkPublico));
        Salvar();
    }

    public void ConfirmarDominioProprio()
    {
        if (_silencioso) return;
        DominioProprio = NormalizarDominio(DominioProprio);
        _form.Publicacao.DominioProprio = DominioProprio;
        OnPropertyChanged(nameof(LinkPublico));
        OnPropertyChanged(nameof(InstrucaoDns));
        Salvar();
    }

    partial void OnModoPublicacaoChanged(ModoDominioPublicacao value)
    {
        OnPropertyChanged(nameof(EhPadraoEstudio));
        OnPropertyChanged(nameof(EhDominioProprio));
        OnPropertyChanged(nameof(LinkPublico));
        if (_silencioso) return;
        _form.Publicacao.Modo = value;
        Salvar();
    }

    partial void OnPublicadoChanged(bool value)
    {
        if (_silencioso) return;
        _form.Publicacao.Publicado = value;
        Salvar();
    }

    [RelayCommand]
    private void NovoBloco()
    {
        var bloco = new BlocoFormulario { Rotulo = "Nova pergunta", Tipo = TipoBloco.RespostaCurta };
        _form.Blocos.Add(bloco);
        var linha = new BlocoFormularioViewModel(bloco, _repo.ListarTiposDeProjeto(incluirInativos: true),
            Salvar, RemoverBloco, MoverBloco, RevalidarPrevia, _sessao)
            { CorTexto = CorTexto, CorFundo = CorFundo, CorPrimaria = CorPrimaria, Raio = Raio };
        Blocos.Add(linha);
        Salvar();
    }

    private void RemoverBloco(BlocoFormularioViewModel linha)
    {
        _form.Blocos.RemoveAll(b => b.Id == linha.Id);
        Blocos.Remove(linha);
        Salvar();
    }

    private void MoverBloco(BlocoFormularioViewModel linha, int direcao)
    {
        var idx = Blocos.IndexOf(linha);
        var novoIdx = idx + direcao;
        if (idx < 0 || novoIdx < 0 || novoIdx >= Blocos.Count) return;

        Blocos.Move(idx, novoIdx);
        _form.Blocos.Clear();
        _form.Blocos.AddRange(Blocos.Select(b => b.Modelo));
        Salvar();
    }

    private void Salvar()
    {
        if (_silencioso) return;
        _repo.SalvarFormularioPrecificacao(_form);

        // RevalidarCondicoes/AtualizarTipoProjetoNaPrevia mexem nas listas que
        // alimentam os ComboBox de condição (BlocosCondicionaveis,
        // OpcoesDoBlocoCondicao) — e Salvar() roda a cada mudança de qualquer
        // campo, inclusive quando quem mudou foi um desses próprios ComboBox
        // sendo clicado. Rodando a recomputação na hora, dentro do mesmo
        // clique, o ComboBox tinha o ItemsSource dele trocado no meio do
        // processamento da seleção e o Avalonia descartava o clique antes de
        // ele voltar pra ViewModel — dava a impressão de "não consigo
        // selecionar nada". Adiando pra depois, com o clique já processado
        // por completo, resolve sem perder a revalidação.
        Dispatcher.UIThread.Post(() =>
        {
            RevalidarCondicoes();
            AtualizarTipoProjetoNaPrevia();
        }, DispatcherPriority.Background);
    }
}
