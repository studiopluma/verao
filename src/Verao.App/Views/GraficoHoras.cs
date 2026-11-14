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
/// As horas dia a dia, no mesmo desenho do <see cref="GraficoFluxo"/>: uma
/// barra por dia, a mesma moldura, o mesmo rótulo ao apontar.
///
/// Tem duas leituras, que dependem do que a tela entrega:
///
///   • de uma pessoa só — as barras são de uma cor, e não há linha. As horas de
///     um dia dizem tudo; uma linha por cima repetiria o mesmo número;
///   • de todos — cada barra é a SOMA do dia, dividida por projeto (cada
///     projeto na cor dele), e sobre as barras há uma linha por pessoa, com um
///     ponto por dia: o quanto cada um trabalhou naquele dia. É o gráfico
///     comparativo. As barras e as linhas dividem o mesmo eixo — são todas horas
///     por dia —, então uma linha nunca passa do topo da barra do mesmo dia.
///
/// Desenhado à mão, pelas mesmas razões do fluxo: as cores acompanham a hora do
/// dia e o aplicativo continua leve.
/// </summary>
public sealed class GraficoHoras : Control
{
    public static readonly StyledProperty<IReadOnlyList<DiaDeHoras>?> DiasProperty =
        AvaloniaProperty.Register<GraficoHoras, IReadOnlyList<DiaDeHoras>?>(nameof(Dias));

    public static readonly StyledProperty<IReadOnlyList<LinhaDePessoa>?> PessoasProperty =
        AvaloniaProperty.Register<GraficoHoras, IReadOnlyList<LinhaDePessoa>?>(nameof(Pessoas));

    public static readonly StyledProperty<bool> PorHoraProperty =
        AvaloniaProperty.Register<GraficoHoras, bool>(nameof(PorHora));

    /// <summary>Cada barra é uma hora do relógio (um dia por dentro), e não um dia.</summary>
    public bool PorHora
    {
        get => GetValue(PorHoraProperty);
        set => SetValue(PorHoraProperty, value);
    }

    public IReadOnlyList<DiaDeHoras>? Dias
    {
        get => GetValue(DiasProperty);
        set => SetValue(DiasProperty, value);
    }

    /// <summary>Uma linha por pessoa. Vazio na visão de uma pessoa só: sem linhas.</summary>
    public IReadOnlyList<LinhaDePessoa>? Pessoas
    {
        get => GetValue(PessoasProperty);
        set => SetValue(PessoasProperty, value);
    }

    static GraficoHoras()
    {
        AffectsRender<GraficoHoras>(DiasProperty, PessoasProperty, PorHoraProperty);

        // Outro recorte, outros dias: o índice que estava sob o ponteiro não vale mais.
        DiasProperty.Changed.AddClassHandler<GraficoHoras>((g, _) => g._sobre = -1);
    }

    private const double MargemEsquerda = 46;
    private const double MargemDireita = 12;
    private const double MargemTopo = 12;
    private const double MargemBase = 24;

    private static readonly Typeface Fonte =
        new(FontFamily.Parse("avares://Verao/Assets/Fonts#Lexend"));

    private static readonly string[] DiasDaSemana = ["dom", "seg", "ter", "qua", "qui", "sex", "sáb"];
    private static readonly string[] Meses =
        ["jan", "fev", "mar", "abr", "mai", "jun", "jul", "ago", "set", "out", "nov", "dez"];

    private int _sobre = -1;
    private Point _ponteiro;

    public GraficoHoras()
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

    private readonly record struct Escala(Rect Area, double Fatia, int Marcas, double Topo, double Passo)
    {
        public double Y(double horas) => Area.Bottom - horas / Topo * Area.Height;
        public double CentroX(int i) => Area.Left + Fatia * (i + 0.5);
    }

    private Escala? Medir(IReadOnlyList<DiaDeHoras> dias)
    {
        var area = new Rect(MargemEsquerda, MargemTopo,
            Bounds.Width - MargemEsquerda - MargemDireita,
            Bounds.Height - MargemTopo - MargemBase);

        if (area.Width < 60 || area.Height < 40) return null;

        var maior = Math.Max(dias.Max(d => d.Horas), 0.5);
        var passo = PassoRedondo(maior / 4);
        var marcas = Math.Max(1, (int)Math.Ceiling(maior / passo - 1e-9));

        return new Escala(area, area.Width / dias.Count, marcas, passo * marcas, passo);
    }

