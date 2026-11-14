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

/// <summary>
/// Uma pessoa trabalhando agora, como o céu a enxerga: <see cref="Chave"/> diz quem
/// é (e é o que mantém a mesma ave de pé), <see cref="Rotulo"/> é o que aparece ao
/// apontar o mouse (nome e tarefa de agora).
/// </summary>
public sealed record PessoaNoCeu(string Chave, string Rotulo);

public sealed class Ceu : Control
{
    /// <summary>Quem está com o cronômetro correndo. Uma andorinha por pessoa.</summary>
    public static readonly StyledProperty<IReadOnlyList<PessoaNoCeu>?> PessoasProperty =
        AvaloniaProperty.Register<Ceu, IReadOnlyList<PessoaNoCeu>?>(nameof(Pessoas));

    /// <summary>
    /// Altura da faixa de voo, no topo. As aves não passeiam pela tela toda:
    /// abaixo desta faixa começam os cartões, que são opacos, e uma andorinha
    /// que some atrás de uma caixa parece defeito, não pássaro.
    /// </summary>
    public static readonly StyledProperty<double> FaixaProperty =
        AvaloniaProperty.Register<Ceu, double>(nameof(Faixa), 42.0);

    /// <summary>Hora a desenhar. Negativo (o padrão) quer dizer "a de agora".</summary>
    public static readonly StyledProperty<double> HoraProperty =
        AvaloniaProperty.Register<Ceu, double>(nameof(Hora), -1.0);

    public IReadOnlyList<PessoaNoCeu>? Pessoas
    {
        get => GetValue(PessoasProperty);
        set => SetValue(PessoasProperty, value);
    }

    public double Faixa
    {
        get => GetValue(FaixaProperty);
        set => SetValue(FaixaProperty, value);
    }

    private int Quantidade => Pessoas?.Count ?? 0;

    public double Hora
    {
        get => GetValue(HoraProperty);
        set => SetValue(HoraProperty, value);
    }

    static Ceu()
    {
        AffectsRender<Ceu>(PessoasProperty, HoraProperty, FaixaProperty);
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

    // Os mesmos limites da paleta, e não números próprios. Antes eram 6h00 e
    // 18h30 aqui contra 6h12 e 19h36 lá: das 18h30 às 19h36 o aplicativo ficava
    // claro com o céu já sem sol, mais de uma hora por dia.
    private const double Nasce = Sol.Aurora, Poe = Sol.Crepusculo;

    /// <summary>
    /// A hora a desenhar. Sai da <see cref="Luz"/>, e não do relógio do
    /// sistema: quem travou a aparência em "noite" tem de ver o céu da noite,
    /// não o céu de agora com as cores da noite por cima.
    /// </summary>
    private double HoraReal => Hora >= 0 ? Hora : Luz.HoraMostrada;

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

        /// <summary>Quem é a ave: a pessoa. Não muda enquanto ela trabalha.</summary>
        public string Chave = "";

        /// <summary>O texto ao apontar o mouse. Muda quando a pessoa troca de tarefa.</summary>
        public string Rotulo = "";
    }

    private readonly List<Ave> _bando = [];
    private readonly Random _sorte = new();
    private DispatcherTimer? _quadro;
    private DateTime _ultimo = DateTime.Now;
    private double _t;

