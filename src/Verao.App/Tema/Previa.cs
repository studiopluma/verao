using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Verao.Data;

namespace Verao.App.Tema;

/// <summary>
/// O aplicativo se fotografando.
///
/// Existe porque conferir cor no olho, na tela em que se programou, não é
/// conferir: o modo noite só aparece à noite, e ninguém vai ficar acordado até
/// as três para ver se sobrou um campo branco. Aqui a mesma tela sai nas
/// quatro horas, no mesmo tamanho, sem cursor e sem barra de tarefas — as
/// quatro imagens lado a lado mostram num segundo o que passaria semanas
/// despercebido.
///
/// Isto também resolve um problema prático: a captura do Windows não pega
/// janela de processo elevado, e um recorte manual nunca sai do mesmo
/// tamanho duas vezes.
/// </summary>
public static class Previa
{
    private static readonly Momento[] Horas =
        [Momento.Manha, Momento.Tarde, Momento.Anoitecer, Momento.Noite];

    public static string Pasta => Path.Combine(PastaDoAplicativo.Raiz(), "previa");

    /// <summary>
    /// Fotografa a janela como ela está agora, uma vez por momento do dia.
    /// Devolve quantas imagens saíram.
    /// </summary>
    public static async Task<int> GerarAsync(Window janela)
    {
        Directory.CreateDirectory(Pasta);

        var antes = Luz.Escolha;
        var carimbo = DateTime.Now.ToString("yyyy-MM-dd-HHmm");
        var largura = (int)Math.Round(janela.Bounds.Width);
        var altura = (int)Math.Round(janela.Bounds.Height);
        if (largura <= 0 || altura <= 0) return 0;

        var feitas = 0;
        try
        {
            foreach (var momento in Horas)
            {
                Luz.Escolha = momento;

                // A troca de cor só chega na tela depois de o layout rodar.
                // Sem esta espera, as quatro imagens sairiam iguais — com a
                // paleta anterior, porque a foto aconteceria antes da tinta.
                await Task.Yield();
                Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
                await Task.Delay(120);

                using var alvo = new RenderTargetBitmap(
                    new PixelSize(largura, altura), new Vector(96, 96));
                alvo.Render(janela);

                var nome = $"{carimbo}-{momento.ToString().ToLowerInvariant()}.png";
                alvo.Save(Path.Combine(Pasta, nome), PngBitmapEncoderOptions.Default);
                feitas++;
            }
        }
        finally
        {
            // A preferência da pessoa volta ao que era, mesmo se algo falhar
            // no meio: a prévia é para conferir, não para mudar o aplicativo.
            Luz.Escolha = antes;
        }

        return feitas;
    }
}