    /// <summary>1, 2, 2,5, 5 ou 10 vezes uma potência de dez: o que um humano escolheria para marcar um eixo.</summary>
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

        if (dias.All(d => d.Horas <= 0))
        {
            Centralizado(ctx, "Sem horas neste período.", 12.5, Cor("Texto3"));
            return;
        }

        if (Medir(dias) is not { } esc) return;

        DesenharEixos(ctx, esc);

        for (var i = 0; i < dias.Count; i++)
            DesenharBarra(ctx, dias[i], esc, i);

        DesenharLinhas(ctx, dias.Count, esc);
        DesenharDatas(ctx, dias, esc);

        if (_sobre >= 0 && _sobre < dias.Count)
            DesenharDia(ctx, dias, esc, _sobre);
    }

    private void DesenharEixos(DrawingContext ctx, Escala esc)
    {
        var linha = new Pen(Cor("Linha"), 1);
        var zero = new Pen(Cor("Texto3"), 1);

        for (var k = 0; k <= esc.Marcas; k++)
        {
            var y = Math.Round(esc.Area.Bottom - esc.Area.Height * k / esc.Marcas) + 0.5;
            ctx.DrawLine(k == 0 ? zero : linha, new Point(esc.Area.Left, y), new Point(esc.Area.Right, y));

            var rotulo = Texto(Eixo(k * esc.Passo), 10.5, Cor("Texto3"));
            ctx.DrawText(rotulo, new Point(esc.Area.Left - 8 - rotulo.Width, y - rotulo.Height / 2));
        }
    }

    private void DesenharBarra(DrawingContext ctx, DiaDeHoras d, Escala esc, int i)
    {
        if (d.Horas <= 0) return;

        var largura = Math.Max(1, Math.Min(esc.Fatia * 0.62, 26));
        var raio = Math.Min(3, largura / 2);
        var x = esc.CentroX(i) - largura / 2;
        var topo = esc.Y(d.Horas);
        var chao = esc.Y(0);
        var barra = new Rect(x, topo, largura, Math.Max(1, chao - topo));

        // Visão de uma pessoa só: uma barra de uma cor.
        if (d.Partes.Count == 0)
        {
            ctx.DrawRectangle(Cor("Marca"), null, barra, raio, raio);
            return;
        }

        // Visão de todos: a barra é a soma, empilhada por projeto. O corte
        // arredondado vale para a barra inteira, e as fatias são desenhadas
        // dentro dele — arredondar cada fatia deixaria dentes entre elas.
        using (ctx.PushClip(new RoundedRect(barra, raio)))
        {
            var base_ = chao;
            var separacao = new Pen(Cor("Superficie"), 1);

            foreach (var parte in d.Partes)
            {
                var altura = parte.Horas / esc.Topo * esc.Area.Height;
                var fatia = new Rect(x, base_ - altura, largura, altura);
                ctx.DrawRectangle(CoresDaHora.Pincel(parte.Cor), null, fatia);

                if (altura > 2)
                    ctx.DrawLine(separacao, new Point(x, fatia.Top), new Point(x + largura, fatia.Top));
                base_ -= altura;
            }
        }
    }

    /// <summary>
    /// Uma linha por pessoa, ponto a ponto: o quanto cada uma trabalhou em cada
    /// dia. A linha é riscada duas vezes, uma larga na cor da superfície e a
    /// da pessoa por cima: sem esse contorno, uma linha verde sobre uma barra
    /// verde sumiria.
    /// </summary>
    private void DesenharLinhas(DrawingContext ctx, int quantosDias, Escala esc)
    {
        if (Pessoas is not { Count: > 0 } pessoas) return;

        var contorno = Cor("Superficie");
        var comPontos = esc.Fatia >= 14;

        foreach (var p in pessoas)
        {
            if (p.Horas.Count < quantosDias) continue;

            // A linha acaba em hoje: dia que ainda não chegou não tem trabalho a mostrar.
            var ultimo = UltimoDiaVivo(quantosDias);
            if (ultimo < 0) continue;

            var cor = CoresDaHora.Pincel(p.Cor);
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(new Point(esc.CentroX(0), esc.Y(p.Horas[0])), false);
                for (var i = 1; i <= ultimo; i++)
                    g.LineTo(new Point(esc.CentroX(i), esc.Y(p.Horas[i])));
            }

            ctx.DrawGeometry(null, new Pen(contorno, 4.5, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), geo);
            ctx.DrawGeometry(null, new Pen(cor, 2.2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), geo);

            for (var i = 0; i <= ultimo; i++)
            {
                if (!comPontos && i != ultimo) continue;
                ctx.DrawEllipse(contorno, new Pen(cor, 1.8), new Point(esc.CentroX(i), esc.Y(p.Horas[i])), 3.2, 3.2);
            }
        }
    }

    /// <summary>O último dia que já chegou (hoje, ou o fim do período se ele já passou). -1 se todos são futuros.</summary>
    private int UltimoDiaVivo(int quantosDias)
    {
        var dias = Dias!;
        var limite = PorHora ? DateTime.Now : DateTime.Today;
        var ultimo = -1;
        for (var i = 0; i < quantosDias && dias[i].Dia <= limite; i++) ultimo = i;
        return ultimo;
    }

    private void DesenharDatas(DrawingContext ctx, IReadOnlyList<DiaDeHoras> dias, Escala esc)
    {
        var cor = Cor("Texto3");
        var y = esc.Area.Bottom + 6;

        if (PorHora)
        {
            var passoHoras = Math.Max(1, (int)Math.Ceiling(34 / esc.Fatia));
            for (var i = 0; i < dias.Count; i += passoHoras)
            {
                var texto = Texto($"{dias[i].Dia.Hour}h", 10.5, cor);
                ctx.DrawText(texto, new Point(esc.CentroX(i) - texto.Width / 2, y));
            }
            return;
        }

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

    /// <summary>Período longo (o ano): um rótulo por mês, no dia 1.</summary>
    private void DesenharMeses(DrawingContext ctx, IReadOnlyList<DiaDeHoras> dias, Escala esc, IBrush cor, double y)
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

    /// <summary>Uma linha do rótulo: um quadradinho (projeto) ou um traço (pessoa), o nome e as horas.</summary>
    private readonly record struct LinhaDoRotulo(IBrush Cor, bool Traco, string Nome, string Valor);

    private void DesenharDia(DrawingContext ctx, IReadOnlyList<DiaDeHoras> dias, Escala esc, int i)
    {
        var d = dias[i];

        ctx.DrawRectangle(Cor("Realce"), null,
            new Rect(esc.Area.Left + esc.Fatia * i, esc.Area.Top, esc.Fatia, esc.Area.Height), 4, 4);

        // O realce cobre a barra: redesenha só o dia sob o ponteiro.
        DesenharBarra(ctx, d, esc, i);
        DesenharLinhas(ctx, dias.Count, esc);

        var linhas = new List<LinhaDoRotulo>();
        if (d.Partes.Count > 0)
            foreach (var p in d.Partes)
                linhas.Add(new LinhaDoRotulo(CoresDaHora.Pincel(p.Cor), false, p.Nome, Duracao(p.Horas)));

        var pessoas = Pessoas?.Where(p => i < p.Horas.Count && p.Horas[i] > 0).ToList() ?? [];
        foreach (var p in pessoas)
            linhas.Add(new LinhaDoRotulo(CoresDaHora.Pincel(p.Cor), true, p.Nome, Duracao(p.Horas[i])));

        var titulo = Texto(PorHora
                ? $"{d.Dia:HH}h às {d.Dia.AddHours(1):HH}h"
                : $"{DiasDaSemana[(int)d.Dia.DayOfWeek]}, {d.Dia:dd/MM/yyyy}", 11.5, Cor("Texto"),
            FontWeight.SemiBold);
        var total = Texto("Total", 11, Cor("Texto3"), FontWeight.Medium);
        var totalValor = Texto(Duracao(d.Horas), 11, Cor("Texto"), FontWeight.SemiBold);

        var rotulos = linhas.Select(l => Texto(l.Nome, 11, Cor("Texto2"))).ToArray();
        var valores = linhas.Select(l => Texto(l.Valor, 11, Cor("Texto"), FontWeight.Medium)).ToArray();

        const double Amostra = 14;
        var larguraNomes = rotulos.Length == 0 ? 0 : rotulos.Max(r => Math.Min(r.Width, 150));
        var larguraValores = valores.Length == 0 ? 0 : valores.Max(v => v.Width);
        var largura = Math.Max(titulo.Width,
            Math.Max(Amostra + 6 + larguraNomes + 14 + larguraValores, total.Width + 14 + totalValor.Width)) + 24;

        var passoLinha = titulo.Height + 2;
        var altura = 14 + titulo.Height + 6 + passoLinha + linhas.Count * passoLinha
                     + (linhas.Count > 0 ? 6 : 0);

        var cx = esc.CentroX(i);
        var caixaX = cx + 18 + largura > Bounds.Width ? cx - 18 - largura : cx + 18;
        caixaX = Math.Max(4, caixaX);
        var caixaY = Math.Clamp(_ponteiro.Y - altura / 2, 4, Math.Max(4, Bounds.Height - altura - 4));

        ctx.DrawRectangle(Cor("Superficie"), new Pen(Cor("Linha"), 1),
            new Rect(caixaX, caixaY, largura, altura), 8, 8);

        ctx.DrawText(titulo, new Point(caixaX + 12, caixaY + 8));
        var yy = caixaY + 8 + titulo.Height + 6;

        ctx.DrawText(total, new Point(caixaX + 12, yy));
        ctx.DrawText(totalValor, new Point(caixaX + largura - 12 - totalValor.Width, yy));
        yy += passoLinha;

        if (linhas.Count > 0)
        {
            ctx.DrawLine(new Pen(Cor("Linha"), 1), new Point(caixaX + 12, yy + 1), new Point(caixaX + largura - 12, yy + 1));
            yy += 6;
        }

        for (var k = 0; k < linhas.Count; k++)
        {
            var meio = yy + rotulos[k].Height / 2;
            if (linhas[k].Traco)
                ctx.DrawLine(new Pen(linhas[k].Cor, 2.2, lineCap: PenLineCap.Round),
                             new Point(caixaX + 12, meio), new Point(caixaX + 12 + 10, meio));
            else
                ctx.DrawRectangle(linhas[k].Cor, null, new Rect(caixaX + 12, meio - 4.5, 9, 9), 2, 2);

            ctx.DrawText(rotulos[k], new Point(caixaX + 12 + Amostra + 6, yy));
            ctx.DrawText(valores[k], new Point(caixaX + largura - 12 - valores[k].Width, yy));
            yy += passoLinha;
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

    /// <summary>"0", "2h", "2,5h": o eixo é estreito.</summary>
    private string Eixo(double horas) =>
        horas == 0 ? "0"
        : PorHora ? RegistroTempo.Formatar(TimeSpan.FromHours(horas))   // 15min, 30min, 1h
        : Numeros.ComVirgula(horas, Math.Abs(horas % 1) < 0.001 ? 0 : 1) + "h";

    /// <summary>"2h 15min": o mesmo formato da lista.</summary>
    private static string Duracao(double horas) => RegistroTempo.Formatar(TimeSpan.FromHours(horas));

    private static FormattedText Texto(string texto, double tamanho, IBrush cor,
        FontWeight peso = FontWeight.Normal) =>
        new(texto, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(Fonte.FontFamily, FontStyle.Normal, peso), tamanho, cor);

    private void Centralizado(DrawingContext ctx, string texto, double tamanho, IBrush cor)
    {
        var t = Texto(texto, tamanho, cor);
        ctx.DrawText(t, new Point((Bounds.Width - t.Width) / 2, (Bounds.Height - t.Height) / 2));
    }

    /// <summary>Cor da lista do aplicativo, lida na hora de desenhar.</summary>
    private static IBrush Cor(string chave) =>
        Application.Current?.Resources[chave] as IBrush ?? Brushes.Gray;
}
