using Verao.Data.Servidor;

namespace Verao.App.Tutoriais;

/// <summary>
/// Decide quando o cartão de tutorial de uma tela aparece sozinho, e guarda o "já vi".
///
/// Regras (PLANO-1.0, seção 10):
///  * aparece na primeira vez que a pessoa abre a tela;
///  * aparece de novo SÓ quando a versão do tutorial sobe (vale também para quem já usava o
///    aplicativo antes dos tutoriais: ninguém tem linha no servidor, então todos veem uma vez);
///  * "Entendi, não mostrar de novo" grava no servidor (servidor/51), por pessoa;
///  * "Agora não" só esconde até o aplicativo ser aberto de novo (nada é gravado).
///
/// <b>Na dúvida, fica quieto.</b> Se não deu para saber o que a pessoa já viu (servidor sem a
/// tabela, rede), nada aparece sozinho: mostrar tudo de novo a cada falha seria pior do que
/// não mostrar. O botão "?" continua funcionando, que é a escolha explícita da pessoa.
///
/// Não depende da sessão de verdade: recebe as duas chamadas ao servidor, e por isso é
/// testável sem rede.
/// </summary>
public sealed class ServicoTutorial
{
    private readonly Func<CancellationToken, Task<IReadOnlyList<TutorialVisto>>> _listar;
    private readonly Func<string, int, CancellationToken, Task> _marcar;

    /// <summary>Tela → versão vista. Nulo enquanto não se sabe (ainda não carregou, ou falhou).</summary>
    private Dictionary<string, int>? _vistos;

    /// <summary>O que a pessoa marcou nesta execução, saiba-se ou não o que o servidor tem.</summary>
    private readonly Dictionary<string, int> _marcadosAgora = [];

    private readonly HashSet<string> _adiados = [];

    public ServicoTutorial(Func<CancellationToken, Task<IReadOnlyList<TutorialVisto>>> listar,
                           Func<string, int, CancellationToken, Task> marcar)
    {
        _listar = listar;
        _marcar = marcar;
    }

    /// <summary>Monta o serviço sobre a sessão de verdade.</summary>
    public static ServicoTutorial Da(Sessao sessao) => new(
        async ct => await sessao.ListarTutoriaisVistosAsync(ct),
        (tela, versao, ct) => sessao.MarcarTutorialVistoAsync(tela, versao, ct));

    /// <summary>Já se sabe o que a pessoa viu?</summary>
    public bool Carregado => _vistos is not null;

    public async Task CarregarAsync(CancellationToken ct = default)
    {
        try
        {
            var linhas = await _listar(ct);
            var novo = new Dictionary<string, int>();
            foreach (var l in linhas)
                novo[l.Tela] = Math.Max(novo.GetValueOrDefault(l.Tela), l.Versao);

            _vistos = novo;
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("ServicoTutorial", ex_);
            _vistos = null;   // não sei: fico quieto
        }
    }

    /// <summary>O cartão deve aparecer sozinho nesta tela agora?</summary>
    public bool DeveMostrar(Tutorial t) =>
        _vistos is not null
        && !_adiados.Contains(t.Chave)
        && Math.Max(_vistos.GetValueOrDefault(t.Chave), _marcadosAgora.GetValueOrDefault(t.Chave)) < t.Versao;

    /// <summary>"Agora não": esconde até o aplicativo reabrir. Não grava nada.</summary>
    public void Adiar(Tutorial t) => _adiados.Add(t.Chave);

    /// <summary>
    /// "Entendi, não mostrar de novo". Vale já (na memória); o servidor é avisado em seguida.
    /// Se o servidor não responder, a marca fica só nesta execução e o cartão volta numa
    /// próxima abertura: incômodo pequeno, e nunca perde nada de ninguém.
    /// </summary>
    public async Task MarcarVistoAsync(Tutorial t, CancellationToken ct = default)
    {
        _marcadosAgora[t.Chave] = Math.Max(_marcadosAgora.GetValueOrDefault(t.Chave), t.Versao);

        try
        {
            await _marcar(t.Chave, t.Versao, ct);
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("ServicoTutorial", ex_);
        }
    }
}
