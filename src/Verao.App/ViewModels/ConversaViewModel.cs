using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>Uma mensagem na lista, já escrita como a pessoa vai ler. Muda no lugar (editar, apagar) sem refazer a lista.</summary>
public sealed partial class MensagemItem : ObservableObject
{
    public MensagemItem(Mensagem m, Guid eu)
    {
        Id = m.Id;
        Eu = eu;
        Aplicar(m);
    }

    private Guid Eu { get; }
    public Guid Id { get; }
    public Mensagem Mensagem { get; private set; } = null!;

    [ObservableProperty] public partial string Texto { get; set; } = "";
    [ObservableProperty] public partial bool Apagada { get; set; }
    [ObservableProperty] public partial bool Editada { get; set; }
    [ObservableProperty] public partial string AutorNome { get; set; } = "";
    [ObservableProperty] public partial string Iniciais { get; set; } = "";
    [ObservableProperty] public partial int Cor { get; set; }
    [ObservableProperty] public partial bool Propria { get; set; }
    [ObservableProperty] public partial bool MencionaMim { get; set; }
    [ObservableProperty] public partial string Hora { get; set; } = "";

    /// <summary>Só a própria mensagem, e só enquanto não foi apagada (decisão do dono: sem moderação).</summary>
    public bool PodeMexer => Propria && !Apagada;

    public void Aplicar(Mensagem m)
    {
        Mensagem = m;
        Texto = m.Texto;
        Apagada = m.Apagada;
        Editada = m.Editada;
        AutorNome = m.AutorNome.Length > 0 ? m.AutorNome : "Alguém";
        Iniciais = m.AutorIniciais.Length > 0 ? m.AutorIniciais : "?";
        Cor = m.AutorCor;
        Propria = m.AutorId == Eu && Eu != Guid.Empty;
        MencionaMim = !m.Apagada && Eu != Guid.Empty && m.MencionaA(Eu);

        var local = m.CriadaEm.ToLocalTime();
        Hora = local.Date == DateTime.Today ? $"{local:HH:mm}" : $"{local:dd/MM} {local:HH:mm}";
        OnPropertyChanged(nameof(PodeMexer));
    }
}

/// <summary>
/// Uma conversa na tela: o chat da equipe agora, e (o mesmo componente) os comentários de projeto e de tarefa depois.
/// Escrever, editar e apagar gravam no banco local e a mensagem aparece na hora; se o servidor recusar, o aplicativo
/// desfaz e avisa (como toda gravação).
///
/// <see cref="Carregar"/> só LÊ e nunca mexe na caixa de texto: é por isso que o sincronismo pode atualizar a lista
/// enquanto a pessoa digita, sem apagar o que ela escreve.
/// </summary>
public sealed partial class ConversaViewModel : ViewModelBase
{
    private const int Pagina = 150;

    private readonly Repositorio _repo;
    private readonly Guid _eu;
    private readonly Conversa _conversa;
    private int _limite = Pagina;

    /// <summary>O servidor já disse que não há nada mais velho que isto (a pergunta não se repete).</summary>
    private bool _historicoAcabou;
    private List<PessoaMencionavel> _pessoas = [];

    /// <summary>
    /// Os emojis usados por último, para TODAS as conversas deste computador. Quem monta o aplicativo põe o arquivo aqui uma
    /// vez; nas provas fica nulo e nada é gravado em disco.
    /// </summary>
    public static EmojisRecentes? RecentesDoAplicativo { get; set; }

    /// <summary>
    /// Quem sabe buscar no servidor as mensagens mais velhas que um instante (o espelho guarda só os últimos 90 dias).
    /// Devolve quantas o servidor mandou. O aplicativo o define ao abrir o escritório; nas provas é um de mentira, e
    /// nulo quer dizer "tudo o que existe já está aqui" (sem botão de buscar).
    /// </summary>
    public static Func<Conversa, DateTimeOffset, Task<int>>? BuscadorDeAntigas { get; set; }

    public ConversaViewModel(Repositorio repo, Guid usuarioId, Conversa conversa, string titulo, string subtitulo)
    {
        Seletor = new SeletorDeEmojiViewModel(RecentesDoAplicativo);
        _repo = repo;
        _eu = usuarioId;
        _conversa = conversa;
        Titulo = titulo;
        Subtitulo = subtitulo;
        Carregar();
    }

