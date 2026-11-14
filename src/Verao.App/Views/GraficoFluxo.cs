using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Verao.App.Tema;
using Verao.Core.Modelos;

namespace Verao.App.Views;

/// <summary>
/// O fluxo de caixa dia a dia: barras de entrada para cima e de saída para
/// baixo a partir do zero, e sobre elas uma linha com o saldo acumulado. As
/// três coisas dividem o mesmo eixo de propósito — com escalas separadas, a
/// linha subiria "mais que as barras" sem que isso quisesse dizer nada.
///
/// O gráfico é estático: mostra sempre o período inteiro. Com uma busca na
/// tela (<see cref="Destacar"/>), ele não muda de forma nem de escala — o que
/// combina com a busca fica na cor de sempre, e o resto esmaece. Se o gráfico
/// se refizesse a cada letra digitada, a pessoa perderia a referência do que
/// estava olhando.
///
/// Desenhado à mão, como o Gantt e o céu, e não com uma biblioteca de gráficos:
/// as cores vêm da lista do aplicativo (e acompanham a hora), e o aplicativo
/// continua leve.
/// </summary>
public sealed class GraficoFluxo : Control
{
    public static readonly StyledProperty<IReadOnlyList<DiaDeCaixa>?> DiasProperty =
        AvaloniaProperty.Register<GraficoFluxo, IReadOnlyList<DiaDeCaixa>?>(nameof(Dias));

    public static readonly StyledProperty<double> SaldoInicialProperty =
        AvaloniaProperty.Register<GraficoFluxo, double>(nameof(SaldoInicial));

    public static readonly StyledProperty<double> SaldoInicialProjetadoProperty =
        AvaloniaProperty.Register<GraficoFluxo, double>(nameof(SaldoInicialProjetado));

    public static readonly StyledProperty<bool> DestacarProperty =
        AvaloniaProperty.Register<GraficoFluxo, bool>(nameof(Destacar));

    public IReadOnlyList<DiaDeCaixa>? Dias
    {
        get => GetValue(DiasProperty);
        set => SetValue(DiasProperty, value);
    }

    /// <summary>O que o caixa tinha antes do primeiro dia: a linha de saldo nasce daqui, na borda esquerda, em vez de nascer do zero.</summary>
    public double SaldoInicial
    {
        get => GetValue(SaldoInicialProperty);
        set => SetValue(SaldoInicialProperty, value);
    }

    /// <summary>O mesmo, contando também o que estava previsto para antes do período: de onde nasce a linha tracejada.</summary>
    public double SaldoInicialProjetado
    {
        get => GetValue(SaldoInicialProjetadoProperty);
        set => SetValue(SaldoInicialProjetadoProperty, value);
    }

    /// <summary>Há uma busca: só a parte de cada dia que combina com ela fica na cor cheia.</summary>
    public bool Destacar
    {
        get => GetValue(DestacarProperty);
        set => SetValue(DestacarProperty, value);
    }

    static GraficoFluxo()
    {
        AffectsRender<GraficoFluxo>(DiasProperty, DestacarProperty, SaldoInicialProperty, SaldoInicialProjetadoProperty);

        // Outro recorte, outros dias: o índice que estava sob o ponteiro não vale mais.
        DiasProperty.Changed.AddClassHandler<GraficoFluxo>((g, _) => g._sobre = -1);
    }

    private const double MargemEsquerda = 54;
    private const double MargemDireita = 12;
    private const double MargemTopo = 12;
    private const double MargemBase = 24;

    /// <summary>O que não combina com a busca fica com este tanto de cor.</summary>
    private const double Esmaecimento = 0.22;

    private static readonly Typeface Fonte =
        new(FontFamily.Parse("avares://Verao/Assets/Fonts#Lexend"));

    private static readonly string[] DiasDaSemana = ["dom", "seg", "ter", "qua", "qui", "sex", "sáb"];
    private static readonly string[] Meses =
        ["jan", "fev", "mar", "abr", "mai", "jun", "jul", "ago", "set", "out", "nov", "dez"];

    private int _sobre = -1;
    private Point _ponteiro;

    public GraficoFluxo()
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

    /// <summary>As cores são lidas na hora de desenhar, não por DynamicResource.</summary>
    private void LuzMudou() => Dispatcher.UIThread.Post(InvalidateVisual);

    // ---------------------------------------------------------------- geometria

