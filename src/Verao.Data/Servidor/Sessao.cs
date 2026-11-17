using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Verao.Data.Servidor;

/// <summary>Quem está usando o aplicativo.</summary>
public sealed record UsuarioLogado(Guid Id, string Email);

/// <summary>
/// Um colega do mesmo escritório, do jeito que o servidor conhece — inclui
/// "admin", que não é mirrorado no espelho local porque nenhuma tela hoje
/// mostra papel de outra pessoa fora da Equipe.
/// </summary>
/// <summary>Uma tela cujo tutorial a pessoa já viu, e em que versão dele (servidor/51).</summary>
public sealed record TutorialVisto(
    [property: JsonPropertyName("tela")] string Tela,
    [property: JsonPropertyName("versao")] int Versao);

/// <summary>Um escritório de que a conta participa, e o papel dela NELE (servidor/56).</summary>
public sealed record EscritorioDaConta(Guid Id, string Nome, bool Admin)
{
    /// <summary>O papel dela neste escritório, como aparece na lista de escolha.</summary>
    public string Papel => Admin ? "Administrador" : "Integrante";
}

public sealed record PerfilDoEscritorio(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("nome")] string? Nome,
    [property: JsonPropertyName("admin")] bool Admin);

/// <summary>
/// Autenticação e chamadas ao servidor.
///
/// Todo acesso a dado passa por aqui, sempre com o token de quem está logado.
/// É o token que diz ao banco qual escritório é o seu; sem ele, as políticas
/// não deixam ler nada.
/// </summary>
public sealed class Sessao : IDisposable
{
    private readonly ConfigServidor _config;
    private readonly GuardaSessao _guarda;
    private readonly HttpClient _http;

    private string? _acesso;
    private string? _renovacao;
    private DateTimeOffset _expiraEm = DateTimeOffset.MinValue;

    public UsuarioLogado? Usuario { get; private set; }
    public bool Autenticado => Usuario is not null;

    /// <summary>Escritório do usuário. Nulo enquanto ele não pertence a nenhum.</summary>
    public Guid? EmpresaId { get; private set; }
    public string? NomeEmpresa { get; private set; }

    /// <summary>Como a pessoa se chamou ao criar o escritório ou aceitar o convite.</summary>
    public string? NomeUsuario { get; private set; }
    public bool EhAdministrador { get; private set; }

    public bool PrecisaEscolherEscritorio => Autenticado && EmpresaId is null;

    /// <summary>
    /// A pessoa pediu a lista de escritórios (o link "trocar"): mesmo com UM escritório só ela não entra direto, e cai na
    /// lista, onde estão "Criar outro escritório" e "Tenho um código de convite". Sem isto, quem tem um escritório só nunca
    /// chegava a esses dois botões (a lista só aparecia com dois ou mais), e portanto nunca conseguia ganhar o segundo.
    /// </summary>
    public bool EscolhaPedida { get; set; }

    /// <summary>
    /// Os escritórios de que esta conta participa (servidor/56: a mesma conta pode estar em vários, cada um
    /// completamente isolado). Com um só, ele é escolhido sozinho; com dois ou mais a pessoa escolhe, TODA vez
    /// que o aplicativo abre (decisão do dono). Vazio: conta nova, ainda sem escritório.
    /// </summary>
    public IReadOnlyList<EscritorioDaConta> Escritorios { get; private set; } = [];

    /// <summary>O nome da pessoa no perfil dela (para sugerir ao entrar num escritório novo).</summary>
    public string? NomeDaConta { get; private set; }

    /// <summary>
    /// Que horas eram no servidor na última resposta. O sincronismo precisa
    /// disto: comparar "o que mudou desde" com o relógio desta máquina daria
    /// errado sempre que ele estivesse adiantado ou atrasado — e daria errado
    /// em silêncio, deixando alteração para trás.
    /// </summary>
    public DateTimeOffset? HoraDoServidor { get; private set; }

    public Sessao(ConfigServidor? config = null, GuardaSessao? guarda = null, HttpClient? http = null)
    {
        _config = config ?? ConfigServidor.Carregar();
        _guarda = guarda ?? new GuardaSessao();
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    }

