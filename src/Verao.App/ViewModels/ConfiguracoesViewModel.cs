using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.App.Tema;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>
/// Dados do escritório e da conta. Diferente do resto do aplicativo, esta tela
/// fala direto com o servidor: são poucos campos, mudam raramente, e é onde a
/// pessoa espera ver confirmação de que gravou.
/// </summary>
public partial class ConfiguracoesViewModel : ViewModelBase
{
    private readonly Sessao? _sessao;
    private readonly Repositorio? _repo;
    private readonly Action? _aoSair;

    /// <summary>Enquanto carrega, não se grava — senão o vazio inicial iria junto.</summary>
    private bool _carregando;

    public ConfiguracoesViewModel() { }

    public ConfiguracoesViewModel(Sessao sessao, Repositorio repo, Action? aoSair = null)
    {
        _sessao = sessao;
        _repo = repo;
        _aoSair = aoSair;

        NumerosPermitidos.CollectionChanged += (_, _) => OnPropertyChanged(nameof(SemNumerosPermitidos));

        // Quem dispara a carga é a tela, ao aparecer. Carregar no construtor
        // deixava uma leitura em voo desde a abertura do aplicativo, que podia
        // cruzar com a leitura da tela e uma sobrescrever a outra pela metade.
    }

    public string Titulo => "Configurações";
    public string Subtitulo => "Dados do escritório e da sua conta.";

    // ------------------------------------------------------------- escritório

    [ObservableProperty] public partial string Nome { get; set; } = "";
    [ObservableProperty] public partial string Cnpj { get; set; } = "";
    [ObservableProperty] public partial string EmailEmpresa { get; set; } = "";
    [ObservableProperty] public partial string Telefone { get; set; } = "";
    [ObservableProperty] public partial string Cep { get; set; } = "";
    [ObservableProperty] public partial string Logradouro { get; set; } = "";
    [ObservableProperty] public partial string Numero { get; set; } = "";
    [ObservableProperty] public partial string Complemento { get; set; } = "";
    [ObservableProperty] public partial string Bairro { get; set; } = "";
    [ObservableProperty] public partial string Cidade { get; set; } = "";
    [ObservableProperty] public partial string Uf { get; set; } = "";
    [ObservableProperty] public partial string Moeda { get; set; } = "BRL";

    // ------------------------------------------------------------------ conta

    [ObservableProperty] public partial string NomeUsuario { get; set; } = "";

    public string EmailUsuario => _sessao?.Usuario?.Email ?? "";

    // ------------------------------------------------------------------ estado

    [ObservableProperty] public partial string Recado { get; set; } = "";

    public string[] Moedas { get; } = ["BRL", "USD", "EUR", "GBP"];

    // ------------------------------------------------------------- aparência
    // Não há seletor de cor aqui, e não vai haver: as cores do Verão são
    // calculadas com o contraste como condição, e um seletor solto quebraria
    // isso em silêncio. O que se escolhe é a HORA — a luz, não a tinta.

    public bool SeguirRelogio => Luz.Escolha == Momento.Relogio;
    public bool EhManha => Luz.Escolha == Momento.Manha;
    public bool EhTarde => Luz.Escolha == Momento.Tarde;
    public bool EhAnoitecer => Luz.Escolha == Momento.Anoitecer;
    public bool EhNoite => Luz.Escolha == Momento.Noite;

    public string HoraAgora => Luz.Escolha == Momento.Relogio
        ? $"São {DateTime.Now:HH'h'mm}. " +
          (Sol.Resumo() is { } s
              ? $"{s} As cores acompanham."
              : "As cores mudam sozinhas ao longo do dia.")
        : "A luz fica parada nesta hora, em todas as telas.";

    [RelayCommand]
    private void EscolherMomento(string qual)
    {
        if (!Enum.TryParse<Momento>(qual, out var m)) return;
        Luz.Escolha = m;
        foreach (var n in new[] { nameof(SeguirRelogio), nameof(EhManha), nameof(EhTarde),
                                  nameof(EhAnoitecer), nameof(EhNoite), nameof(HoraAgora) })
            OnPropertyChanged(n);
    }

    /// <summary>
    /// Quem não administra vê tudo, mas só muda o próprio nome. A regra também
    /// está no servidor; aqui ela existe para não oferecer o que será recusado.
    /// </summary>
    public bool PodeEditarEscritorio => _sessao?.EhAdministrador ?? true;
    public bool NaoPodeEditarEscritorio => !PodeEditarEscritorio;

    // ------------------------------------------------- contador de dinheiro

    /// <summary>
    /// Liga ou desliga, para o escritório inteiro, o contador de dinheiro que
    /// acompanha o cronômetro (Tempo e a revoada de quem administra). Fica em
    /// "config", como o resto das preferências do escritório — ver
    /// servidor/21_valor_hora_membro.sql para a razão do valor em si ser
    /// separado e mais protegido do que este interruptor.
    /// </summary>
    [ObservableProperty]
    public partial bool ContadorDeDinheiroLigado { get; set; }

