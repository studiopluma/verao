using System.Diagnostics;
using Avalonia.Threading;
using Verao.Data;

namespace Verao.App;

/// <summary>
/// Vigia da interface: de um em um segundo, uma linha de execução à parte pede
/// à linha da tela um recado simples e mede quanto ela demora a responder.
/// Quando a tela fica sem responder (travada), o vigia escreve no registro quanto
/// tempo durou e o que o aplicativo estava fazendo (<see cref="Registro.Atual"/>).
///
/// É a única forma de o próximo "travou" deixar prova: a própria linha da tela,
/// travada, não consegue escrever nada sobre si mesma.
/// </summary>
public static class Vigia
{
    /// <summary>Menos que isto o olho nem percebe; passou, é travamento.</summary>
    private const int LimiteMs = 1000;

    private static bool _ligado;

    public static void Iniciar()
    {
        if (_ligado) return;
        _ligado = true;

        var fio = new Thread(Rodar) { IsBackground = true, Name = "vigia-da-interface" };
        fio.Start();
    }

    private static void Rodar()
    {
        while (true)
        {
            Thread.Sleep(1000);

            try
            {
                using var respondeu = new ManualResetEventSlim();
                var pedido = Stopwatch.GetTimestamp();
                Dispatcher.UIThread.Post(respondeu.Set, DispatcherPriority.Normal);

                if (respondeu.Wait(LimiteMs)) continue;

                // Travada. Anota o que ela está fazendo ENQUANTO está travada (é
                // quando a informação é verdadeira), e o total quando destravar.
                var fazendo = Registro.Atual;
                respondeu.Wait();
                var ms = (long)Stopwatch.GetElapsedTime(pedido).TotalMilliseconds;

                Registro.Aviso("travou",
                    $"a interface ficou {ms} ms sem responder; estava fazendo: " +
                    (string.IsNullOrEmpty(fazendo) ? "(nada marcado)" : fazendo));
            }
            catch
            {
                // o vigia nunca derruba o aplicativo
            }
        }
    }
}
