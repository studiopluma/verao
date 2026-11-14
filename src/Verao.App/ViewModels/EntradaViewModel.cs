using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>
/// Em que ponto da entrada a pessoa está. A janela mostra um passo por vez:
/// dois campos de cada vez cansam menos que um formulário inteiro.
/// </summary>
public enum PassoEntrada
{
    /// <summary>Quem já tem conta.</summary>
    Entrar,

    /// <summary>Quem ainda não tem.</summary>
    Cadastrar,

    /// <summary>Entrou, mas ainda não pertence a escritório nenhum.</summary>
    Escritorio,

    /// <summary>Esqueceu a senha e pediu o código.</summary>
    Recuperar,

    /// <summary>A conta participa de mais de um escritório: escolhe em qual vai trabalhar agora.</summary>
    Escolher
}

/// <summary>
/// A tela que aparece antes de tudo. Ela cuida da conta e do escritório;
/// quando termina, a janela principal abre já sabendo de quem são os dados.
/// </summary>
public partial class EntradaViewModel : ViewModelBase
{
    private readonly Sessao _sessao;

    /// <summary>Chamado quando há conta e escritório — a hora de abrir o aplicativo.</summary>
    public event Action? Concluiu;

    public EntradaViewModel() : this(new Sessao()) { }

    public EntradaViewModel(Sessao sessao) => _sessao = sessao;

    // ------------------------------------------------------------------ estado

    [ObservableProperty]
    public partial PassoEntrada Passo { get; set; } = PassoEntrada.Entrar;

    [ObservableProperty]
    public partial string Email { get; set; } = "";

    [ObservableProperty]
    public partial string Senha { get; set; } = "";

    [ObservableProperty]
    public partial string SenhaRepetida { get; set; } = "";

    [ObservableProperty]
    public partial string NomeUsuario { get; set; } = "";

    [ObservableProperty]
    public partial string NomeEscritorio { get; set; } = "";

    [ObservableProperty]
    public partial string Cnpj { get; set; } = "";

    [ObservableProperty]
    public partial string Moeda { get; set; } = "BRL";

    [ObservableProperty]
    public partial string CodigoConvite { get; set; } = "";

    /// <summary>
    /// O código que chega por e-mail para trocar a senha.
    ///
    /// O tamanho não é fixado aqui de propósito. Eu tinha escrito "seis
    /// dígitos" por suposição, e o servidor mandou oito — o comprimento é
    /// configuração do projeto no Supabase e pode mudar sem o aplicativo
    /// saber. Conferir só o mínimo evita que um ajuste no painel quebre a
    /// tela em silêncio.
    /// </summary>
    [ObservableProperty]
    public partial string CodigoRecuperacao { get; set; } = "";

    /// <summary>Vira verdadeiro depois que o pedido sai: a tela troca de cara.</summary>
    [ObservableProperty]
    public partial bool CodigoEnviado { get; set; }

    /// <summary>No passo do escritório: criar um novo, ou entrar num que já existe.</summary>
    [ObservableProperty]
    public partial bool TemConvite { get; set; }

    [ObservableProperty]
    public partial string Recado { get; set; } = "";

    [ObservableProperty]
    public partial bool Ocupado { get; set; }

    /// <summary>
    /// Mostrar a senha em texto claro. Vale para todos os campos de senha da
    /// tela de uma vez: quem está inventando uma senha e digitando duas vezes
    /// quer conferir as duas, não uma.
    /// </summary>
    [ObservableProperty]
    public partial bool MostrarSenha { get; set; }

    // Sem "AlternarMostrarSenha": quem alterna é o próprio olho, ligado em
    // mão dupla. Foi essa ligação que consertou o defeito de o botão dizer
    // "estou mostrando" com a senha já escondida — o campo desliga o revelar
    // sozinho ao perder o foco (OnLostFocus, no Avalonia), e em mão única a
    // tela obedecia enquanto o botão continuava afirmando o contrário.

    public string[] Moedas { get; } = ["BRL", "USD", "EUR", "GBP"];