    partial void OnContadorDeDinheiroLigadoChanged(bool value)
    {
        if (_carregando || _repo is null) return;
        _repo.DefinirContadorDeDinheiro(value);
    }

    /// <summary>Sons do aplicativo, só neste computador (como a aparência).</summary>
    [ObservableProperty]
    public partial bool SonsLigados { get; set; } = Verao.App.Tema.Sons.Ligado;

    partial void OnSonsLigadosChanged(bool value) => Verao.App.Tema.Sons.Ligado = value;

    // ------------------------------------------------- avisos do Windows (só neste computador)

    public bool AvisosTodas => Verao.App.Tema.PreferenciasDeAvisos.Nivel == Verao.Core.Modelos.NivelDeAviso.Todas;
    public bool AvisosSoMencoes => Verao.App.Tema.PreferenciasDeAvisos.Nivel == Verao.Core.Modelos.NivelDeAviso.SoMencoes;
    public bool AvisosDesligados => Verao.App.Tema.PreferenciasDeAvisos.Nivel == Verao.Core.Modelos.NivelDeAviso.Desligado;
    public bool AvisosAtivos => !AvisosDesligados;

    [RelayCommand]
    private void EscolherNivelDeAviso(string qual)
    {
        if (!Enum.TryParse<Verao.Core.Modelos.NivelDeAviso>(qual, out var nivel)) return;
        Verao.App.Tema.PreferenciasDeAvisos.Nivel = nivel;
        foreach (var n in new[] { nameof(AvisosTodas), nameof(AvisosSoMencoes), nameof(AvisosDesligados), nameof(AvisosAtivos) })
            OnPropertyChanged(n);
    }

    /// <summary>Se o aviso mostra o texto da mensagem. Desligue se a tela costuma ser vista por outras pessoas.</summary>
    [ObservableProperty]
    public partial bool AvisoMostraTexto { get; set; } = Verao.App.Tema.PreferenciasDeAvisos.MostrarTexto;

    partial void OnAvisoMostraTextoChanged(bool value) => Verao.App.Tema.PreferenciasDeAvisos.MostrarTexto = value;

    public bool TemRecado => !string.IsNullOrEmpty(Recado);
    partial void OnRecadoChanged(string value) => OnPropertyChanged(nameof(TemRecado));

    // ------------------------------------------- robô de leitura de comprovante

    /// <summary>Existe uma linha em whatsapp_escritorio_config para este
    /// escritório? Sem ela, o robô ainda não está ligado a nenhum grupo de
    /// WhatsApp — mas nomes e números já podem ser preenchidos aqui, prontos
    /// para quando alguém ligar o grupo.</summary>
    private bool _temConfigWhatsapp;

    public ObservableCollection<string> NomesVerificacao { get; } = [];
    public ObservableCollection<string> NumerosPermitidos { get; } = [];

    [ObservableProperty] public partial string NovoNomeVerificacao { get; set; } = "";
    [ObservableProperty] public partial string NovoNumeroPermitido { get; set; } = "";
    [ObservableProperty] public partial string RecadoWhatsapp { get; set; } = "";

    public bool TemRecadoWhatsapp => !string.IsNullOrEmpty(RecadoWhatsapp);
    partial void OnRecadoWhatsappChanged(string value) => OnPropertyChanged(nameof(TemRecadoWhatsapp));

    public bool SemNumerosPermitidos => NumerosPermitidos.Count == 0;

    [RelayCommand]
    private void AdicionarNomeVerificacao()
    {
        var nome = NovoNomeVerificacao.Trim();
        if (nome.Length == 0 || NomesVerificacao.Contains(nome)) return;
        NomesVerificacao.Add(nome);
        NovoNomeVerificacao = "";
    }

    [RelayCommand]
    private void RemoverNomeVerificacao(string nome) => NomesVerificacao.Remove(nome);

    [RelayCommand]
    private void AdicionarNumeroPermitido()
    {
        var numero = new string(NovoNumeroPermitido.Where(char.IsDigit).ToArray());
        if (numero.Length == 0 || NumerosPermitidos.Contains(numero)) return;
        NumerosPermitidos.Add(numero);
        NovoNumeroPermitido = "";
    }

    [RelayCommand]
    private void RemoverNumeroPermitido(string numero) => NumerosPermitidos.Remove(numero);

    public async Task SalvarWhatsappAsync()
    {
        if (_sessao?.EmpresaId is not { } id) return;
        RecadoWhatsapp = "";

        try
        {
            var corpo = new
            {
                empresa_id = id,
                nomes_verificacao = NomesVerificacao.ToArray(),
                numeros_permitidos = NumerosPermitidos.ToArray()
            };

            if (_temConfigWhatsapp)
                await _sessao.EnviarAsync<JsonArray>(
                    HttpMethod.Patch, $"/whatsapp_escritorio_config?empresa_id=eq.{id}", corpo);
            else
                await _sessao.EnviarAsync<JsonArray>(
                    HttpMethod.Post, "/whatsapp_escritorio_config", corpo);

            _temConfigWhatsapp = true;
            RecadoWhatsapp = "Salvo.";
        }
        catch (Exception erro)
        {
            RecadoWhatsapp = Recadinho(erro);
        }
    }

