using System.Text.Json.Nodes;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.App.Tema;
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
    private readonly Action? _aoSair;

    /// <summary>Enquanto carrega, não se grava — senão o vazio inicial iria junto.</summary>
    private bool _carregando;

    public ConfiguracoesViewModel() { }

    public ConfiguracoesViewModel(Sessao sessao, Action? aoSair = null)
    {
        _sessao = sessao;
        _aoSair = aoSair;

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

    public bool TemRecado => !string.IsNullOrEmpty(Recado);
    partial void OnRecadoChanged(string value) => OnPropertyChanged(nameof(TemRecado));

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