    // ------------------------------------------------------- abrindo o aplicativo

    /// <summary>
    /// Depois de a conta estar certa, e até a janela principal aparecer, esta mesma janela
    /// mostra os passos em vez do formulário. Sem isto, quem já tinha sessão via uma janela
    /// de entrada vazia e parada (ou nada) durante a baixada dos dados do escritório.
    /// </summary>
    [ObservableProperty]
    public partial bool Abrindo { get; set; }

    /// <summary>0 = conferindo a conta, 1 = trazendo os dados, 2 = abrindo as telas.</summary>
    [ObservableProperty]
    public partial int EtapaDaAbertura { get; set; }

    public bool MostrandoFormulario => !Abrindo;

    /// <summary>A barra anda por etapa (10, 40, 70): não há como saber o tamanho da baixada.</summary>
    public double ProgressoDaAbertura => 10 + EtapaDaAbertura * 30;

    public bool Etapa0Feita => EtapaDaAbertura > 0;
    public bool Etapa0Agora => EtapaDaAbertura == 0;
    public bool Etapa1Feita => EtapaDaAbertura > 1;
    public bool Etapa1Agora => EtapaDaAbertura == 1;
    public bool Etapa1Espera => EtapaDaAbertura < 1;
    public bool Etapa2Agora => EtapaDaAbertura == 2;
    public bool Etapa2Espera => EtapaDaAbertura < 2;

    partial void OnAbrindoChanged(bool value)
    {
        OnPropertyChanged(nameof(MostrandoFormulario));
        Avisar();
    }

    partial void OnEtapaDaAberturaChanged(int value)
    {
        OnPropertyChanged(nameof(ProgressoDaAbertura));
        foreach (var nome in new[]
                 {
                     nameof(Etapa0Feita), nameof(Etapa0Agora), nameof(Etapa1Feita), nameof(Etapa1Agora),
                     nameof(Etapa1Espera), nameof(Etapa2Agora), nameof(Etapa2Espera)
                 })
            OnPropertyChanged(nome);
    }

    /// <summary>Chamado por quem abre o aplicativo, a cada etapa que começa.</summary>
    public void ComecarEtapa(int etapa)
    {
        EtapaDaAbertura = etapa;
        Abrindo = true;
    }

    /// <summary>A abertura falhou: volta ao formulário, com o motivo no recado.</summary>
    public void FalharAbertura(string motivo)
    {
        Abrindo = false;
        Ocupado = false;
        Recado = motivo;
    }

    // Cada passo tem o seu texto. Deixar isto aqui evita três blocos quase
    // iguais no XAML, e a tela fica com um caminho visual só.
    public string Titulo => Abrindo ? "Abrindo o Verão" : Passo switch
    {
        PassoEntrada.Entrar => "Entrar",
        PassoEntrada.Cadastrar => "Criar conta",
        PassoEntrada.Recuperar => "Nova senha",
        PassoEntrada.Escolher => "Qual escritório?",
        _ when PodeVoltarParaLista => TemConvite ? "Entrar em outro escritório" : "Outro escritório",
        _ => TemConvite ? "Entrar no escritório" : "Seu escritório"
    };

    public string Subtitulo => Abrindo ? "Só um instante: estamos preparando o escritório." : Passo switch
    {
        PassoEntrada.Entrar => "Use a conta do seu escritório.",
        PassoEntrada.Cadastrar => "Leva menos de um minuto.",
        PassoEntrada.Recuperar when CodigoEnviado
            => "Enviei um código para o seu e-mail. Ele vale por uma hora.",
        PassoEntrada.Recuperar => "Diga o e-mail da conta e eu mando um código.",
        PassoEntrada.Escolher => "Sua conta participa de mais de um. Cada escritório é separado dos outros.",
        _ => TemConvite
            ? "Cole o código que chegou no seu e-mail."
            : "Estes dados aparecem nos documentos que o Verão gera."
    };