    // ---------------------------------------------------------------- entrada

    public async Task CadastrarAsync(string email, string senha, CancellationToken ct = default)
    {
        var r = await AuthAsync("/signup", new { email, password = senha }, ct);
        AplicarTokens(r);
        await CarregarPerfilAsync(ct);
    }

    public async Task EntrarAsync(string email, string senha, CancellationToken ct = default)
    {
        var r = await AuthAsync("/token?grant_type=password", new { email, password = senha }, ct);
        AplicarTokens(r);
        await CarregarPerfilAsync(ct);
    }

    /// <summary>
    /// Tenta reaproveitar a sessão da última vez. Devolve falso quando não há
    /// nada guardado ou quando a credencial não vale mais — nos dois casos a
    /// tela de entrada deve aparecer.
    /// </summary>
    // ------------------------------------------------------- senha esquecida

    /// <summary>
    /// Pede ao servidor um código de recuperação, que chega por e-mail.
    ///
    /// **Não devolve se a conta existe.** O servidor responde a mesma coisa
    /// para e-mail cadastrado e não cadastrado, e este método faz igual — se
    /// dissesse "esta conta não existe", qualquer pessoa poderia descobrir
    /// quem tem conta no Verão testando endereços.
    ///
    /// O código tem seis dígitos e vence em uma hora. Ele existe porque o
    /// Verão é um aplicativo de computador, e não um site: o caminho comum
    /// (link no e-mail que abre uma página) obrigaria a hospedar uma página só
    /// para isso, e ainda deixaria a pessoa terminando no navegador o que
    /// começou no aplicativo.
    /// </summary>
    public async Task PedirRecuperacaoAsync(string email, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, _config.UrlAuth + "/recover")
        {
            Content = JsonContent.Create(new { email })
        };
        await ExecutarAsync<object>(req, ct, semToken: true);
    }

    /// <summary>
    /// Confere o código e grava a senha nova.
    ///
    /// São dois passos no servidor: o código é trocado por uma sessão de
    /// verdade (é isso que prova que a pessoa tem acesso ao e-mail), e a senha
    /// é alterada já autenticado. Quem termina aqui fica logado — não faz
    /// sentido pedir que digite de novo a senha que acabou de escolher.
    /// </summary>
    public async Task RedefinirSenhaAsync(string email, string codigo, string novaSenha,
                                          CancellationToken ct = default)
    {
        var r = await AuthAsync("/verify",
            new { type = "recovery", email, token = codigo }, ct);
        AplicarTokens(r);

        // A troca de senha vai para a autenticação, e não para o REST: aqui o
        // token recém-ganho é a credencial, e é ele que autoriza a mudança.
        using (var req = new HttpRequestMessage(HttpMethod.Put, _config.UrlAuth + "/user")
               {
                   Content = JsonContent.Create(new { password = novaSenha })
               })
        {
            await ExecutarAsync<object>(req, ct);
        }

        await CarregarPerfilAsync(ct);
    }

    /// <summary>
    /// Há um login guardado neste computador? Serve só para a janela de entrada decidir se
    /// mostra "abrindo" ou o formulário; quem de fato retoma a sessão é <see cref="TentarRetomarAsync"/>.
    /// </summary>
    public bool TemSessaoGuardada => _guarda.Ler() is not null;

    public async Task<bool> TentarRetomarAsync(CancellationToken ct = default)
    {
        var guardado = _guarda.Ler();
        if (guardado is null)
            return false;

        try
        {
            var r = await AuthAsync("/token?grant_type=refresh_token",
                                    new { refresh_token = guardado.Value.RefreshToken }, ct);
            AplicarTokens(r);
            await CarregarPerfilAsync(ct);
            return true;
        }
        catch (ErroServidor e) when (!e.SemConexao)
        {
            _guarda.Apagar();
            return false;
        }
    }

    public void Sair()
    {
        _guarda.Apagar();
        _acesso = _renovacao = null;
        _expiraEm = DateTimeOffset.MinValue;
        Usuario = null;
        EmpresaId = null;
        NomeEmpresa = null;
        NomeUsuario = null;
        NomeDaConta = null;
        Escritorios = [];
        EhAdministrador = false;
    }

    /// <summary>
    /// Larga o escritório de agora SEM sair da conta: a pessoa continua logada e volta à escolha. Depois disto
    /// nenhum pedido leva o aviso de escritório, então o servidor não devolve dado de nenhum.
    /// </summary>
    public void SairDoEscritorio()
    {
        EmpresaId = null;
        NomeEmpresa = null;
        NomeUsuario = null;
        EhAdministrador = false;
    }

    /// <summary>
    /// Passa a trabalhar num dos escritórios da conta. A partir daqui TODO pedido ao servidor leva o aviso
    /// <c>X-Empresa</c>; o servidor confere que a pessoa participa e só então devolve dado daquele escritório.
    /// </summary>
    public async Task UsarEscritorioAsync(Guid id, CancellationToken ct = default)
    {
        var e = Escritorios.FirstOrDefault(x => x.Id == id)
                ?? throw new InvalidOperationException("Este escritório não é da sua conta.");

        EmpresaId = e.Id;
        NomeEmpresa = e.Nome;
        EhAdministrador = e.Admin;
        NomeUsuario = NomeDaConta;

        // O nome da pessoa pode ser outro em cada escritório (ela o escolhe ao entrar): vem do integrante dela.
        try
        {
            var m = await EnviarAsync<List<NomeLido>>(
                HttpMethod.Get, $"/membro?select=nome&usuario_id=eq.{Usuario!.Id}&limit=1", null, ct);
            if (m is { Count: > 0 } && !string.IsNullOrWhiteSpace(m[0].Nome)) NomeUsuario = m[0].Nome;
        }
        catch (ErroServidor ex_) when (!ex_.SemConexao)
        {
            global::Verao.Data.Registro.Erro("Sessao", ex_);   // fica o nome do perfil; não impede de entrar
        }
    }

    private sealed record NomeLido([property: JsonPropertyName("nome")] string? Nome);

    // ------------------------------------------------------- escritório

    public async Task<Guid> CriarEscritorioAsync(
        string nome, string nomeUsuario, string cnpj = "", string moeda = "BRL",
        CancellationToken ct = default)
    {
        var id = await RpcAsync<Guid>("criar_empresa", new
        {
            p_nome = nome,
            p_nome_usuario = nomeUsuario,
            p_cnpj = cnpj,
            p_moeda = moeda
        }, ct);

        await CarregarPerfilAsync(ct);
        await UsarEscritorioAsync(id, ct);   // quem acabou de criar entra nele, mesmo tendo outros
        return id;
    }

    public async Task<Guid> AceitarConviteAsync(string codigo, string nomeUsuario,
                                                CancellationToken ct = default)
    {
        var id = await RpcAsync<Guid>("aceitar_convite", new
        {
            p_codigo = codigo,
            p_nome_usuario = nomeUsuario
        }, ct);

        await CarregarPerfilAsync(ct);
        await UsarEscritorioAsync(id, ct);   // idem: entra no escritório do convite
        return id;
    }

    /// <summary>
    /// Relê quem é a pessoa e a que escritório pertence. Necessário depois de
    /// alterar o próprio nome: a sessão guarda uma cópia, e cópia não avisada
    /// vira dado velho na tela.
    /// </summary>
    public Task AtualizarPerfilAsync(CancellationToken ct = default) => CarregarPerfilAsync(ct);

    public Task<string> CriarConviteAsync(string email, CancellationToken ct = default) =>
        RpcAsync<string>("criar_convite", new { p_email = email }, ct);

    /// <summary>
    /// Quem é administrador hoje, para a Equipe decidir o que mostrar. A
    /// política "perfil_ler" já deixa qualquer colega ver esta lista — só a
    /// gravação de "admin" é travada.
    /// </summary>
    public async Task<List<PerfilDoEscritorio>> ListarPerfisAsync(CancellationToken ct = default)
    {
        // O papel é POR ESCRITÓRIO (servidor/56): vem da participação no escritório ativo, não do perfil.
        if (EmpresaId is { } empresa)
        {
            try
            {
                var linhas = await EnviarAsync<List<ParticipacaoDoColega>>(
                    HttpMethod.Get,
                    $"/participacao?select=usuario_id,admin,perfil!participacao_usuario_id_fkey(nome)&empresa_id=eq.{empresa}", null, ct) ?? [];
                return linhas.Select(l => new PerfilDoEscritorio(l.UsuarioId, l.Perfil?.Nome, l.Admin)).ToList();
            }
            catch (ErroServidor e) when (SemParticipacao(e)) { /* servidor sem o 56: cai no perfil */ }
        }

        return await EnviarAsync<List<PerfilDoEscritorio>>(
            HttpMethod.Get, "/perfil?select=id,nome,admin", null, ct) ?? [];
    }

    private sealed record ParticipacaoDoColega(
        [property: JsonPropertyName("usuario_id")] Guid UsuarioId,
        [property: JsonPropertyName("admin")] bool Admin,
        [property: JsonPropertyName("perfil")] NomeLido? Perfil);

    /// <summary>Servidor que ainda não conhece a tabela de participação (SQL 56 não rodado): cai no jeito antigo.</summary>
    private static bool SemParticipacao(ErroServidor e) =>
        e.Status == 404 || e.Codigo is "PGRST205" or "42P01";

    /// <summary>
    /// Promove um colega a administrador. Passa pela RPC "tornar_administrador"
    /// porque a coluna "perfil.admin" está travada para PATCH direto desde
    /// 14_perfil_so_nome.sql — é o único caminho que o servidor aceita.
    /// </summary>
    public async Task TornarAdministradorAsync(Guid perfilId, CancellationToken ct = default) =>
        await RpcAsync<object?>("tornar_administrador", new { p_perfil_id = perfilId }, ct);

    /// <summary>Os tutoriais que esta pessoa já viu (só as próprias linhas, por regra do servidor).</summary>
    public async Task<List<TutorialVisto>> ListarTutoriaisVistosAsync(CancellationToken ct = default) =>
        await EnviarAsync<List<TutorialVisto>>(
            HttpMethod.Get, "/tutorial_visto?select=tela,versao", null, ct) ?? [];

    /// <summary>
    /// Registra que a pessoa viu esta tela nesta versão do tutorial. Upsert por (usuario, tela);
    /// o servidor só aceita em nome de quem está logado (servidor/51).
    /// </summary>
    public async Task MarcarTutorialVistoAsync(string tela, int versao, CancellationToken ct = default)
    {
        if (Usuario is not { } u) return;
        await EnviarAsync<JsonArray>(
            HttpMethod.Post, "/tutorial_visto?on_conflict=usuario_id,tela",
            new { usuario_id = u.Id, tela, versao }, ct, mesclarExistente: true);
    }

    /// <summary>
    /// Tira o acesso de administrador de um colega. Passa pela RPC
    /// "remover_administrador" (servidor/50): o servidor recusa remover a si mesmo,
    /// para o escritório nunca ficar sem administrador.
    /// </summary>
    public async Task RemoverAdministradorAsync(Guid perfilId, CancellationToken ct = default) =>
        await RpcAsync<object?>("remover_administrador", new { p_perfil_id = perfilId }, ct);

    /// <summary>
    /// Confirma que o PIX foi enviado e reinicia a contagem de quanto falta
    /// receber. Passa pela RPC "marcar_pagamento_feito" porque a coluna
    /// "pagamento_membro.ultimo_pagamento_em" só é gravável por lá — ver
    /// servidor/22_pagamento_pix.sql.
    /// </summary>
    public async Task MarcarPagamentoFeitoAsync(Guid membroId, CancellationToken ct = default) =>
        await RpcAsync<object?>("marcar_pagamento_feito", new { p_membro_id = membroId }, ct);

    /// <summary>
    /// Soma uma parte ao que já foi pago desde o último pagamento completo, sem
    /// reiniciar a contagem das horas. Também só por função, e só administrador
    /// — ver servidor/42_cor_membro_pagamento_parcial.sql.
    /// </summary>
    /// <summary>
    /// Os dados do escritório como o servidor os guarda (nome, cnpj, e-mail,
    /// telefone, endereço): o que um documento escreve no cabeçalho e no rodapé.
    /// A tabela <c>empresa</c> não é espelhada no banco local, então isto vai
    /// ao servidor; sem ele, volta só o nome — o documento sai com os campos do
    /// escritório em branco, e a tela avisa.
    /// </summary>
    public async Task<Dictionary<string, string>> LerDadosDoEscritorioAsync(CancellationToken ct = default)
    {
        var dados = new Dictionary<string, string> { ["nome"] = NomeEmpresa ?? "" };
        if (EmpresaId is not { } id) return dados;

        var linhas = await ObterAsync<System.Text.Json.Nodes.JsonArray>($"/empresa?select=*&id=eq.{id}", ct);
        if (linhas?.FirstOrDefault() is System.Text.Json.Nodes.JsonObject linha)
            foreach (var par in linha)
                if (par.Value is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<string>(out var texto))
                    dados[par.Key] = texto;

        return dados;
    }

    public async Task RegistrarPagamentoParcialAsync(Guid membroId, double valor, CancellationToken ct = default) =>
        await RpcAsync<object?>("registrar_pagamento_parcial",
            new { p_membro_id = membroId, p_valor = Math.Round(valor, 2) }, ct);

    // ------------------------------------------------------------ requisições

    public async Task<T?> ObterAsync<T>(string caminho, CancellationToken ct = default) =>
        await EnviarAsync<T>(HttpMethod.Get, caminho, null, ct);

    public Task<T?> EnviarAsync<T>(HttpMethod metodo, string caminho, object? corpo,
                                   CancellationToken ct = default,
                                   bool mesclarExistente = false) =>
        ComTokenValidoAsync(async () =>
        {
            using var req = new HttpRequestMessage(metodo, _config.UrlRest + caminho);
            if (corpo is not null)
                req.Content = JsonContent.Create(corpo);

            if (metodo != HttpMethod.Get)
            {
                // "return=representation" devolve a linha gravada.
                //
                // "resolution=merge-duplicates" faz o servidor atualizar quando
                // a linha já existe. Sem isto, gravar de novo uma linha que já
                // subiu é recusado por chave repetida — e alteração de registro
                // existente nunca chegaria ao servidor.
                req.Headers.Add("Prefer", mesclarExistente
                    ? "return=representation,resolution=merge-duplicates"
                    : "return=representation");
            }

            return await ExecutarAsync<T>(req, ct);
        }, ct);

    public Task<T> RpcAsync<T>(string funcao, object argumentos, CancellationToken ct = default) =>
        ComTokenValidoAsync(async () =>
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{_config.UrlRest}/rpc/{funcao}")
            {
                Content = JsonContent.Create(argumentos)
            };

            var r = await ExecutarAsync<T>(req, ct);
            return r!;
        }, ct);

    /// <summary>
    /// Envia um arquivo para o Supabase Storage, substituindo se já existir
    /// no mesmo caminho ("x-upsert"). Usado pelas imagens de opção do
    /// Briefing público (ver <c>servidor/19_briefing_imagens_storage.sql</c>):
    /// um caminho de arquivo do computador de quem montou o formulário não
    /// significa nada para o navegador de um cliente final em outro lugar,
    /// então a imagem precisa de verdade estar num endereço alcançável pela
    /// internet.
    ///
    /// Devolve a URL pública do arquivo — quem grava só precisa saber onde
    /// mostrar a imagem depois, não o caminho dentro do bucket.
    /// </summary>
    public Task<string> EnviarArquivoAsync(string bucket, string caminhoNoBucket,
        byte[] conteudo, string tipoConteudo, CancellationToken ct = default) =>
        ComTokenValidoAsync(async () =>
        {
            using var req = new HttpRequestMessage(HttpMethod.Put,
                $"{_config.Url.TrimEnd('/')}/storage/v1/object/{bucket}/{caminhoNoBucket}")
            {
                Content = new ByteArrayContent(conteudo)
            };
            req.Content.Headers.ContentType = new MediaTypeHeaderValue(tipoConteudo);
            req.Headers.Add("x-upsert", "true");

            await ExecutarAsync<object>(req, ct);

            return $"{_config.Url.TrimEnd('/')}/storage/v1/object/public/{bucket}/{caminhoNoBucket}";
        }, ct);

    /// <summary>
    /// Baixa um arquivo do Supabase Storage, autenticado — usado para trazer
    /// os arquivos que o cliente final enviou pelo Briefing público (bucket
    /// "briefing-arquivos", privado; ver
    /// <c>servidor/29_briefing_upload_arquivo.sql</c>) para a pasta do
    /// projeto no Drive local. Diferente de <see cref="EnviarArquivoAsync"/>,
    /// não pode reaproveitar <c>ExecutarAsync</c>: aquele método sempre tenta
    /// interpretar a resposta como JSON, e aqui a resposta é o próprio
    /// arquivo em bytes crus.
    /// </summary>
    public Task<byte[]> BaixarArquivoAsync(string bucket, string caminhoNoBucket, CancellationToken ct = default) =>
        ComTokenValidoAsync(async () =>
        {
            using var req = new HttpRequestMessage(HttpMethod.Get,
                $"{_config.Url.TrimEnd('/')}/storage/v1/object/{bucket}/{caminhoNoBucket}");
            req.Headers.TryAddWithoutValidation("apikey", _config.ChavePublica);

            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _acesso ?? _config.ChavePublica);

            HttpResponseMessage resp;
            try
            {
                resp = await _http.SendAsync(req, ct);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                throw ErroServidor.DeRede(e);
            }

            using (resp)
            {
                if (!resp.IsSuccessStatusCode)
                    throw Traduzir((int)resp.StatusCode, await resp.Content.ReadAsStringAsync(ct));

                return await resp.Content.ReadAsByteArrayAsync(ct);
            }
        }, ct);

    /// <summary>
    /// Apaga um arquivo do Supabase Storage depois que a cópia local já foi
    /// confirmada — usado para não deixar acumulando no bucket
    /// "briefing-arquivos" (privado, 20 MB por arquivo) o que o escritório já
    /// tem seguro na própria pasta local, com o próprio backup por conta
    /// dele. A política que permite isto (só o escritório dono, autenticado)
    /// já existia desde <c>servidor/29_briefing_upload_arquivo.sql</c> —
    /// nenhuma migração nova precisou entrar para isto funcionar.
    /// </summary>
    public Task ApagarArquivoAsync(string bucket, string caminhoNoBucket, CancellationToken ct = default) =>
        ComTokenValidoAsync(async () =>
        {
            using var req = new HttpRequestMessage(HttpMethod.Delete,
                $"{_config.Url.TrimEnd('/')}/storage/v1/object/{bucket}/{caminhoNoBucket}");
            req.Headers.TryAddWithoutValidation("apikey", _config.ChavePublica);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _acesso ?? _config.ChavePublica);

            HttpResponseMessage resp;
            try
            {
                resp = await _http.SendAsync(req, ct);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                throw ErroServidor.DeRede(e);
            }

            using (resp)
            {
                if (!resp.IsSuccessStatusCode)
                    throw Traduzir((int)resp.StatusCode, await resp.Content.ReadAsStringAsync(ct));

                return true;
            }
        }, ct);

    /// <summary>
    /// Credencial de acesso válida agora, renovando se estiver perto de vencer.
    /// A conexão de tempo real precisa dela: ela não passa por HTTP, então não
    /// tem como pegar carona no cabeçalho das requisições.
    /// </summary>
    public async Task<string?> TokenValidoAsync(CancellationToken ct = default)
    {
        if (!Autenticado) return null;

        await GarantirTokenAsync(ct);
        return _acesso;
    }

    // --------------------------------------------------------------- interno

    private async Task<T> ComTokenValidoAsync<T>(Func<Task<T>> acao, CancellationToken ct)
    {
        await GarantirTokenAsync(ct);

        try
        {
            return await acao();
        }
        catch (ErroServidor e) when (e.NaoAutenticado)
        {
            // O token pode ter sido invalidado antes do prazo. Uma tentativa
            // de renovação, e só.
            await RenovarAsync(ct);
            return await acao();
        }
    }

    private async Task GarantirTokenAsync(CancellationToken ct)
    {
        if (_acesso is null)
            throw new ErroServidor(401, null, "É preciso entrar na sua conta.");

        // Renova um minuto antes de vencer, para não perder a chamada no limite.
        if (DateTimeOffset.UtcNow > _expiraEm.AddMinutes(-1))
            await RenovarAsync(ct);
    }

    private async Task RenovarAsync(CancellationToken ct)
    {
        if (_renovacao is null)
            throw new ErroServidor(401, null, "Sua sessão expirou. Entre de novo.");

        var r = await AuthAsync("/token?grant_type=refresh_token",
                                new { refresh_token = _renovacao }, ct);
        AplicarTokens(r);
    }

    private sealed record RespostaAuth(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("refresh_token")] string? RefreshToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn,
        [property: JsonPropertyName("user")] UsuarioAuth? User);

    private sealed record UsuarioAuth(
        [property: JsonPropertyName("id")] Guid Id,
        [property: JsonPropertyName("email")] string? Email);

    private async Task<RespostaAuth> AuthAsync(string caminho, object corpo, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, _config.UrlAuth + caminho)
        {
            Content = JsonContent.Create(corpo)
        };

        var r = await ExecutarAsync<RespostaAuth>(req, ct, semToken: true);
        return r ?? throw new ErroServidor(500, null, "O servidor devolveu uma resposta vazia.");
    }

    private void AplicarTokens(RespostaAuth r)
    {
        if (string.IsNullOrWhiteSpace(r.AccessToken))
            throw new ErroServidor(401, null, "O servidor não devolveu credencial de acesso.");

        _acesso = r.AccessToken;
        _renovacao = r.RefreshToken ?? _renovacao;
        _expiraEm = DateTimeOffset.UtcNow.AddSeconds(r.ExpiresIn > 0 ? r.ExpiresIn : 3600);

        if (r.User is { } u)
            Usuario = new UsuarioLogado(u.Id, u.Email ?? "");

        if (_renovacao is not null && Usuario is not null)
            _guarda.Salvar(_renovacao, Usuario.Email);
    }

    private sealed record PerfilLido(
        [property: JsonPropertyName("empresa_id")] Guid EmpresaId,
        [property: JsonPropertyName("admin")] bool Admin,
        [property: JsonPropertyName("nome")] string? Nome,
        [property: JsonPropertyName("empresa")] EmpresaLida? Empresa);

    private sealed record EmpresaLida([property: JsonPropertyName("nome")] string Nome);

    /// <summary>
    /// Descobre a qual escritório a conta pertence. Não pertencer a nenhum é
    /// situação normal: acabou de se cadastrar e ainda vai criar ou aceitar
    /// convite.
    /// </summary>
    private async Task CarregarPerfilAsync(CancellationToken ct)
    {
        // Quem já está dentro de um escritório e só relê o perfil (trocou o nome, por exemplo) continua nele.
        var ativo = EmpresaId;

        EmpresaId = null;
        NomeEmpresa = null;
        NomeUsuario = null;
        NomeDaConta = null;
        EhAdministrador = false;
        Escritorios = [];

        if (Usuario is null)
            return;

        // Esta leitura não pode levar o aviso de escritório: ela é que diz quais existem.
        var perfis = await EnviarAsync<List<PerfilLido>>(
            HttpMethod.Get,
            $"/perfil?select=empresa_id,admin,nome,empresa!perfil_empresa_id_fkey(nome)&id=eq.{Usuario.Id}",
            null, ct);
        NomeDaConta = perfis is { Count: > 0 } ? perfis[0].Nome : null;

        // Sem aviso de escritório (ainda não há escolhido): o servidor devolve só as participações da própria conta.
        List<ParticipacaoLida>? partes;
        try
        {
            partes = await EnviarAsync<List<ParticipacaoLida>>(
                HttpMethod.Get,
                $"/participacao?select=empresa_id,admin,empresa!participacao_empresa_id_fkey(nome)&usuario_id=eq.{Usuario.Id}&order=criado_em", null, ct);
        }
        catch (ErroServidor e) when (SemParticipacao(e))
        {
            // Servidor sem o SQL 56: a conta tem um escritório só, o do perfil.
            partes = perfis is { Count: > 0 }
                ? [new ParticipacaoLida(perfis[0].EmpresaId, perfis[0].Admin, perfis[0].Empresa)]
                : [];
        }

        Escritorios = (partes ?? [])
            .Select(p => new EscritorioDaConta(p.EmpresaId, p.Empresa?.Nome ?? "Escritório", p.Admin))
            .ToList();

        // Um escritório só: entra direto. Dois ou mais: a pessoa escolhe (o ativo de antes, se ainda vale, fica).
        if (ativo is { } a && Escritorios.Any(e => e.Id == a))
            await UsarEscritorioAsync(a, ct);
        else if (Escritorios.Count == 1 && !EscolhaPedida)
            await UsarEscritorioAsync(Escritorios[0].Id, ct);
    }

    private sealed record ParticipacaoLida(
        [property: JsonPropertyName("empresa_id")] Guid EmpresaId,
        [property: JsonPropertyName("admin")] bool Admin,
        [property: JsonPropertyName("empresa")] EmpresaLida? Empresa);

    private async Task<T?> ExecutarAsync<T>(HttpRequestMessage req, CancellationToken ct,
                                            bool semToken = false)
    {
        req.Headers.TryAddWithoutValidation("apikey", _config.ChavePublica);
        // Diz ao servidor em qual escritório ESTA janela está (servidor/56). Ele confere a participação; sem
        // isto, com dois escritórios, nada é lido nem gravado. Vai em todo pedido: é desta janela, e não um
        // estado guardado na conta — duas janelas em escritórios diferentes não se atrapalham.
        if (EmpresaId is { } escritorio)
            req.Headers.TryAddWithoutValidation("X-Empresa", escritorio.ToString());
        req.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer", semToken || _acesso is null ? _config.ChavePublica : _acesso);

        HttpResponseMessage resp;
        try
        {
            resp = await _http.SendAsync(req, ct);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw ErroServidor.DeRede(e);
        }

        using (resp)
        {
            if (resp.Headers.Date is { } agora)
                HoraDoServidor = agora;

            var texto = await resp.Content.ReadAsStringAsync(ct);

            if (!resp.IsSuccessStatusCode)
                throw Traduzir((int)resp.StatusCode, texto);

            if (string.IsNullOrWhiteSpace(texto))
                return default;

            try
            {
                return JsonSerializer.Deserialize<T>(texto);
            }
            catch (JsonException)
            {
                throw new ErroServidor((int)resp.StatusCode, null,
                    "O servidor devolveu uma resposta que o aplicativo não entendeu.");
            }
        }
    }

    private static ErroServidor Traduzir(int status, string corpo)
    {
        string? codigo = null, mensagem = null;

        try
        {
            using var doc = JsonDocument.Parse(corpo);
            var raiz = doc.RootElement;

            if (raiz.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String)
                codigo = c.GetString();
            else if (raiz.TryGetProperty("error_code", out var ec) && ec.ValueKind == JsonValueKind.String)
                codigo = ec.GetString();   // GoTrue (login e senha): o "code" dele é o número HTTP

            foreach (var campo in new[] { "message", "msg", "error_description", "error" })
            {
                if (raiz.TryGetProperty(campo, out var m) && m.ValueKind == JsonValueKind.String)
                {
                    mensagem = m.GetString();
                    break;
                }
            }
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("Sessao", ex_);
            // Resposta que não é JSON: fica só o código de status.
        }

        return ErroServidor.Da(status, codigo, mensagem);
    }

    public void Dispose() => _http.Dispose();
}
