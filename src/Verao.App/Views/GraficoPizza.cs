using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Verao.App.Tema;
using Verao.Core.Modelos;

namespace Verao.App.Views;

/// <summary>O que a pizza mede: dinheiro (Financeiro) ou horas (Tempo).</summary>
public enum UnidadeDaPizza { Dinheiro, Horas }

/// <summary>
/// Um recorte repartido em fatias, numa rosca com o total no meio: as saídas
/// por categoria (Financeiro) ou as horas por tarefa (Tempo). Desenhada à mão,
/// pelas mesmas razões do <see cref="GraficoFluxo"/>. Ao apontar para uma
/// fatia, ela salta um pouco para fora e um rótulo diz o nome, o valor e a
/// parte do total.
/// </summary>
public sealed class GraficoPizza : Control
{
    public static readonly StyledProperty<IReadOnlyList<FatiaDeCategoria>?> FatiasProperty =
        AvaloniaProperty.Register<GraficoPizza, IReadOnlyList<FatiaDeCategoria>?>(nameof(Fatias));

    public static readonly StyledProperty<string> TotalTextoProperty =
        AvaloniaProperty.Register<GraficoPizza, string>(nameof(TotalTexto), "");

    public static readonly StyledProperty<string> RotuloProperty =
        AvaloniaProperty.Register<GraficoPizza, string>(nameof(Rotulo), "SAÍDAS");

    public static readonly StyledProperty<string> TextoVazioProperty =
        AvaloniaProperty.Register<GraficoPizza, string>(nameof(TextoVazio), "Sem saídas neste período.");

    public static readonly StyledProperty<UnidadeDaPizza> UnidadeProperty =
        AvaloniaProperty.Register<GraficoPizza, UnidadeDaPizza>(nameof(Unidade));

    /// <summary>A palavra pequena acima do total, no meio da rosca.</summary>
    public string Rotulo
    {
        get => GetValue(RotuloProperty);
        set => SetValue(RotuloProperty, value);
    }

    /// <summary>O que se diz quando não há fatia nenhuma.</summary>
    public string TextoVazio
    {
        get => GetValue(TextoVazioProperty);
        set => SetValue(TextoVazioProperty, value);
    }

    /// <summary>Como o valor de cada fatia é escrito no rótulo: em reais ou em horas.</summary>
    public UnidadeDaPizza Unidade
    {
        get => GetValue(UnidadeProperty);
        set => SetValue(UnidadeProperty, value);
    }

    public IReadOnlyList<FatiaDeCategoria>? Fatias
    {
        get => GetValue(FatiasProperty);
        set => SetValue(FatiasProperty, value);
    }

    /// <summary>O total das saídas, escrito no meio da rosca.</summary>
    public string TotalTexto
    {
        get => GetValue(TotalTextoProperty);
        set => SetValue(TotalTextoProperty, value);
    }

    static GraficoPizza()
    {
        AffectsRender<GraficoPizza>(FatiasProperty, TotalTextoProperty, RotuloProperty, TextoVazioProperty, UnidadeProperty);
        FatiasProperty.Changed.AddClassHandler<GraficoPizza>((g, _) => g._sobre = -1);
    }

    private static readonly Typeface Fonte =
        new(FontFamily.Parse("avares://Verao/Assets/Fonts#Lexend"));

    private int _sobre = -1;
    private Point _ponteiro;

    public GraficoPizza()
    {
        ClipToBounds = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Luz.Mudou += LuzMudou;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Luz.Mudou -= LuzMudou;
        base.OnDetachedFromVisualTree(e);
    }

    private void LuzMudou() => Dispatcher.UIThread.Post(InvalidateVisual);

    // ---------------------------------------------------------------- geometria

    private (Point Centro, double Fora, double Dentro) Medir()
    {
        var fora = Math.Max(10, Math.Min(Bounds.Width, Bounds.Height) / 2 - 8);
        return (new Point(Bounds.Width / 2, Bounds.Height / 2), fora, fora * 0.62);
    }