    public string TextoBotao => Passo switch
    {
        PassoEntrada.Entrar => "Entrar",
        PassoEntrada.Cadastrar => "Criar conta",
        PassoEntrada.Recuperar => CodigoEnviado ? "Trocar a senha" : "Mandar o código",
        _ => TemConvite ? "Entrar" : "Criar escritório"
    };

    public string TextoAlternar => Passo == PassoEntrada.Entrar
        ? "Ainda não tenho conta"
        : "Já tenho conta";

    public bool MostrandoConta => Passo is PassoEntrada.Entrar or PassoEntrada.Cadastrar;
    public bool MostrandoCadastro => Passo == PassoEntrada.Cadastrar;

    /// <summary>O "esqueci a senha" só aparece para quem está tentando entrar.</summary>
    public bool MostrandoEsqueci => Passo == PassoEntrada.Entrar;
    public bool MostrandoRecuperar => Passo == PassoEntrada.Recuperar;
    public bool MostrandoPedidoCodigo => Passo == PassoEntrada.Recuperar && !CodigoEnviado;
    public bool MostrandoTrocaSenha => Passo == PassoEntrada.Recuperar && CodigoEnviado;
    public bool MostrandoEscritorio => Passo == PassoEntrada.Escritorio;

    /// <summary>A lista "Qual escritório?" (conta com dois ou mais).</summary>
    public bool MostrandoEscolha => Passo == PassoEntrada.Escolher;

    public bool MostrandoBotaoPrincipal => Passo != PassoEntrada.Escolher;

    /// <summary>Os escritórios da conta, para escolher.</summary>
    public IReadOnlyList<EscritorioDaConta> Escritorios => _sessao.Escritorios;

    /// <summary>Quem criou ou entrou num escritório novo pode desistir e voltar à lista.</summary>
    public bool PodeVoltarParaLista => Passo == PassoEntrada.Escritorio && _sessao.Escritorios.Count > 0;
    public bool MostrandoNovoEscritorio => Passo == PassoEntrada.Escritorio && !TemConvite;
    public bool MostrandoConvite => Passo == PassoEntrada.Escritorio && TemConvite;
    public bool TemRecado => !string.IsNullOrEmpty(Recado);

    partial void OnPassoChanged(PassoEntrada value)
    {
        Recado = "";

        // Sair da tela esconde a senha de novo. Deixar revelada seria deixar
        // a senha de alguém na tela de outra pessoa.
        MostrarSenha = false;
        Avisar();
    }

    partial void OnTemConviteChanged(bool value)
    {
        Recado = "";
        Avisar();
    }

    partial void OnCodigoEnviadoChanged(bool value) => Avisar();

    partial void OnRecadoChanged(string value) => OnPropertyChanged(nameof(TemRecado));

    private void Avisar()
    {
        OnPropertyChanged(nameof(Titulo));
        OnPropertyChanged(nameof(Subtitulo));
        OnPropertyChanged(nameof(TextoBotao));
        OnPropertyChanged(nameof(TextoAlternar));
        OnPropertyChanged(nameof(MostrandoConta));
        OnPropertyChanged(nameof(MostrandoCadastro));
        OnPropertyChanged(nameof(MostrandoEscritorio));
        OnPropertyChanged(nameof(MostrandoEscolha));
        OnPropertyChanged(nameof(MostrandoBotaoPrincipal));
        OnPropertyChanged(nameof(PodeVoltarParaLista));
        OnPropertyChanged(nameof(Escritorios));
        OnPropertyChanged(nameof(MostrandoNovoEscritorio));
        OnPropertyChanged(nameof(MostrandoConvite));
        OnPropertyChanged(nameof(MostrandoEsqueci));
        OnPropertyChanged(nameof(MostrandoRecuperar));
        OnPropertyChanged(nameof(MostrandoPedidoCodigo));
        OnPropertyChanged(nameof(MostrandoTrocaSenha));
    }

