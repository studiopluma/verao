using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Verao.App.Tema;

/// <summary>
/// O fundo do aplicativo: o céu da hora, o sol no arco do dia e, quando há
/// gente trabalhando, a revoada.
///
/// A regra que protege tudo isto é uma só: <b>nada se mexe onde se lê</b>.
/// O céu fica atrás de todos os cartões, e os cartões são opacos. Quem está
/// lendo uma lista de tarefas não vê nada se mover; quem levanta os olhos vê
/// que horas são sem precisar procurar um relógio.
/// </summary>
public sealed class Ceu : Control
{
    /// <summary>Quantas pessoas do escritório estão com o cronômetro correndo.</summary>
    public static readonly StyledProperty<int> QuantidadeProperty =
        AvaloniaProperty.Register<Ceu, int>(nameof(Quantidade));

    /// <summary>Hora a desenhar. Negativo (o padrão) quer dizer "a de agora".</summary>
    public static readonly StyledProperty<double> HoraProperty =
        AvaloniaProperty.Register<Ceu, double>(nameof(Hora), -1.0);

    public int Quantidade
    {
        get => GetValue(QuantidadeProperty);
        set => SetValue(QuantidadeProperty, value);
    }

    public double Hora
    {
        get => GetValue(HoraProperty);
        set => SetValue(HoraProperty, value);
    }

    static Ceu()
    {
        AffectsRender<Ceu>(QuantidadeProperty, HoraProperty);
    }

    // ------------------------------------------------------------------ céu
    // Três paradas: alto, meio, horizonte. Escolhidas para o fim de tarde
    // puxar o mesmo terracota que o aplicativo usa — o céu e a marca são a
    // mesma luz vista de dois jeitos.

    private static readonly (double H, string Alto, string Meio, string Baixo)[] Chaves =
    [
        ( 0, "#0F1524", "#1B2338", "#2A3348"),
        ( 5, "#1B2740", "#3D4463", "#7A5E70"),
        ( 7, "#3E6489", "#95A9BE", "#E8B58C"),
        (10, "#6E9AC4", "#A8C3DA", "#DCE8EF"),
        (13, "#7FB0D8", "#A9C8DF", "#E4EEF3"),
        (16, "#8FAECB", "#C3C9CE", "#F1E2D2"),
        (18, "#5E7BA6", "#B78398", "#E9A277"),
        (19, "#40527C", "#8A6480", "#DE8A63"),
        (21, "#1C2740", "#333B58", "#5B4A5E"),
        (24, "#0F1524", "#1B2338", "#2A3348"),
    ];

    private const double Nasce = 6.0, Poe = 18.5;

    private double HoraReal => Hora >= 0 ? Hora : DateTime.Now.TimeOfDay.TotalHours;

    private static (Color alto, Color meio, Color baixo) Cores(double hora)
    {
        var i = 0;
        while (i < Chaves.Length - 2 && Chaves[i + 1].H <= hora) i++;
        var (a, b) = (Chaves[i], Chaves[i + 1]);
        var t = (hora - a.H) / (b.H - a.H);
        return (Cor.Misturar(Color.Parse(a.Alto), Color.Parse(b.Alto), t),
                Cor.Misturar(Color.Parse(a.Meio), Color.Parse(b.Meio), t),
                Cor.Misturar(Color.Parse(a.Baixo), Color.Parse(b.Baixo), t));
    }

    // -------------------------------------------------------------- revoada

    private sealed class Ave
    {
        public double X, Y, V, Escala, Fase, Onda, Giro;
        public int Direcao;
    }

    private readonly List<Ave> _bando = [];
    private readonly Random _sorte = new();
    private DispatcherTimer? _quadro;
    private DateTime _ultimo = DateTime.Now;
    private double _t;

