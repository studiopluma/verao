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
    Escritorio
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

    /// <summary>No passo do escritório: criar um novo, ou entrar num que já existe.</summary>
    [ObservableProperty]
    public partial bool TemConvite { get; set; }

    [ObservableProperty]
    public partial string Recado { get; set; } = "";

    [ObservableProperty]
    public partial bool Ocupado { get; set; }

    public string[] Moedas { get; } = ["BRL", "USD", "EUR", "GBP"];

    // Cada passo tem o seu texto. Deixar isto aqui evita três blocos quase
    // iguais no XAML, e a tela fica com um caminho visual só.
    public string Titulo => Passo switch
    {
        PassoEntrada.Entrar => "Entrar",
        PassoEntrada.Cadastrar => "Criar conta",
        _ => TemConvite ? "Entrar no escritório" : "Seu escritório"
    };

    public string Subtitulo => Passo switch
    {
        PassoEntrada.Entrar => "Use a conta do seu escritório.",
        PassoEntrada.Cadastrar => "Leva menos de um minuto.",
        _ => TemConvite
            ? "Cole o código que chegou no seu e-mail."
            : "Estes dados aparecem nos documentos que o Verão gera."
    };

    public string TextoBotao => Passo switch
    {
        PassoEntrada.Entrar => "Entrar",
        PassoEntrada.Cadastrar => "Criar conta",
        _ => TemConvite ? "Entrar" : "Criar escritório"
    };

    public string TextoAlternar => Passo == PassoEntrada.Entrar
        ? "Ainda não tenho conta"
        : "Já tenho conta";

    public bool MostrandoConta => Passo != PassoEntrada.Escritorio;
    public bool MostrandoCadastro => Passo == PassoEntrada.Cadastrar;
    public bool MostrandoEscritorio => Passo == PassoEntrada.Escritorio;
    public bool MostrandoNovoEscritorio => Passo == PassoEntrada.Escritorio && !TemConvite;
    public bool MostrandoConvite => Passo == PassoEntrada.Escritorio && TemConvite;
    public bool TemRecado => !string.IsNullOrEmpty(Recado);

    partial void OnPassoChanged(PassoEntrada value)
    {
        Recado = "";
        Avisar();
    }

    partial void OnTemConviteChanged(bool value)
    {
        Recado = "";
        Avisar();
    }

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
        OnPropertyChanged(nameof(MostrandoNovoEscritorio));
        OnPropertyChanged(nameof(MostrandoConvite));
    }

    public void Alternar() =>
        Passo = Passo == PassoEntrada.Entrar ? PassoEntrada.Cadastrar : PassoEntrada.Entrar;

    // ------------------------------------------------------------------ ações

    /// <summary>
    /// Na abertura: se a sessão anterior ainda vale, ninguém precisa digitar
    /// nada. É o caso comum — a pessoa abre o aplicativo todo dia.
    /// </summary>
    public async Task<bool> TentarEntrarSozinhoAsync()
    {
        try
        {
            if (!await _sessao.TentarRetomarAsync()) return false;
        }
        catch
        {
            // Sem internet ou servidor fora do ar: cai na tela de entrada,
            // que é onde a pessoa consegue entender o que houve.
            return false;
        }

        if (_sessao.PrecisaEscolherEscritorio)
        {
            Passo = PassoEntrada.Escritorio;
            return false;
        }

        return true;
    }

    public async Task ConfirmarAsync()
    {
        if (Ocupado) return;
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
        catch (Exception)
        {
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
            Passo = PassoEntrada.Escritorio;
            return;
        }

        if (_sessao.Autenticado) Concluiu?.Invoke();
    }

    private string? Validar() => Passo switch
    {
        PassoEntrada.Entrar when !EmailPlausivel(Email) => "Confira o e-mail.",
        PassoEntrada.Entrar when Senha.Length == 0 => "Digite a senha.",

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