    /// <summary>
    /// Entra e sai do "esqueci a senha". O e-mail já digitado vai junto: quem
    /// clica ali quase sempre acabou de errar a senha, não o e-mail.
    /// </summary>
    public void EsqueciSenha()
    {
        CodigoEnviado = false;
        CodigoRecuperacao = "";
        Senha = SenhaRepetida = "";
        Passo = PassoEntrada.Recuperar;
    }

    public void VoltarParaEntrar()
    {
        CodigoEnviado = false;
        CodigoRecuperacao = "";
        Senha = SenhaRepetida = "";
        Passo = PassoEntrada.Entrar;
    }

    public void Alternar() =>
        Passo = Passo == PassoEntrada.Entrar ? PassoEntrada.Cadastrar : PassoEntrada.Entrar;

    /// <summary>
    /// Para onde vai quem entrou mas ainda não tem escritório escolhido: a lista, se a conta já participa de algum
    /// (escolher, criar outro ou entrar por convite); senão direto o cadastro do primeiro.
    /// </summary>
    private PassoEntrada PassoSemEscritorio()
    {
        if (_sessao.Escritorios.Count > 0) return PassoEntrada.Escolher;
        if (string.IsNullOrWhiteSpace(NomeUsuario) && !string.IsNullOrWhiteSpace(_sessao.NomeDaConta))
            NomeUsuario = _sessao.NomeDaConta!;
        return PassoEntrada.Escritorio;
    }

    /// <summary>A pessoa escolheu um escritório da lista. Daqui em diante todo pedido leva o aviso dele.</summary>
    public async Task EscolherAsync(EscritorioDaConta escritorio)
    {
        if (Ocupado) return;
        Recado = "";
        Ocupado = true;
        try
        {
            await _sessao.UsarEscritorioAsync(escritorio.Id);
        }
        catch (ErroServidor e)
        {
            Recado = e.Message;
            return;
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("EntradaViewModel", ex_);
            Recado = "Não consegui falar com o servidor. Verifique a conexão.";
            return;
        }
        finally
        {
            Ocupado = false;
        }

        ComecarEtapa(1);
        Concluiu?.Invoke();
    }

    /// <summary>Da lista, para criar outro escritório ou entrar em um por convite.</summary>
    public void NovoEscritorio(bool porConvite)
    {
        TemConvite = porConvite;
        if (string.IsNullOrWhiteSpace(NomeUsuario) && !string.IsNullOrWhiteSpace(_sessao.NomeDaConta))
            NomeUsuario = _sessao.NomeDaConta!;
        Passo = PassoEntrada.Escritorio;
    }

    public void VoltarParaLista()
    {
        TemConvite = false;
        Passo = PassoEntrada.Escolher;
    }

    /// <summary>"Não sou eu": sai da conta e volta ao formulário de entrada.</summary>
    public void UsarOutraConta()
    {
        _sessao.Sair();
        Email = "";
        VoltarParaEntrar();
    }

    // ------------------------------------------------------------------ ações

    /// <summary>
    /// Na abertura: se a sessão anterior ainda vale, ninguém precisa digitar
    /// nada. É o caso comum — a pessoa abre o aplicativo todo dia.
    /// </summary>
    public async Task<bool> TentarEntrarSozinhoAsync()
    {
        // Só mostra os passos se existir sessão guardada: quem nunca entrou vê o
        // formulário de sempre, sem um "abrindo" que não leva a nada.
        var haSessao = _sessao.TemSessaoGuardada;
        if (haSessao) ComecarEtapa(0);

        try
        {
            if (!await _sessao.TentarRetomarAsync()) { Abrindo = false; return false; }
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("EntradaViewModel", ex_);
            // Sem internet ou servidor fora do ar: cai na tela de entrada,
            // que é onde a pessoa consegue entender o que houve.
            Abrindo = false;
            return false;
        }

        if (_sessao.PrecisaEscolherEscritorio)
        {
            Abrindo = false;
            Passo = PassoSemEscritorio();
            return false;
        }

        return true;
    }