    private Ave Nova(double L, PessoaNoCeu pessoa, bool jaEmCena)
    {
        var dir = _sorte.Next(2) == 0 ? 1 : -1;
        var faixa = Math.Max(24, Faixa);

        // A ave que volta espera pouco atrás da borda. Antes ela nascia a até
        // uma tela inteira de distância: com duas pessoas trabalhando o céu
        // ficava vazio por um tempo bobo e a revoada parecia ter ido embora.
        var espera = 80 + _sorte.NextDouble() * 140;

        return new Ave
        {
            Chave = pessoa.Chave,
            Rotulo = pessoa.Rotulo,
            X = jaEmCena ? _sorte.NextDouble() * L
                         : dir > 0 ? -espera
                                   : L + espera,
            // Fica no meio da faixa: a ondulação a leva para cima e para
            // baixo, e o que sobra de margem impede a asa de cortar na borda.
            Y = faixa * (0.42 + _sorte.NextDouble() * 0.16),
            V = (26 + _sorte.NextDouble() * 40) * dir,        // pixels por segundo
            Direcao = dir,
            // A caixa da silhueta é medida na faixa, não em pixels soltos:
            // encolher a faixa encolhe o bando junto, sem número mágico novo.
            Escala = faixa * (0.85 + _sorte.NextDouble() * 0.55),
            Fase = _sorte.NextDouble() * Math.PI * 2,
            Onda = 0.4 + _sorte.NextDouble() * 0.8,
            Giro = _sorte.NextDouble(),
        };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Luz.Mudou += LuzMudou;

        if (MenosMovimento()) return;

        _quadro = new DispatcherTimer(TimeSpan.FromMilliseconds(33),
                                      DispatcherPriority.Background, (_, _) => Passo());
        _quadro.Start();
    }

    /// <summary>
    /// O céu não é pintado por DynamicResource: ele desenha as próprias cores,
    /// então precisa ser avisado quando a luz muda. Sem isto, trocar o momento
    /// em Configurações mudava os cartões e deixava o céu na hora anterior.
    /// </summary>
    private void LuzMudou() => Dispatcher.UIThread.Post(InvalidateVisual);

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Luz.Mudou -= LuzMudou;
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

        var gente = Pessoas ?? [];

        // Cada ave é uma pessoa, e continua sendo a mesma pessoa enquanto
        // estiver voando. Quem entrou na lista ganha uma; quem saiu perde a
        // dela — mas só quando ela chega na borda, nunca no meio da tela.
        //
        // A ave é identificada pela PESSOA, e não pelo texto que aparece ao apontar.
        // Quem troca de tarefa continua com a mesma ave: só o rótulo muda. Antes a
        // identidade era "nome · tarefa", e a troca criava uma ave nova enquanto a
        // antiga só saía ao chegar na borda — duas andorinhas da mesma pessoa.
        foreach (var q in gente)
        {
            var ave = _bando.FirstOrDefault(a => a.Chave == q.Chave);
            if (ave is null) _bando.Add(Nova(L, q, jaEmCena: _bando.Count == 0));
            else ave.Rotulo = q.Rotulo;
        }

        for (var i = _bando.Count - 1; i >= 0; i--)
        {
            var p = _bando[i];
            p.X += p.V * dt;
            p.Giro += dt * 0.055;                     // a curva preguiçosa

            var saiu = p.Direcao > 0 ? p.X > L + 80 : p.X < -80;
            if (!saiu) continue;

            var ainda = gente.FirstOrDefault(g => g.Chave == p.Chave);
            if (ainda is not null) _bando[i] = Nova(L, ainda, jaEmCena: false);
            else _bando.RemoveAt(i);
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

        foreach (var p in _bando) DesenharAve(ctx, p, TintaDaAve(alto));
        DesenharNome(ctx, L);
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

    /// <summary>
    /// A ave é uma silhueta, e silhueta precisa de fundo contra o qual valha:
    /// escura no céu do dia, clara no céu da noite. Quem decide é a luz do
    /// próprio céu daquela hora, não o tema escolhido — o céu já escurece no
    /// fim da tarde, antes de qualquer troca de modo, e é ali que a andorinha
    /// preta começava a sumir. Em vez de um limiar inventado, pergunta-se qual
    /// das duas tintas contrasta mais, pela mesma conta que rege as cores do
    /// aplicativo inteiro.
    /// </summary>
    private static Color TintaDaAve(Color ceu)
    {
        var escura = Color.FromRgb(28, 24, 22);
        var clara = Color.FromRgb(238, 233, 226);
        return Cor.Contraste(clara, ceu) > Cor.Contraste(escura, ceu) ? clara : escura;
    }

    private void DesenharAve(DrawingContext ctx, Ave p, Color tinta)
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
        var centro = Centro(p);
        var k = p.Escala / 100.0;

        // A caixa da silhueta vai de 0 a 100, então ela é trazida para o
        // próprio centro ANTES de escalar — senão a ave fica meia caixa
        // abaixo e à direita de onde se pensa que ela está, e o mouse nunca
        // a encontra.
        // As silhuetas apontam para a esquerda; quem vai para a direita é
        // espelhado, e é o sinal do X que faz isso.
        var m = Matrix.CreateTranslation(-50, -50)
              * Matrix.CreateScale(-p.Direcao * k, k)
              * Matrix.CreateTranslation(centro.X, centro.Y);

        // Quem é menor está mais longe, e o que está longe some no céu.
        var longe = Math.Clamp((p.Escala / Math.Max(24, Faixa) - 0.85) / 0.55, 0, 1);
        var opaco = (byte)(80 + longe * 105);
        var cor = p == _sobre ? Color.FromArgb(255, tinta.R, tinta.G, tinta.B)
                              : Color.FromArgb(opaco, tinta.R, tinta.G, tinta.B);

        using (ctx.PushTransform(m))
            ctx.DrawGeometry(new SolidColorBrush(cor), null, g);
    }

