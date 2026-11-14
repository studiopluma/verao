using System.Globalization;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using Verao.App.Tema;
using Verao.Core.Modelos;

namespace Verao.App.Views;

/// <summary>
/// A etiqueta do cartão (de tarefa ou de projeto): a pastilha do código, que
/// agora leva a cor do item. Clicar nela abre as cores
/// (<see cref="SeletorDeCor"/>). O cartão continua na cor de sempre — só a
/// etiqueta é colorida; pintar o cartão inteiro com uma lista de vinte cores
/// deixaria o quadro com cara de arco-íris.
///
/// Sem código para escrever (tarefa sem projeto), vira uma pastilha lisa.
/// Não grava nada: quem usa passa um <see cref="Escolher"/>.
/// </summary>
public sealed class TagDeCor : Button
{
    public static readonly StyledProperty<int> CorProperty =
        AvaloniaProperty.Register<TagDeCor, int>(nameof(Cor));

    public static readonly StyledProperty<string> TextoProperty =
        AvaloniaProperty.Register<TagDeCor, string>(nameof(Texto), "");

    public static readonly StyledProperty<int> QuantidadeProperty =
        AvaloniaProperty.Register<TagDeCor, int>(nameof(Quantidade), CoresDoAplicativo.Quantidade);

    public static readonly StyledProperty<ICommand?> EscolherProperty =
        AvaloniaProperty.Register<TagDeCor, ICommand?>(nameof(Escolher));

    public int Cor
    {
        get => GetValue(CorProperty);
        set => SetValue(CorProperty, value);
    }

    /// <summary>O código do projeto, escrito sobre a cor.</summary>
    public string Texto
    {
        get => GetValue(TextoProperty);
        set => SetValue(TextoProperty, value);
    }

    public int Quantidade
    {
        get => GetValue(QuantidadeProperty);
        set => SetValue(QuantidadeProperty, value);
    }

    /// <summary>Executado com o número da cor escolhida.</summary>
    public ICommand? Escolher
    {
        get => GetValue(EscolherProperty);
        set => SetValue(EscolherProperty, value);
    }

    private readonly PastilhaDeCor _pastilha = new();
    private readonly SeletorDeCor _seletor = new();
    private readonly Flyout _flyout;

    static TagDeCor()
    {
        CorProperty.Changed.AddClassHandler<TagDeCor>((t, _) =>
        {
            t._pastilha.Cor = t.Cor;
            t._seletor.Cor = t.Cor;
        });
        TextoProperty.Changed.AddClassHandler<TagDeCor>((t, _) => t._pastilha.Texto = t.Texto);
        QuantidadeProperty.Changed.AddClassHandler<TagDeCor>((t, _) => t._seletor.Quantidade = t.Quantidade);
    }

    public TagDeCor()
    {
        Classes.Add("amostraCor");
        Padding = new Thickness(2);
        Content = _pastilha;
        ToolTip.SetTip(this, "Cor — clique para mudar");

        _seletor.Escolher = new RelayCommand<int>(cor =>
        {
            Escolher?.Execute(cor);
            _flyout!.Hide();
        });

        _flyout = new Flyout { Placement = PlacementMode.BottomEdgeAlignedLeft, Content = _seletor };
        Flyout = _flyout;
    }
}

/// <summary>
/// A pastilha em si: um retângulo arredondado na cor da hora, com o texto
/// por cima. É desenhada, e não um Border com Background, porque a cor muda
/// com a hora do dia e o texto precisa mudar junto: a tinta é recalculada a
/// cada desenho para dar 4,5:1 sobre a cor de AGORA (ver
/// <see cref="CoresDaHora.TintaSobre"/>). Texto claro numa pastilha clara — o
/// que acontece com vinte cores — não se lê.
/// </summary>
public sealed class PastilhaDeCor : Control
{
    public static readonly StyledProperty<int> CorProperty =
        AvaloniaProperty.Register<PastilhaDeCor, int>(nameof(Cor));

    public static readonly StyledProperty<string> TextoProperty =
        AvaloniaProperty.Register<PastilhaDeCor, string>(nameof(Texto), "");

    public int Cor
    {
        get => GetValue(CorProperty);
        set => SetValue(CorProperty, value);
    }

    public string Texto
    {
        get => GetValue(TextoProperty);
        set => SetValue(TextoProperty, value);
    }

    private static readonly FontFamily Fonte = FontFamily.Parse("avares://Verao/Assets/Fonts#Lexend");

    /// <summary>Mesmas medidas da pastilha de código de sempre (Border.chip).</summary>
    private const double Tamanho = 9.5;
    private const double Raio = 5;

    static PastilhaDeCor()
    {
        AffectsRender<PastilhaDeCor>(CorProperty, TextoProperty);
        AffectsMeasure<PastilhaDeCor>(TextoProperty);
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

    private FormattedText? Escrever(IBrush tinta) =>
        Texto.Length == 0
            ? null
            : new FormattedText(Texto, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                                new Typeface(Fonte, FontStyle.Normal, FontWeight.Medium), Tamanho, tinta);

    protected override Size MeasureOverride(Size disponivel)
    {
        // Sem texto: a pastilha lisa de sempre.
        if (Escrever(Brushes.Black) is not { } t) return new Size(26, 8);
        return new Size(Math.Ceiling(t.Width) + 12, Math.Ceiling(t.Height) + 4);
    }

    public override void Render(DrawingContext ctx)
    {
        base.Render(ctx);

        var fundo = CoresDaHora.Pincel(Cor);
        ctx.DrawRectangle(fundo, null, new Rect(Bounds.Size), Raio, Raio);

        if (fundo is not ISolidColorBrush s) return;
        if (Escrever(new SolidColorBrush(CoresDaHora.TintaSobre(s.Color))) is not { } texto) return;

        ctx.DrawText(texto, new Point((Bounds.Width - texto.Width) / 2, (Bounds.Height - texto.Height) / 2));
    }
}