    public async Task ConfirmarAsync()
    {
        if (Ocupado || Passo == PassoEntrada.Escolher) return;
        Recado = "";

        var problema = Validar();
        if (problema is not null) { Recado = problema; return; }

        Ocupado = true;
        try
        {
            switch (Passo)
            {
                case PassoEntrada.Entrar:
                    await _sessao.EntrarAsync(Email.Trim(), Senha);
                    break;

                case PassoEntrada.Cadastrar:
                    await _sessao.CadastrarAsync(Email.Trim(), Senha);
                    break;

                case PassoEntrada.Recuperar when !CodigoEnviado:
                    await _sessao.PedirRecuperacaoAsync(Email.Trim());
                    CodigoEnviado = true;
                    return;   // continua na tela, agora pedindo o código

                case PassoEntrada.Recuperar:
                    await _sessao.RedefinirSenhaAsync(
                        Email.Trim(), CodigoRecuperacao.Trim(), Senha);
                    break;

                case PassoEntrada.Escritorio when TemConvite:
                    await _sessao.AceitarConviteAsync(CodigoConvite.Trim(), NomeUsuario.Trim());
                    break;

                case PassoEntrada.Escritorio:
                    await _sessao.CriarEscritorioAsync(
                        NomeEscritorio.Trim(), NomeUsuario.Trim(), Cnpj.Trim(), Moeda);
                    break;
            }
        }
        catch (ErroServidor e)
        {
            Recado = e.Message;
            return;
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("EntradaViewModel", ex_);
            Recado = "Não consegui falar com o servidor. Verifique a conexão.";
            return;
        }
        finally
        {
            Ocupado = false;
        }

        // A senha some do formulário assim que deixa de ser necessária.
        Senha = SenhaRepetida = "";

        if (_sessao.PrecisaEscolherEscritorio)
        {
            Passo = PassoSemEscritorio();
            return;
        }

        if (_sessao.Autenticado)
        {
            // A conta já foi conferida agora há pouco: a lista começa na segunda etapa.
            ComecarEtapa(1);
            Concluiu?.Invoke();
        }
    }

    private string? Validar() => Passo switch
    {
        PassoEntrada.Entrar when !EmailPlausivel(Email) => "Confira o e-mail.",
        PassoEntrada.Entrar when Senha.Length == 0 => "Digite a senha.",

        PassoEntrada.Recuperar when !EmailPlausivel(Email) => "Confira o e-mail.",
        PassoEntrada.Recuperar when !CodigoEnviado => null,
        PassoEntrada.Recuperar when CodigoRecuperacao.Trim().Length < 6
            => "Digite o código que chegou no e-mail.",
        PassoEntrada.Recuperar when Senha.Length < 8
            => "A senha nova precisa de pelo menos 8 caracteres.",
        PassoEntrada.Recuperar when Senha != SenhaRepetida
            => "As duas senhas não são iguais.",

        PassoEntrada.Cadastrar when !EmailPlausivel(Email) => "Confira o e-mail.",
        PassoEntrada.Cadastrar when Senha.Length < 8
            => "A senha precisa de pelo menos 8 caracteres.",
        PassoEntrada.Cadastrar when Senha != SenhaRepetida
            => "As duas senhas não são iguais.",

        PassoEntrada.Escritorio when NomeUsuario.Trim().Length < 2 => "Digite o seu nome.",
        PassoEntrada.Escritorio when TemConvite && CodigoConvite.Trim().Length < 10
            => "Cole o código completo do convite.",
        PassoEntrada.Escritorio when !TemConvite && NomeEscritorio.Trim().Length < 2
            => "Digite o nome do escritório.",

        _ => null
    };

    /// <summary>
    /// Só o suficiente para pegar erro de digitação. Quem valida de verdade é
    /// o servidor, que manda o e-mail de confirmação.
    /// </summary>
    private static bool EmailPlausivel(string email)
    {
        var t = email.Trim();
        var arroba = t.IndexOf('@');
        return arroba > 0 && t.LastIndexOf('.') > arroba + 1 && t.Length > 5 && !t.Contains(' ');
    }
}