    private Point Centro(Ave p) =>
        new(p.X, p.Y + Math.Sin(_t * 0.7 + p.Fase) * Math.Max(24, Faixa) * 0.10 * p.Onda);

    // --------------------------------------------------------- quem é quem

    private Ave? _sobre;

    /// <summary>
    /// O ponteiro passou por aqui. Quem chama é a janela, e não o próprio
    /// controle: o céu fica atrás de todo mundo, inclusive da barra de título,
    /// que é quem recebe o mouse lá em cima. Evento não desce para irmão de
    /// baixo — sobe para o pai — então é o pai que repassa.
    /// </summary>
    public void Apontar(Point? onde)
    {
        Ave? achou = null;
        if (onde is { } q && q.Y <= Math.Max(24, Faixa) + 8)
        {
            var melhor = double.MaxValue;
            foreach (var p in _bando)
            {
                var c = Centro(p);
                var d = Math.Abs(c.X - q.X) / (p.Escala * 0.5) + Math.Abs(c.Y - q.Y) / (p.Escala * 0.3);
                if (d < 1.2 && d < melhor) { melhor = d; achou = p; }
            }
        }

        if (ReferenceEquals(achou, _sobre)) return;
        _sobre = achou;
        InvalidateVisual();
    }

    private void DesenharNome(DrawingContext ctx, double L)
    {
        if (_sobre is null) return;

        var texto = new FormattedText(
            _sobre.Rotulo, System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(FontFamily.Parse("avares://Verao/Assets/Fonts#Lexend")),
            11.5, RecursoOu("Texto", Color.FromRgb(31, 27, 24)));

        var c = Centro(_sobre);
        var largura = texto.Width + 18;
        var altura = texto.Height + 8;

        // Ao lado, e nunca embaixo: abaixo da faixa começam os cartões, e o
        // rótulo desapareceria atrás deles no mesmo instante. O lado é o de
        // trás da ave, para o rótulo não correr na frente dela.
        var x = _sobre.Direcao > 0 ? c.X - _sobre.Escala * 0.45 - largura
                                   : c.X + _sobre.Escala * 0.45;
        x = Math.Clamp(x, 6, Math.Max(6, L - largura - 6));
        var y = Math.Clamp(c.Y - altura / 2, 4, Math.Max(4, Faixa - altura - 2));

        ctx.DrawRectangle(RecursoOu("Superficie", Colors.White),
                          new Pen(RecursoOu("Linha", Color.FromRgb(231, 224, 216))),
                          new Rect(x, y, largura, altura), 7, 7);
        ctx.DrawText(texto, new Point(x + 9, y + 4));
    }

    /// <summary>
    /// O rótulo usa as cores do aplicativo, e não cores próprias: ele é uma
    /// superfície como qualquer outra, e tem de acompanhar a hora junto.
    /// </summary>
    private static IBrush RecursoOu(string chave, Color reserva) =>
        Application.Current?.Resources[chave] as IBrush ?? new SolidColorBrush(reserva);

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