    private readonly record struct Escala(Rect Area, double Fatia, double Minimo, double Maximo, double Passo)
    {
        public double Y(double valor) =>
            Area.Bottom - (valor - Minimo) / (Maximo - Minimo) * Area.Height;

        public double CentroX(int i) => Area.Left + Fatia * (i + 0.5);
    }

    private Escala? Medir(IReadOnlyList<DiaDeCaixa> dias)
    {
        var area = new Rect(MargemEsquerda, MargemTopo,
            Bounds.Width - MargemEsquerda - MargemDireita,
            Bounds.Height - MargemTopo - MargemBase);

        if (area.Width < 60 || area.Height < 40) return null;

        // A escala cabe tudo: as barras (realizadas e previstas, empilhadas) e as
        // duas linhas de saldo, a de verdade e a projetada.
        var maior = new[]
        {
            0, SaldoInicial, SaldoInicialProjetado,
            dias.Max(d => d.Entradas + d.EntradasPrevistas),
            dias.Max(d => d.SaldoAcumulado), dias.Max(d => d.SaldoProjetado)
        }.Max();
        var menor = new[]
        {
            0, SaldoInicial, SaldoInicialProjetado,
            -dias.Max(d => d.Saidas + d.SaidasPrevistas),
            dias.Min(d => d.SaldoAcumulado), dias.Min(d => d.SaldoProjetado)
        }.Min();
        if (maior - menor < 1) maior = menor + 1;

        var passo = PassoRedondo((maior - menor) / 4);
        var topo = Math.Ceiling(maior / passo) * passo;
        var base_ = Math.Floor(menor / passo) * passo;

        return new Escala(area, area.Width / dias.Count, base_, topo, passo);
    }

