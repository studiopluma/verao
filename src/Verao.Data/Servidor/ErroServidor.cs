namespace Verao.Data.Servidor;

/// <summary>
/// Falha vinda do servidor, já traduzida para algo que dá para mostrar na tela.
///
/// As mensagens do PostgreSQL são precisas mas incompreensíveis para quem não
/// programa. Aqui elas viram frases que dizem o que aconteceu e, quando dá, o
/// que fazer.
/// </summary>
public sealed class ErroServidor : Exception
{
    public int Status { get; }
    public string? Codigo { get; }

    /// <summary>Falha de rede, e não recusa do servidor.</summary>
    public bool SemConexao => Status == 0;

    /// <summary>A sessão expirou ou não vale mais.</summary>
    public bool NaoAutenticado => Status is 401 or 403;

    public ErroServidor(int status, string? codigo, string mensagem)
        : base(mensagem)
    {
        Status = status;
        Codigo = codigo;
    }

    public static ErroServidor DeRede(Exception e) =>
        new(0, null, "Sem conexão com o servidor. Verifique a internet e tente de novo.");

    /// <summary>Transforma a resposta do servidor numa mensagem legível.</summary>
    public static ErroServidor Da(int status, string? codigo, string? mensagem)
    {
        var texto = (codigo, mensagem) switch
        {
            ("23505", _) => "Já existe um registro com esse valor.",
            ("42501", _) => "Você não tem permissão para isso.",
            (_, { } m) when m.Contains("row-level security")
                => "Você não tem permissão para gravar nesse escritório.",
            (_, { } m) when m.Contains("Invalid login credentials")
                => "E-mail ou senha incorretos.",
            (_, { } m) when m.Contains("User already registered")
                => "Já existe uma conta com esse e-mail.",
            (_, { } m) when m.Contains("Password should be")
                => "A senha precisa ter pelo menos 6 caracteres.",
            (_, { } m) when !string.IsNullOrWhiteSpace(m) => m,
            _ => $"O servidor recusou a operação (código {status})."
        };

        return new ErroServidor(status, codigo, texto);
    }
}