    public string Titulo { get; }
    public string Subtitulo { get; }

    /// <summary>O seletor de emojis (o botão ao lado do "@ Mencionar").</summary>
    public SeletorDeEmojiViewModel Seletor { get; }
    public Conversa Conversa => _conversa;

    public ObservableCollection<MensagemItem> Itens { get; } = [];

    /// <summary>As pessoas que se pode mencionar (o botão "@").</summary>
    public ObservableCollection<string> Apelidos { get; } = [];

    /// <summary>Sem usuário (só o pré-visualizador) ninguém escreve.</summary>
    public bool PodeEscrever => _eu != Guid.Empty;

    /// <summary>Confirma uma pergunta (a tela entrega). Sem tela, confirma.</summary>
    public Func<string, string, string, Task<bool>>? Confirmar { get; set; }

    /// <summary>A lista ganhou mensagem no fim: a tela rola até lá.</summary>
    public event Action? ChegouMensagem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeEnviar), nameof(ContadorTexto), nameof(PertoDoLimite))]
    public partial string Rascunho { get; set; } = "";

    [ObservableProperty] public partial string Recado { get; set; } = "";

    /// <summary>Mensagens de outras pessoas que ainda não foram lidas (quem usa a conversa em outro lugar põe o selo).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemNaoLidas), nameof(NaoLidasTexto))]
    public partial int NaoLidas { get; set; }

    public bool TemNaoLidas => NaoLidas > 0;
    public string NaoLidasTexto => NaoLidas > 9 ? "9+" : NaoLidas.ToString();

    /// <summary>Marca a conversa como lida até a última mensagem. Só grava se isso avança o marcador.</summary>
    public bool MarcarComoLida() => PodeEscrever && _repo.MarcarConversaComoLida(_conversa, _eu);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmEdicao), nameof(TextoDoBotao))]
    public partial Guid? EditandoId { get; set; }

    [ObservableProperty] public partial bool TemMaisAntigas { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NaoTemItens))]
    public partial bool TemItens { get; set; }

    public bool NaoTemItens => !TemItens;
    public bool EmEdicao => EditandoId is not null;
    public string TextoDoBotao => EmEdicao ? "Salvar" : "Enviar";
    public int Limite => Repositorio.LimiteDaMensagem;
    public bool PodeEnviar => PodeEscrever && Rascunho.Trim().Length > 0 && Rascunho.Length <= Limite;
    public bool PertoDoLimite => Rascunho.Length > Limite - 300;
    public string ContadorTexto => $"{Rascunho.Length}/{Limite}";

    /// <summary>Tem alguém digitando aqui agora? (O sincronismo não refaz a tela por cima de quem digita.)</summary>
    public bool EstaEditando => Rascunho.Length > 0;

    // ------------------------------------------------------------------ ler

    /// <summary>Relê a conversa do banco local. Atualiza no lugar: mensagem nova entra no fim, editada ou apagada muda ali mesmo.</summary>
    public void Carregar()
    {
        var todas = _repo.ListarMensagens(_conversa);
        TemMaisAntigas = todas.Count > _limite || (BuscadorDeAntigas is not null && !_historicoAcabou && todas.Count > 0);
        var janela = todas.Count > _limite ? todas.Skip(todas.Count - _limite).ToList() : todas;

        // Sai o que sumiu (o servidor levou por cascata um projeto ou tarefa apagados).
        var ids = janela.Select(m => m.Id).ToHashSet();
        for (var i = Itens.Count - 1; i >= 0; i--)
            if (!ids.Contains(Itens[i].Id)) Itens.RemoveAt(i);

        var existentes = Itens.ToDictionary(i => i.Id);
        var chegouNova = false;

        // As mais velhas que a primeira que já está na tela (ao mostrar mais) entram no começo, UMA DEPOIS DA OUTRA: se
        // cada uma fosse para a posição 0, a segunda passaria na frente da primeira e a lista ficaria de trás para frente.
        var primeira = Itens.Count > 0 ? Itens[0].Mensagem.CriadaEm : (DateTimeOffset?)null;
        var noComeco = 0;
        foreach (var m in janela)
        {
            if (existentes.TryGetValue(m.Id, out var item))
            {
                item.Aplicar(m);
                continue;
            }

            var novo = new MensagemItem(m, _eu);
            if (primeira is { } p && m.CriadaEm < p) Itens.Insert(noComeco++, novo);
            else { Itens.Add(novo); chegouNova = true; }
        }

        TemItens = Itens.Count > 0;

        _pessoas = _repo.ListarPessoasMencionaveis();
        var apelidos = _pessoas.Where(p => p.UsuarioId != _eu).Select(p => Mencoes.Apelido(p, _pessoas)).ToList();
        if (!apelidos.SequenceEqual(Apelidos))
        {
            Apelidos.Clear();
            foreach (var a in apelidos) Apelidos.Add(a);
        }

        if (chegouNova) ChegouMensagem?.Invoke();
    }

    private bool _buscando;

    /// <summary>
    /// Mostra mais mensagens velhas. Primeiro as que já estão aqui; quando acabam, busca no servidor (o espelho guarda só
    /// os últimos 90 dias). Sem internet ou com erro do servidor, avisa e não muda nada.
    /// </summary>
    [RelayCommand]
    private async Task MostrarMaisAntigas()
    {
        Recado = "";
        var todas = _repo.ListarMensagens(_conversa);

        if (todas.Count <= _limite && BuscadorDeAntigas is { } buscar && !_historicoAcabou && !_buscando && todas.Count > 0)
        {
            _buscando = true;
            try
            {
                var vieram = await buscar(_conversa, todas[0].CriadaEm);
                if (vieram < Pagina) _historicoAcabou = true;
                if (vieram == 0) Recado = "Não há mensagens mais antigas.";
            }
            catch (Exception ex_)
            {
                Verao.Data.Registro.Erro("Conversa", ex_);
                Recado = "Não deu para buscar as mensagens antigas agora. Confira a conexão e tente de novo.";
                return;
            }
            finally
            {
                _buscando = false;
            }
        }

        _limite += Pagina;
        Carregar();
    }

    // ------------------------------------------------------------------ escrever

    [RelayCommand]
    private void Enviar()
    {
        Recado = "";
        if (!PodeEnviar) return;

        var texto = Rascunho.Trim();
        var mencoes = Mencoes.Extrair(texto, _pessoas);

        if (EditandoId is { } id)
        {
            if (!_repo.EditarMensagem(id, _eu, texto, mencoes))
                Recado = "Não deu para salvar a edição: a mensagem mudou ou não é sua.";
        }
        else if (_repo.EnviarMensagem(_conversa, _eu, texto, mencoes) is null)
        {
            Recado = $"A mensagem precisa ter texto e no máximo {Limite} caracteres.";
            return;
        }

        Rascunho = "";
        EditandoId = null;
        Carregar();
        ChegouMensagem?.Invoke();
    }

    [RelayCommand]
    private void Editar(MensagemItem? item)
    {
        if (item is not { PodeMexer: true }) return;
        EditandoId = item.Id;
        Rascunho = item.Texto;
        Recado = "";
    }

    [RelayCommand]
    private void CancelarEdicao()
    {
        EditandoId = null;
        Rascunho = "";
        Recado = "";
    }

    [RelayCommand]
    private async Task ApagarAsync(MensagemItem? item)
    {
        if (item is not { PodeMexer: true }) return;

        var ok = Confirmar is null || await Confirmar(
            "Apagar a mensagem?",
            "Ela some da conversa para todo mundo e não volta. Só aparece \"mensagem apagada\".",
            "Apagar");
        if (!ok) return;

        if (EditandoId == item.Id) CancelarEdicao();
        _repo.ApagarMensagem(item.Id, _eu);
        Carregar();
    }

    /// <summary>Põe o emoji no fim da caixa (a tela, que sabe onde está o cursor, o põe lá; isto é para quando não há tela).</summary>
    public void InserirEmoji(string emoji) => Rascunho += emoji;

    /// <summary>O botão "@": põe o nome na caixa, onde está o texto, com um espaço depois.</summary>
    [RelayCommand]
    private void Mencionar(string? apelido)
    {
        if (string.IsNullOrWhiteSpace(apelido)) return;
        var separador = Rascunho.Length == 0 || char.IsWhiteSpace(Rascunho[^1]) ? "" : " ";
        Rascunho += $"{separador}@{apelido} ";
    }
}