    /// <summary>1, 2, 2,5, 5 ou 10 vezes uma potência de dez: o que um humano
    /// escolheria para marcar um eixo.</summary>
    private static double PassoRedondo(double bruto)
    {
        var potencia = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(bruto, 1e-9))));
        var fracao = bruto / potencia;
        var passo = fracao <= 1 ? 1 : fracao <= 2 ? 2 : fracao <= 2.5 ? 2.5 : fracao <= 5 ? 5 : 10;
        return passo * potencia;
    }

    // ---------------------------------------------------------------- desenho

    public override void Render(DrawingContext ctx)
    {
        base.Render(ctx);

        // Sem um fundo, o controle não recebe o ponteiro — e é o ponteiro que
        // mostra os números de cada dia.
        ctx.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));

        var dias = Dias;
        if (dias is null || dias.Count == 0) return;

        var vazio = dias.All(d => d.Entradas == 0 && d.Saidas == 0 && !d.TemPrevisto);
        if (vazio)
        {
            Centralizado(ctx, "Sem lançamentos neste período.", 12.5, Cor("Texto3"));
            return;
        }

        if (Medir(dias) is not { } esc) return;

        DesenharEixos(ctx, esc);

        for (var i = 0; i < dias.Count; i++)
            DesenharBarras(ctx, dias[i], esc, i);

        DesenharLinha(ctx, dias, esc);
        DesenharDatas(ctx, dias, esc);

        if (_sobre >= 0 && _sobre < dias.Count)
            DesenharDia(ctx, dias, esc, _sobre);
    }

    private void DesenharEixos(DrawingContext ctx, Escala esc)
    {
        var linha = new Pen(Cor("Linha"), 1);
        var zero = new Pen(Cor("Texto3"), 1);
        var passo = esc.Passo;

        for (var v = esc.Minimo; v <= esc.Maximo + passo / 1000; v += passo)
        {
            var y = Math.Round(esc.Y(v)) + 0.5;
            ctx.DrawLine(Math.Abs(v) < passo / 1000 ? zero : linha,
                         new Point(esc.Area.Left, y), new Point(esc.Area.Right, y));

            var rotulo = Texto(Compacto(v), 10.5, Cor("Texto3"));
            ctx.DrawText(rotulo, new Point(esc.Area.Left - 8 - rotulo.Width, y - rotulo.Height / 2));
        }
    }

    /// <summary>
    /// Com busca, a barra inteira sai esmaecida e a parte que combina é
    /// redesenhada por cima, na cor cheia, a partir do zero. Sem busca, é só a
    /// barra.
    /// </summary>
    private void DesenharBarras(DrawingContext ctx, DiaDeCaixa d, Escala esc, int i)
    {
        var largura = Math.Max(1, Math.Min(esc.Fatia * 0.62, 26));
        var raio = Math.Min(3, largura / 2);
        var x = esc.CentroX(i) - largura / 2;
        var y0 = esc.Y(0);

        void Barra(double total, double destaque, string chave, bool paraBaixo)
        {
            if (total <= 0) return;
            var cheia = Cor(chave);

            double Ponta(double v) => esc.Y(paraBaixo ? -v : v);
            Rect Retangulo(double v) => paraBaixo
                ? new Rect(x, y0, largura, Math.Max(1, Ponta(v) - y0))
                : new Rect(x, Ponta(v), largura, Math.Max(1, y0 - Ponta(v)));

            ctx.DrawRectangle(Destacar ? Esmaecida(cheia, Esmaecimento) : cheia, null, Retangulo(total), raio, raio);

            if (Destacar && destaque > 0)
                ctx.DrawRectangle(cheia, null, Retangulo(destaque), raio, raio);
        }

        Barra(d.Entradas, d.EntradasDestaque, "Bom", paraBaixo: false);
        Barra(d.Saidas, d.SaidasDestaque, "Alerta", paraBaixo: true);

        // O previsto vem empilhado em cima do realizado do mesmo dia, claro e só
        // com contorno: dá para ver, de longe, o que ainda não aconteceu.
        void Prevista(double previsto, double destaque, double realizado, string chave, bool paraBaixo)
        {
            if (previsto <= 0) return;
            var cheia = Cor(chave);

            double Ponta(double v) => esc.Y(paraBaixo ? -v : v);
            Rect Faixa(double ate) => paraBaixo
                ? new Rect(x, Ponta(realizado), largura, Math.Max(1, Ponta(realizado + ate) - Ponta(realizado)))
                : new Rect(x, Ponta(realizado + ate), largura, Math.Max(1, Ponta(realizado) - Ponta(realizado + ate)));

            IBrush Preenchimento(bool forte) => Esmaecida(cheia, forte ? 0.28 : 0.10);
            Pen Contorno(bool forte) => new(Esmaecida(cheia, forte ? 1.0 : 0.30), 1.3, new DashStyle([3, 2], 0));

            ctx.DrawRectangle(Preenchimento(!Destacar), Contorno(!Destacar), Faixa(previsto), raio, raio);

            if (Destacar && destaque > 0)
                ctx.DrawRectangle(Preenchimento(true), Contorno(true), Faixa(destaque), raio, raio);
        }

        Prevista(d.EntradasPrevistas, d.EntradasPrevistasDestaque, d.Entradas, "Bom", paraBaixo: false);
        Prevista(d.SaidasPrevistas, d.SaidasPrevistasDestaque, d.Saidas, "Alerta", paraBaixo: true);
    }

    private void DesenharLinha(DrawingContext ctx, IReadOnlyList<DiaDeCaixa> dias, Escala esc)
    {
        // Com busca, a linha desce um degrau: o que se quer ver é o destaque.
        var cor = Destacar ? Esmaecida(Cor("Texto2"), 0.55) : Cor("Texto2");
        var pena = new Pen(cor, 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            // Nasce na borda esquerda, na altura do que sobrou do período
            // anterior: é o que mostra que o saldo veio de antes, e não do zero.
            g.BeginFigure(new Point(esc.Area.Left, esc.Y(SaldoInicial)), false);

            for (var i = 0; i < dias.Count; i++)
                g.LineTo(new Point(esc.CentroX(i), esc.Y(dias[i].SaldoAcumulado)));
        }
        ctx.DrawGeometry(null, pena, geo);

        DesenharProjetado(ctx, dias, esc, cor);

        // Pontos só quando há espaço; senão a linha vira um serrilhado de bolinhas.
        var fundo = Cor("Superficie");
        var pontos = esc.Fatia >= 14;
        for (var i = 0; i < dias.Count; i++)
        {
            if (!pontos && i != dias.Count - 1) continue;
            ctx.DrawEllipse(fundo, new Pen(cor, 1.6),
                new Point(esc.CentroX(i), esc.Y(dias[i].SaldoAcumulado)), 3, 3);
        }
    }

    /// <summary>
    /// O saldo projetado — o caixa se tudo o que está previsto acontecer —, em
    /// tracejado sobre o de verdade. Só aparece quando há alguma diferença entre
    /// os dois: sem nada previsto, uma segunda linha em cima da primeira seria
    /// só ruído.
    /// </summary>
    private void DesenharProjetado(DrawingContext ctx, IReadOnlyList<DiaDeCaixa> dias, Escala esc, IBrush cor)
    {
        var diferente = Math.Abs(SaldoInicialProjetado - SaldoInicial) > 0.005
                        || dias.Any(d => Math.Abs(d.SaldoProjetado - d.SaldoAcumulado) > 0.005);
        if (!diferente) return;

        var pena = new Pen(cor, 2, new DashStyle([4, 3], 0), PenLineCap.Flat, PenLineJoin.Round);

        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(new Point(esc.Area.Left, esc.Y(SaldoInicialProjetado)), false);
            for (var i = 0; i < dias.Count; i++)
                g.LineTo(new Point(esc.CentroX(i), esc.Y(dias[i].SaldoProjetado)));
        }

        ctx.DrawGeometry(null, pena, geo);
    }

    private void DesenharDatas(DrawingContext ctx, IReadOnlyList<DiaDeCaixa> dias, Escala esc)
    {
        var cor = Cor("Texto3");
        var y = esc.Area.Bottom + 6;

        if (dias.Count > 62)
        {
            DesenharMeses(ctx, dias, esc, cor, y);
            return;
        }

        // "5" dentro de um mês; "05/10" quando o período passa de um mês só.
        var umMes = dias[0].Dia.Year == dias[^1].Dia.Year && dias[0].Dia.Month == dias[^1].Dia.Month;
        var larguraRotulo = umMes ? 16.0 : 34.0;
        var pulo = Math.Max(1, (int)Math.Ceiling((larguraRotulo + 8) / esc.Fatia));

        for (var i = 0; i < dias.Count; i += pulo)
        {
            var texto = Texto(umMes ? dias[i].Dia.Day.ToString(CultureInfo.InvariantCulture)
                                    : dias[i].Dia.ToString("dd/MM", CultureInfo.InvariantCulture),
                              10.5, cor);
            ctx.DrawText(texto, new Point(esc.CentroX(i) - texto.Width / 2, y));
        }
    }

    /// <summary>
    /// Período longo (o ano, por exemplo): um rótulo por mês, no dia 1. Dia a
    /// dia não cabe, e quem olha um ano quer saber onde cada mês começa.
    /// </summary>
    private void DesenharMeses(DrawingContext ctx, IReadOnlyList<DiaDeCaixa> dias, Escala esc, IBrush cor, double y)
    {
        var maisDeUmAno = dias[0].Dia.Year != dias[^1].Dia.Year;
        var ultimoFim = double.NegativeInfinity;

        for (var i = 0; i < dias.Count; i++)
        {
            if (dias[i].Dia.Day != 1) continue;

            var nome = Meses[dias[i].Dia.Month - 1] + (maisDeUmAno ? $"/{dias[i].Dia.Year % 100:00}" : "");
            var texto = Texto(nome, 10.5, cor);
            var x = esc.CentroX(i) - texto.Width / 2;
            if (x < ultimoFim + 6) continue;

            ctx.DrawText(texto, new Point(x, y));
            ultimoFim = x + texto.Width;
        }
    }

    private void DesenharDia(DrawingContext ctx, IReadOnlyList<DiaDeCaixa> dias, Escala esc, int i)
    {
        var d = dias[i];

        ctx.DrawRectangle(Cor("Realce"), null,
            new Rect(esc.Area.Left + esc.Fatia * i, esc.Area.Top, esc.Fatia, esc.Area.Height), 4, 4);

        // O realce cobre as barras: redesenha só o dia sob o ponteiro.
        DesenharBarras(ctx, d, esc, i);

        var linhas = new List<(string Rotulo, string Valor, IBrush Cor)>
        {
            ("Entradas", Numeros.FormatarMoeda(d.Entradas), Cor("Bom")),
            ("Saídas", Numeros.FormatarMoeda(d.Saidas), Cor("Alerta")),
            ("Saldo", Numeros.FormatarMoeda(d.SaldoAcumulado), Cor("Texto2")),
        };

        // Com previsão no dia, o rótulo diz o que está previsto e o saldo projetado.
        if (d.TemPrevisto)
        {
            linhas.Add(("Entradas previstas", Numeros.FormatarMoeda(d.EntradasPrevistas), Cor("Bom")));
            linhas.Add(("Saídas previstas", Numeros.FormatarMoeda(d.SaidasPrevistas), Cor("Alerta")));
            linhas.Add(("Saldo projetado", Numeros.FormatarMoeda(d.SaldoProjetado), Cor("Texto2")));
        }

        // Com busca, o rótulo diz também quanto do dia combina com ela.
        if (Destacar)
        {
            linhas.Add(("Busca: entradas", Numeros.FormatarMoeda(d.EntradasDestaque), Cor("Bom")));
            linhas.Add(("Busca: saídas", Numeros.FormatarMoeda(d.SaidasDestaque), Cor("Alerta")));
        }

        var titulo = Texto($"{DiasDaSemana[(int)d.Dia.DayOfWeek]}, {d.Dia:dd/MM/yyyy}", 11.5, Cor("Texto"),
            FontWeight.SemiBold);
        var rotulos = linhas.Select(l => Texto(l.Rotulo, 11, Cor("Texto3"))).ToArray();
        var valores = linhas.Select(l => Texto(l.Valor, 11, l.Cor, FontWeight.Medium)).ToArray();

        var larguraRot = rotulos.Max(r => r.Width);
        var larguraVal = valores.Max(v => v.Width);
        var largura2 = Math.Max(titulo.Width, larguraRot + 14 + larguraVal) + 24;
        var altura = 14 + titulo.Height + 6 + linhas.Count * (titulo.Height + 2);

        var cx = esc.CentroX(i);
        var caixaX = cx + 18 + largura2 > Bounds.Width ? cx - 18 - largura2 : cx + 18;
        caixaX = Math.Max(4, caixaX);
        var caixaY = Math.Clamp(_ponteiro.Y - altura / 2, 4, Math.Max(4, Bounds.Height - altura - 4));

        ctx.DrawRectangle(Cor("Superficie"), new Pen(Cor("Linha"), 1),
            new Rect(caixaX, caixaY, largura2, altura), 8, 8);

        ctx.DrawText(titulo, new Point(caixaX + 12, caixaY + 8));
        var yy = caixaY + 8 + titulo.Height + 6;
        for (var k = 0; k < linhas.Count; k++)
        {
            ctx.DrawText(rotulos[k], new Point(caixaX + 12, yy));
            ctx.DrawText(valores[k], new Point(caixaX + largura2 - 12 - valores[k].Width, yy));
            yy += titulo.Height + 2;
        }
    }

    // ---------------------------------------------------------------- ponteiro

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        var dias = Dias;
        if (dias is null || dias.Count == 0 || Medir(dias) is not { } esc) return;

        _ponteiro = e.GetPosition(this);
        var indice = (int)Math.Floor((_ponteiro.X - esc.Area.Left) / esc.Fatia);
        var novo = indice >= 0 && indice < dias.Count && esc.Area.Contains(_ponteiro) ? indice : -1;

        // Dentro do mesmo dia o rótulo acompanha o ponteiro na vertical.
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

    /// <summary>"2,5 mil", "-1 mil", "300": o eixo é estreito.</summary>
    private static string Compacto(double v)
    {
        var abs = Math.Abs(v);
        if (abs < 1000) return Numeros.ComVirgula(v, 0);

        var mil = v / 1000;
        return Numeros.ComVirgula(mil, Math.Abs(mil % 1) < 0.001 ? 0 : 1) + " mil";
    }

    private static FormattedText Texto(string texto, double tamanho, IBrush cor,
        FontWeight peso = FontWeight.Normal) =>
        new(texto, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(Fonte.FontFamily, FontStyle.Normal, peso), tamanho, cor);

    private void Centralizado(DrawingContext ctx, string texto, double tamanho, IBrush cor)
    {
        var t = Texto(texto, tamanho, cor);
        ctx.DrawText(t, new Point((Bounds.Width - t.Width) / 2, (Bounds.Height - t.Height) / 2));
    }

    /// <summary>A mesma cor, com menos corpo: o que não combina com a busca.</summary>
    private static IBrush Esmaecida(IBrush cor, double opacidade) =>
        cor is ISolidColorBrush s ? new SolidColorBrush(s.Color, opacidade) : cor;

    /// <summary>Cor da lista do aplicativo, lida na hora de desenhar.</summary>
    private static IBrush Cor(string chave) =>
        Application.Current?.Resources[chave] as IBrush ?? Brushes.Gray;
}