    private Ave Nova(double L, double A, bool jaEmCena)
    {
        var dir = _sorte.Next(2) == 0 ? 1 : -1;
        return new Ave
        {
            X = jaEmCena ? _sorte.NextDouble() * L
                         : dir > 0 ? -60 - _sorte.NextDouble() * L
                                   : L + 60 + _sorte.NextDouble() * L,
            Y = A * 0.10 + _sorte.NextDouble() * A * 0.34,
            V = (26 + _sorte.NextDouble() * 40) * dir,       // pixels por segundo
            Direcao = dir,
            Escala = 22 + _sorte.NextDouble() * 16,          // altura em pixels
            Fase = _sorte.NextDouble() * Math.PI * 2,
            Onda = 0.4 + _sorte.NextDouble() * 0.8,
            Giro = _sorte.NextDouble(),
        };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (MenosMovimento()) return;

        _quadro = new DispatcherTimer(TimeSpan.FromMilliseconds(33),
                                      DispatcherPriority.Background, (_, _) => Passo());
        _quadro.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _quadro?.Stop();
        _quadro = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void Passo()
    {
        var agora = DateTime.Now;
        var dt = Math.Min((agora - _ultimo).TotalSeconds, 0.2);
        _ultimo = agora;

        // Sem ninguém trabalhando não há revoada, e sem revoada não há por que
        // repintar trinta vezes por segundo. O céu sozinho muda devagar demais
        // para alguém notar antes do próximo minuto.
        if (Quantidade <= 0 && _bando.Count == 0) return;

        _t += dt;
        double L = Bounds.Width, A = Bounds.Height;
        if (L <= 0 || A <= 0) return;

        while (_bando.Count < Quantidade) _bando.Add(Nova(L, A, jaEmCena: _bando.Count == 0));

        for (var i = _bando.Count - 1; i >= 0; i--)
        {
            var p = _bando[i];
            p.X += p.V * dt;
            p.Giro += dt * 0.055;                     // a curva preguiçosa

            var saiu = p.Direcao > 0 ? p.X > L + 80 : p.X < -80;
            if (!saiu) continue;

            // Só some quem sobra: a revoada encolhe quando alguém para de
            // trabalhar, mas nunca no meio da tela.
            if (_bando.Count > Quantidade) _bando.RemoveAt(i);
            else _bando[i] = Nova(L, A, jaEmCena: false);
        }

        InvalidateVisual();
    }

    // ------------------------------------------------------------- desenho

    public override void Render(DrawingContext ctx)
    {
        double L = Bounds.Width, A = Bounds.Height;
        if (L <= 0 || A <= 0) return;

        var hora = HoraReal;
        var (alto, meio, baixo) = Cores(hora);

        ctx.FillRectangle(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(alto, 0),
                new GradientStop(meio, 0.58),
                new GradientStop(baixo, 1),
            ]
        }, new Rect(0, 0, L, A));

        DesenharSol(ctx, L, A, hora);

        foreach (var p in _bando) DesenharAve(ctx, p);
    }

    private static void DesenharSol(DrawingContext ctx, double L, double A, double hora)
    {
        var p = (hora - Nasce) / (Poe - Nasce);
        if (p is <= -0.06 or >= 1.06) return;

        // A altura do sol é um arco, não uma reta: ele sobe depressa de
        // manhã, fica alto ao meio-dia e desce depressa no fim da tarde.
        var q = Math.Clamp(p, 0, 1);
        var x = L * (0.12 + p * 0.76);
        var y = A * (0.62 - Math.Sin(q * Math.PI) * 0.50);

        var perto = Math.Clamp((p - 0.7) / 0.3, 0, 1);   // quanto mais baixo, mais laranja
        var cor = Cor.Misturar(Color.Parse("#FFF6E2"), Color.Parse("#FF9D5C"), perto);
        var centro = new Point(x, y);

        ctx.DrawEllipse(new RadialGradientBrush
        {
            Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Color.FromArgb(140, cor.R, cor.G, cor.B), 0),
                new GradientStop(Color.FromArgb(0, cor.R, cor.G, cor.B), 1),
            ]
        }, null, centro, 78, 78);

        ctx.DrawEllipse(new SolidColorBrush(cor), null, centro, 15, 15);
    }

    private void DesenharAve(DrawingContext ctx, Ave p)
    {
        // A atitude percorre a tabela em círculo: a ave vai virando enquanto
        // voa, mostrando mais e menos envergadura, e inclina para dentro da
        // curva. É esse giro que a impede de parecer um adesivo deslizando.
        var at = (int)(p.Giro * Andorinhas.Atitudes) % Andorinhas.Atitudes;
        if (at < 0) at += Andorinhas.Atitudes;

        // Duas batidas por segundo — a medida que ficou boa com trinta pixels.
        var bt = (int)((_t * 2 + p.Fase) * Andorinhas.Batidas) % Andorinhas.Batidas;
        if (bt < 0) bt += Andorinhas.Batidas;

        var g = Andorinhas.Voo[at, bt];
        var y = p.Y + Math.Sin(_t * 0.7 + p.Fase) * 9 * p.Onda;
        var k = p.Escala / 100.0;

        // As silhuetas apontam para a esquerda; quem vai para a direita é
        // espelhado. O sinal do X é que faz isso — daí o -Direcao.
        var m = Matrix.CreateScale(-p.Direcao * k, k) * Matrix.CreateTranslation(p.X, y);

        // Quem é menor está mais longe, e o que está longe some no céu.
        var tinta = Color.FromArgb((byte)(70 + (p.Escala - 22) / 16 * 110), 28, 24, 22);

        using (ctx.PushTransform(m))
            ctx.DrawGeometry(new SolidColorBrush(tinta), null, g);
    }

    // ------------------------------------------------- preferência do sistema

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint acao, uint param, ref bool valor, uint aviso);

    private const uint AnimacaoNaAreaDoCliente = 0x1042;

    /// <summary>
    /// Quem pediu ao Windows para reduzir animações não ganha revoada. É uma
    /// preferência de acessibilidade de verdade — enjoo, epilepsia
    /// fotossensível, dificuldade de concentração — e não uma questão de
    /// gosto. O céu e o sol continuam: eles não se mexem.
    /// </summary>
    private static bool MenosMovimento()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            var permitido = true;
            return SystemParametersInfo(AnimacaoNaAreaDoCliente, 0, ref permitido, 0) && !permitido;
        }
        catch { return false; }
    }
}
