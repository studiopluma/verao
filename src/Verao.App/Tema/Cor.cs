using Avalonia.Media;

namespace Verao.App.Tema;

/// <summary>
/// A conta de contraste do WCAG 2.1, e o suficiente de manipulação de cor
/// para a paleta se derivar sozinha.
///
/// Isto existe para que nenhuma cor do Verão seja escolhida no olho. A cor
/// de partida é escolhida no olho — o matiz, o quanto ela é quente, a hora
/// em que ela aparece. O quanto ela precisa escurecer para o texto por cima
/// continuar legível é conta, e conta é aqui.
/// </summary>
internal static class Cor
{
    /// <summary>Luminância relativa, na definição do WCAG.</summary>
    public static double Luz(Color c)
    {
        static double Canal(byte v)
        {
            var x = v / 255.0;
            return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Canal(c.R) + 0.7152 * Canal(c.G) + 0.0722 * Canal(c.B);
    }

    /// <summary>Razão de contraste entre duas cores. Vai de 1 a 21.</summary>
    public static double Contraste(Color a, Color b)
    {
        double la = Luz(a), lb = Luz(b);
        if (la < lb) (la, lb) = (lb, la);
        return (la + 0.05) / (lb + 0.05);
    }

    public static Color Misturar(Color a, Color b, double t)
    {
        static byte M(byte x, byte y, double t) =>
            (byte)Math.Clamp(Math.Round(x + (y - x) * t), 0, 255);
        return Color.FromRgb(M(a.R, b.R, t), M(a.G, b.G, t), M(a.B, b.B, t));
    }

    /// <summary>
    /// Move a cor no eixo da luminosidade até o contraste contra <paramref name="fundo"/>
    /// alcançar o alvo. Matiz e saturação não mudam: o resultado ainda é a
    /// mesma cor, só mais clara ou mais escura.
    ///
    /// É este passo que garante que o aplicativo não tenha um único texto
    /// ilegível em nenhuma hora do dia — e que ele o garanta por construção,
    /// não por alguém ter conferido uma vez.
    /// </summary>
    public static Color Ajustar(Color cor, Color fundo, double alvo, bool escurecer)
    {
        var (h, l, s) = ParaHls(cor);
        var passo = escurecer ? -0.004 : 0.004;

        for (var i = 0; i < 260; i++)
        {
            var c = DeHls(h, l, s);
            if (Contraste(c, fundo) >= alvo) return c;
            l += passo;
            if (l is < 0 or > 1) break;
        }
        return escurecer ? Colors.Black : Colors.White;
    }

    /// <summary>
    /// Empurra a cor para longe do texto que vai por cima dela. No claro isso
    /// quer dizer escurecer (o texto é branco); no escuro, clarear.
    /// </summary>
    public static Color Afastar(Color cor, Color texto, double alvo, bool escuro) =>
        Ajustar(cor, texto, alvo, escurecer: !escuro);

    // ---------------------------------------------------------------- HLS
    // A conversão está aqui em vez de vir pronta porque o .NET não traz uma,
    // e porque o que interessa é só o L: é nele que se anda.

    private static (double h, double l, double s) ParaHls(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2, h = 0, s = 0;

        if (max - min > 1e-9)
        {
            var d = max - min;
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h /= 6;
        }
        return (h, l, s);
    }

    private static Color DeHls(double h, double l, double s)
    {
        if (s <= 1e-9)
        {
            var v = (byte)Math.Clamp(Math.Round(l * 255), 0, 255);
            return Color.FromRgb(v, v, v);
        }

        double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;

        static double Canal(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            if (t < 1.0 / 6) return p + (q - p) * 6 * t;
            if (t < 1.0 / 2) return q;
            if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
            return p;
        }

        static byte B(double v) => (byte)Math.Clamp(Math.Round(v * 255), 0, 255);
        return Color.FromRgb(B(Canal(p, q, h + 1.0 / 3)), B(Canal(p, q, h)), B(Canal(p, q, h - 1.0 / 3)));
    }
}