    // ------------------------------------------------------------------ ações

    /// <summary>Carga em andamento, para duas chamadas não se atropelarem.</summary>
    private Task? _carga;

    public Task CarregarAsync() => _carga ??= CarregarUmaVezAsync();

    private async Task CarregarUmaVezAsync()
    {
        if (_sessao?.EmpresaId is not { } id) return;

        _carregando = true;
        try
        {
            // A sessão guarda uma cópia do perfil desde a entrada. Reler aqui
            // garante que o nome e o papel mostrados são os de agora.
            await _sessao.AtualizarPerfilAsync();
            OnPropertyChanged(nameof(PodeEditarEscritorio));
            OnPropertyChanged(nameof(NaoPodeEditarEscritorio));

            var linhas = await _sessao.ObterAsync<JsonArray>($"/empresa?select=*&id=eq.{id}");
            if (linhas is [JsonObject e, ..])
            {
                Nome = Texto(e, "nome");
                Cnpj = Texto(e, "cnpj");
                EmailEmpresa = Texto(e, "email");
                Telefone = Texto(e, "telefone");
                Cep = Texto(e, "cep");
                Logradouro = Texto(e, "logradouro");
                Numero = Texto(e, "numero");
                Complemento = Texto(e, "complemento");
                Bairro = Texto(e, "bairro");
                Cidade = Texto(e, "cidade");
                Uf = Texto(e, "uf");
                Moeda = Texto(e, "moeda") is { Length: > 0 } m ? m : "BRL";
            }

            NomeUsuario = _sessao.NomeUsuario ?? "";
            OnPropertyChanged(nameof(EmailUsuario));

            ContadorDeDinheiroLigado = _repo?.ContadorDeDinheiroLigado ?? false;

            NomesVerificacao.Clear();
            NumerosPermitidos.Clear();
            var linhasWhatsapp = await _sessao.ObterAsync<JsonArray>(
                $"/whatsapp_escritorio_config?select=*&empresa_id=eq.{id}");
            if (linhasWhatsapp is [JsonObject w, ..])
            {
                _temConfigWhatsapp = true;
                foreach (var n in w["nomes_verificacao"]?.AsArray() ?? [])
                    if (n?.GetValue<string>() is { Length: > 0 } nome) NomesVerificacao.Add(nome);
                foreach (var n in w["numeros_permitidos"]?.AsArray() ?? [])
                    if (n?.GetValue<string>() is { Length: > 0 } numero) NumerosPermitidos.Add(numero);
            }
            else
            {
                _temConfigWhatsapp = false;
            }
        }
        catch (Exception erro)
        {
            Recado = Recadinho(erro);
        }
        finally
        {
            _carregando = false;
            _carga = null;
        }
    }

    public async Task SalvarAsync()
    {
        if (_sessao?.EmpresaId is not { } id || _carregando) return;
        Recado = "";

        if (Nome.Trim().Length < 2)
        {
            Recado = "O escritório precisa de um nome.";
            return;
        }

        try
        {
            if (PodeEditarEscritorio)
            {
                await _sessao.EnviarAsync<JsonArray>(HttpMethod.Patch, $"/empresa?id=eq.{id}", new
                {
                    nome = Nome.Trim(),
                    cnpj = Cnpj.Trim(),
                    email = EmailEmpresa.Trim(),
                    telefone = Telefone.Trim(),
                    cep = Cep.Trim(),
                    logradouro = Logradouro.Trim(),
                    numero = Numero.Trim(),
                    complemento = Complemento.Trim(),
                    bairro = Bairro.Trim(),
                    cidade = Cidade.Trim(),
                    uf = Uf.Trim().ToUpperInvariant(),
                    moeda = Moeda
                });
            }

            if (_sessao.Usuario is { } u && NomeUsuario.Trim().Length > 0)
            {
                await _sessao.EnviarAsync<JsonArray>(
                    HttpMethod.Patch, $"/perfil?id=eq.{u.Id}",
                    new { nome = NomeUsuario.Trim() });
            }

            await _sessao.AtualizarPerfilAsync();
            Recado = "Salvo.";
        }
        catch (Exception erro)
        {
            Recado = Recadinho(erro);
        }
    }

    public void Sair()
    {
        _sessao?.Sair();
        _aoSair?.Invoke();
    }

    private static string Texto(JsonObject o, string chave) =>
        o[chave]?.GetValue<string>() ?? "";

    private static string Recadinho(Exception e) => e is ErroServidor s
        ? s.Message
        : "Não consegui falar com o servidor. Verifique a conexão.";
}