    /// <summary>Ângulo, em radianos, de cada fatia: começa no alto e anda no sentido do relógio.</summary>
    private static List<(double Inicio, double Fim)> Angulos(IReadOnlyList<FatiaDeCategoria> fatias)
    {
        var total = fatias.Sum(f => f.Valor);
        var lista = new List<(double, double)>(fatias.Count);
        var a = -Math.PI / 2;

        foreach (var f in fatias)
        {
            var varredura = f.Valor / total * Math.PI * 2;
            lista.Add((a, a + varredura));
            a += varredura;
        }

        return lista;
    }

    // ---------------------------------------------------------------- desenho

    public override void Render(DrawingContext ctx)
    {
        base.Render(ctx);
        ctx.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));

        var fatias = Fatias;
        if (fatias is null || fatias.Count == 0)
        {
            var vazio = Texto(TextoVazio, 12.5, Cor("Texto3"));
            ctx.DrawText(vazio, new Point((Bounds.Width - vazio.Width) / 2, (Bounds.Height - vazio.Height) / 2));
            return;
        }

        var (centro, fora, dentro) = Medir();
        var angulos = Angulos(fatias);
        var separacao = new Pen(Cor("Superficie"), 2);

        for (var i = 0; i < fatias.Count; i++)
        {
            var salto = i == _sobre ? 4 : 0;
            Desenhar(ctx, centro, fora + salto, dentro, angulos[i].Inicio, angulos[i].Fim,
                     CorDe(fatias[i].Cor), separacao);
        }

        DesenharCentro(ctx, centro);

        if (_sobre >= 0 && _sobre < fatias.Count)
            DesenharRotulo(ctx, fatias[_sobre]);
    }

    private static void Desenhar(DrawingContext ctx, Point c, double fora, double dentro,
                                 double a0, double a1, IBrush cor, Pen separacao)
    {
        // Uma fatia só ocupa a volta inteira, e um arco de 360° não tem como
        // ser traçado de um ponto a ele mesmo: vira um anel.
        if (a1 - a0 >= Math.PI * 2 - 1e-6)
        {
            var meio = (fora + dentro) / 2;
            ctx.DrawEllipse(null, new Pen(cor, fora - dentro), c, meio, meio);
            return;
        }

        Point P(double a, double r) => new(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
        var grande = a1 - a0 > Math.PI;

        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(P(a0, fora), true);
            g.ArcTo(P(a1, fora), new Size(fora, fora), 0, grande, SweepDirection.Clockwise);
            g.LineTo(P(a1, dentro));
            g.ArcTo(P(a0, dentro), new Size(dentro, dentro), 0, grande, SweepDirection.CounterClockwise);
            g.EndFigure(true);
        }

        ctx.DrawGeometry(cor, separacao, geo);
    }

    private void DesenharCentro(DrawingContext ctx, Point c)
    {
        var rotulo = Texto(Rotulo, 10, Cor("Texto3"), FontWeight.Medium);
        var total = Texto(TotalTexto, 13.5, Cor("Texto"), FontWeight.SemiBold);

        ctx.DrawText(rotulo, new Point(c.X - rotulo.Width / 2, c.Y - rotulo.Height - 1));
        ctx.DrawText(total, new Point(c.X - total.Width / 2, c.Y + 1));
    }

    private void DesenharRotulo(DrawingContext ctx, FatiaDeCategoria f)
    {
        var titulo = Texto(f.Nome, 11.5, Cor("Texto"), FontWeight.SemiBold);
        var valor = Texto($"{ValorTexto(f.Valor)} · {Numeros.ComVirgula(f.Percentual * 100, 1)}%",
                          11, Cor("Texto2"));

        var largura = Math.Max(titulo.Width, valor.Width) + 24;
        var altura = titulo.Height + valor.Height + 18;
        var x = _ponteiro.X + 14 + largura > Bounds.Width ? _ponteiro.X - 14 - largura : _ponteiro.X + 14;
        var y = Math.Clamp(_ponteiro.Y - altura / 2, 4, Math.Max(4, Bounds.Height - altura - 4));
        x = Math.Max(4, x);

        ctx.DrawRectangle(Cor("Superficie"), new Pen(Cor("Linha"), 1), new Rect(x, y, largura, altura), 8, 8);
        ctx.DrawText(titulo, new Point(x + 12, y + 8));
        ctx.DrawText(valor, new Point(x + 12, y + 10 + titulo.Height));
    }

    // ---------------------------------------------------------------- ponteiro

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        var fatias = Fatias;
        if (fatias is null || fatias.Count == 0) return;

        _ponteiro = e.GetPosition(this);
        var (c, fora, dentro) = Medir();
        var dx = _ponteiro.X - c.X;
        var dy = _ponteiro.Y - c.Y;
        var raio = Math.Sqrt(dx * dx + dy * dy);

        var novo = -1;
        if (raio >= dentro && raio <= fora + 6)
        {
            // Mesmo ponto de partida do desenho: o alto, andando no sentido do relógio.
            var a = Math.Atan2(dy, dx);
            if (a < -Math.PI / 2) a += Math.PI * 2;

            var angulos = Angulos(fatias);
            for (var i = 0; i < angulos.Count; i++)
                if (a >= angulos[i].Inicio && a < angulos[i].Fim) { novo = i; break; }
        }

        if (novo != _sobre || novo >= 0)
        {
            _sobre = novo;
            InvalidateVisual();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_sobre < 0) return;
        _sobre = -1;
        InvalidateVisual();
    }

    // ---------------------------------------------------------------- apoio

    /// <summary>
    /// A cor guardada (um número da lista, ou uma personalizada) como pincel
    /// da hora. Zero é "sem categoria" / "sem cor": um cinza neutro.
    /// </summary>
    public static IBrush CorDe(int cor) => CoresDaHora.Pincel(cor);

    /// <summary>"R$ 1.200,00" ou "2h 15min", conforme o que a pizza mede.</summary>
    public string ValorTexto(double valor) =>
        Unidade == UnidadeDaPizza.Horas
            ? RegistroTempo.Formatar(TimeSpan.FromHours(valor))
            : Numeros.FormatarMoeda(valor);

    private static FormattedText Texto(string texto, double tamanho, IBrush cor,
        FontWeight peso = FontWeight.Normal) =>
        new(texto, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(Fonte.FontFamily, FontStyle.Normal, peso), tamanho, cor);

    private static IBrush Cor(string chave) =>
        Application.Current?.Resources[chave] as IBrush ?? Brushes.Gray;
}

/// <summary>
/// O quadradinho de cor de uma categoria, na legenda e na lista. É um controle
/// desenhado, e não um Border com Background, porque a cor da categoria muda
/// com a hora do dia e a chave dela ("Cat3") não é fixa na tela.
/// </summary>
public sealed class AmostraDeCategoria : Control
{
    public static readonly StyledProperty<int> CorProperty =
        AvaloniaProperty.Register<AmostraDeCategoria, int>(nameof(Cor));

    public int Cor
    {
        get => GetValue(CorProperty);
        set => SetValue(CorProperty, value);
    }

    static AmostraDeCategoria()
    {
        AffectsRender<AmostraDeCategoria>(CorProperty);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Luz.Mudou += LuzMudou;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Luz.Mudou -= LuzMudou;
        base.OnDetachedFromVisualTree(e);
    }

    private void LuzMudou() => Dispatcher.UIThread.Post(InvalidateVisual);

    public override void Render(DrawingContext ctx)
    {
        base.Render(ctx);
        ctx.DrawRectangle(GraficoPizza.CorDe(Cor), null, new Rect(Bounds.Size), 3, 3);
    }
}
