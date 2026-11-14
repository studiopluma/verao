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

    /// <summary>
    /// O servidor recusou DE PROPÓSITO e repetir não vai mudar a resposta: falta
    /// de permissão (42501, inclusive as recusas escritas nos gatilhos), regra do
    /// banco violada (23xxx: chave estrangeira, valor repetido, campo obrigatório)
    /// ou dado que não cabe no tipo (22xxx).
    ///
    /// A lista é curta de propósito. Quem a usa DESFAZ a alteração local, e
    /// desfazer por engano apaga trabalho de verdade. Fora dela fica tudo o que
    /// pode passar sozinho: sem internet, limite de pedidos (429), servidor com
    /// problema (5xx), sessão expirada (401) e — o caso mais traiçoeiro — coluna
    /// ou tabela que o servidor ainda não conhece (PGRST204, 42703, 42P01), que é
    /// o app chegando antes do SQL e se resolve rodando o SQL, não jogando fora o
    /// que a pessoa fez.
    /// </summary>
    public bool Definitiva => Status != 0 && Codigo is { } c
        && (c == "42501" || c.StartsWith("23", StringComparison.Ordinal)
            || c.StartsWith("22", StringComparison.Ordinal));

    /// <summary>A sessão expirou ou não vale mais.</summary>
    /// <remarks>
    /// 403 com código 42501 NÃO entra aqui: é "você não tem permissão" (política de
    /// acesso do banco), e renovar o login não muda isso. Antes, todo 403 renovava o
    /// login e tentava de novo, e cada gravação recusada gastava um pedido de login por
    /// volta do sincronismo, até o servidor responder "Request rate limit reached".
    /// </remarks>
    public bool NaoAutenticado => Status == 401 || (Status == 403 && Codigo != "42501");

    public ErroServidor(int status, string? codigo, string mensagem)
        : base(mensagem)
    {
        Status = status;
        Codigo = codigo;
    }

    public static ErroServidor DeRede(Exception e) =>
        new(0, null, "Sem conexão com o servidor. Verifique a internet e tente de novo.");

    /// <summary>O primeiro número que aparece na mensagem ("at least 8 characters" -> "8").</summary>
    private static string? NumeroDe(string mensagem)
    {
        var m = System.Text.RegularExpressions.Regex.Match(mensagem, @"\d+");
        return m.Success ? m.Value : null;
    }

    /// <summary>Transforma a resposta do servidor numa mensagem legível.</summary>
    public static ErroServidor Da(int status, string? codigo, string? mensagem)
    {
        var texto = (codigo, mensagem) switch
        {
            ("23505", _) => "Já existe um registro com esse valor.",
            // Recusa escrita de propósito num gatilho do servidor (ex.: 46_bloqueio_*):
            // a frase dele já explica, e é melhor que a genérica.
            ("42501", { } m) when !m.Contains("row-level security") && !m.Contains("permission denied")
                && m.Contains(' ') && char.IsUpper(m[0])
                => m,
            ("42501", _) => "Você não tem permissão para isso.",
            (_, { } m) when m.Contains("row-level security")
                => "Você não tem permissão para gravar nesse escritório.",
            (_, { } m) when m.Contains("Invalid login credentials")
                => "E-mail ou senha incorretos.",
            (_, { } m) when m.Contains("User already registered")
                => "Já existe uma conta com esse e-mail.",
            // Regras de senha do servidor (Authentication > Email no painel). O número NÃO é escrito aqui: o
            // dono muda o mínimo no painel, e uma frase fixa passaria a mentir (era "6" quando já valia 8).
            (_, { } m) when m.Contains("Password should be at least")
                => $"A senha precisa ter pelo menos {NumeroDe(m) ?? "8"} caracteres.",
            (_, { } m) when m.Contains("Password should contain")
                => "A senha precisa misturar letras e números (e, se o servidor exigir, símbolos).",
            ("weak_password", _)
                => "Essa senha é conhecida por ter vazado ou é fácil de adivinhar. Escolha outra.",
            (_, { } m) when m.Contains("known to be weak") || m.Contains("easy to guess")
                => "Essa senha é conhecida por ter vazado ou é fácil de adivinhar. Escolha outra.",
            (_, { } m) when !string.IsNullOrWhiteSpace(m) => m,
            _ => $"O servidor recusou a operação (código {status})."
        };

        return new ErroServidor(status, codigo, texto);
    }
}
