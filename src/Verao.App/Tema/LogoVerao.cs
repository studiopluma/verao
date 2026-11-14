using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;

namespace Verao.App.Tema;

/// <summary>
/// A logo do Verão (disco amarelo + dois traços) desenhada por código, a partir do
/// <c>Assets/logo-verao.svg</c>. O Avalonia não desenha SVG sem um pacote a mais, e o SVG usa
/// filtros de sombra que ele também não entende; então a arte é a transcrição do desenho, e
/// quem mudar a logo muda aqui junto com a função <c>ArteDaLogo</c> da <c>.previa</c>.
///
/// As cores são as da própria logo, não do tema: o traço (#AF5141) e o disco (#E1A55D) são a
/// identidade e não acompanham a hora do dia. Por isso ela vai sobre o fundo da janela, nunca
/// sobre o terracota da marca (contraste 1,03: só o disco apareceria).
/// </summary>
public sealed class LogoVerao : Viewbox
{
    private static readonly Color Traco = Color.Parse("#AF5141");
    private static readonly Color Sol = Color.Parse("#E1A55D");

    public LogoVerao()
    {
        Child = Arte();
    }

    private static Avalonia.Controls.Shapes.Path Curva(string dados) => new()
    {
        Data = Geometry.Parse(dados),
        Stroke = new SolidColorBrush(Traco),
        StrokeThickness = 6,
        StrokeLineCap = PenLineCap.Round,
        StrokeJoin = PenLineJoin.Round
    };

    private static Canvas Arte()
    {
        var tracos = new Canvas { Width = 160, Height = 160 };
        tracos.Children.Add(Curva("M136.35,48.73c-.52-.03-1.03-.06-1.55-.07-6.08-.2-11.99.53-17.59,2.07-23.57,6.48-41.56,27.27-43.31,53.03-.19,2.84-.18,5.65.03,8.4"));
        tracos.Children.Add(Curva("M47.14,82.12c15.52,1.05,27.26,14.49,26.21,30.01"));
        tracos.Effect = new DropShadowEffect { OffsetX = 10, OffsetY = 5, BlurRadius = 8, Color = Colors.Black, Opacity = 0.3 };

        var disco = new Ellipse
        {
            Width = 101.68, Height = 101.68,
            Fill = new SolidColorBrush(Sol),
            Stroke = new SolidColorBrush(Traco),
            StrokeThickness = 5
        };
        Canvas.SetLeft(disco, 74.49 - 50.84);
        Canvas.SetTop(disco, 80 - 50.84);

        var arte = new Canvas { Width = 160, Height = 160 };
        arte.Children.Add(disco);
        arte.Children.Add(tracos);
        return arte;
    }
}
