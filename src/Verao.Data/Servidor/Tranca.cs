using System.Text.Json.Nodes;

namespace Verao.Data.Servidor;

/// <summary>
/// Garante que só uma pessoa por vez edite a mesma ficha.
///
/// Sem isso, dois editando a mesma tarefa terminam com o último a salvar
/// apagando o trabalho do primeiro — e nenhum dos dois fica sabendo.
///
/// Quem pega a ficha renova a cada 30 segundos; o servidor solta em 90. Esse
/// prazo existe porque o aplicativo pode fechar sozinho, a máquina pode
/// hibernar e a pessoa pode almoçar com a tela aberta. Trava que não vence
/// deixa a tarefa presa para sempre e ninguém descobre por quê.
/// </summary>
public sealed class Tranca(Sessao sessao) : IDisposable
{
    private static readonly TimeSpan Renovacao = TimeSpan.FromSeconds(30);

    private CancellationTokenSource? _renovando;

    /// <summary>Qual ficha está na mão, quando há alguma.</summary>
    public (string Tabela, Guid Linha)? Minha { get; private set; }

    /// <summary>
    /// Pede a ficha. Devolve nulo quando conseguiu, ou o nome de quem está com
    /// ela. Enquanto a ficha for sua, ela é renovada sozinha.
    /// </summary>
    public async Task<string?> PegarAsync(string tabela, Guid linha,
                                          CancellationToken ct = default)
    {
        await SoltarAsync(ct);

        string dono;
        try
        {
            dono = await sessao.RpcAsync<string>(
                "travar", new { p_tabela = tabela, p_linha = linha }, ct);
        }
        catch (ErroServidor)
        {
            // Sem servidor não dá para saber quem está com a ficha. Travar
            // por precaução deixaria a pessoa sem trabalhar por causa de uma
            // oscilação de rede; o risco de dois editando é menor que esse.
            return null;
        }

        if (dono.Length > 0)
            return dono;

        Minha = (tabela, linha);
        Renovar();
        return null;
    }

    /// <summary>Devolve a ficha. Chamar sem ter nenhuma não faz nada.</summary>
    public async Task SoltarAsync(CancellationToken ct = default)
    {
        if (Minha is not { } minha) return;

        Minha = null;
        Parar();

        try
        {
            await sessao.RpcAsync<object?>(
                "soltar", new { p_tabela = minha.Tabela, p_linha = minha.Linha }, ct);
        }
        catch (ErroServidor)
        {
            // Não conseguir avisar não é grave: a trava vence em 90 segundos.
        }
    }

    private void Renovar()
    {
        Parar();
        _renovando = new CancellationTokenSource();
        var ct = _renovando.Token;

        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested && Minha is { } minha)
            {
                try { await Task.Delay(Renovacao, ct); }
                catch (OperationCanceledException) { return; }

                if (ct.IsCancellationRequested || Minha is null) return;

                try
                {
                    await sessao.RpcAsync<string>(
                        "travar", new { p_tabela = minha.Tabela, p_linha = minha.Linha }, ct);
                }
                catch (Exception ex_)
                {
                    global::Verao.Data.Registro.Erro("Tranca", ex_);
                    // A próxima volta tenta de novo. Se a rede não voltar a
                    // tempo, a trava vence e outra pessoa assume — que é o
                    // comportamento certo para quem sumiu.
                }
            }
        }, ct);
    }

    private void Parar()
    {
        _renovando?.Cancel();
        _renovando?.Dispose();
        _renovando = null;
    }

    /// <summary>
    /// Quem está com cada ficha, agora. A tela usa para marcar as linhas da
    /// lista sem perguntar uma por uma.
    /// </summary>
    public async Task<Dictionary<(string, Guid), string>> LerTodasAsync(
        CancellationToken ct = default)
    {
        var mapa = new Dictionary<(string, Guid), string>();

        try
        {
            var linhas = await sessao.ObterAsync<JsonArray>(
                "/bloqueio?select=tabela,linha_id,nome,usuario_id", ct);

            var eu = sessao.Usuario?.Id;

            foreach (var b in linhas?.OfType<JsonObject>() ?? [])
            {
                var tabela = b["tabela"]?.GetValue<string>();
                var linhaId = b["linha_id"]?.GetValue<string>();
                var dono = b["usuario_id"]?.GetValue<string>();

                if (tabela is null || linhaId is null || !Guid.TryParse(linhaId, out var id))
                    continue;

                // A própria ficha não é bloqueio: é só onde eu estou.
                if (eu is { } meu && Guid.TryParse(dono, out var q) && q == meu)
                    continue;

                mapa[(tabela, id)] = b["nome"]?.GetValue<string>() ?? "outra pessoa";
            }
        }
        catch (ErroServidor)
        {
            // Sem servidor, ninguém aparece travado — o mesmo critério de
            // PegarAsync: oscilação de rede não pode impedir de trabalhar.
        }

        return mapa;
    }

    public void Dispose()
    {
        Parar();

        // Devolver na saída é cortesia com quem fica: sem isto, a ficha
        // continuaria presa por até 90 segundos depois de fechar o aplicativo.
        if (Minha is { } minha)
        {
            Minha = null;
            try
            {
                sessao.RpcAsync<object?>("soltar",
                    new { p_tabela = minha.Tabela, p_linha = minha.Linha })
                      .Wait(TimeSpan.FromSeconds(2));
            }
            catch { /* vence sozinha */ }
        }
    }
}
