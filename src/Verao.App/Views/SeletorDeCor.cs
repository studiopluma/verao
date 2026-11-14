using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Verao.App.Tema;
using Verao.Core.Modelos;

namespace Verao.App.Views;

/// <summary>
/// A faixa de cores que se abre ao clicar na cor de uma categoria, de uma
/// tarefa ou de um projeto: as cores da lista do aplicativo (dez no
/// Financeiro, vinte no resto — ver <see cref="CoresDoAplicativo"/>) e, embaixo,
/// "Cor personalizada", que abre a mesma roda de cores completa da tela de
/// Briefing (<see cref="ColorView"/>, do próprio Avalonia).
///
/// Montado em código, e não em XAML, porque o que ele mostra depende de dois
/// números (quantas cores, e qual está valendo) e se refaz a cada mudança de
/// um deles. Não grava nada: quem usa passa um <see cref="Escolher"/>, e é lá
/// que a cor é guardada.
/// </summary>
public sealed class SeletorDeCor : UserControl
{
    public static readonly StyledProperty<int> CorProperty =
        AvaloniaProperty.Register<SeletorDeCor, int>(nameof(Cor));

    public static readonly StyledProperty<int> QuantidadeProperty =
        AvaloniaProperty.Register<SeletorDeCor, int>(nameof(Quantidade), CoresDoAplicativo.Quantidade);

    public static readonly StyledProperty<ICommand?> EscolherProperty =
        AvaloniaProperty.Register<SeletorDeCor, ICommand?>(nameof(Escolher));

    /// <summary>A cor que está valendo (um número da lista, ou uma personalizada).</summary>
    public int Cor
    {
        get => GetValue(CorProperty);
        set => SetValue(CorProperty, value);
    }

    /// <summary>Quantas cores da lista oferecer: 10 nas categorias, 20 no resto.</summary>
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

    /// <summary>A roda de cores está aberta.</summary>
    private bool _abrindoRoda;

    /// <summary>O que a pessoa está escolhendo na roda; só vira cor ao apertar "Usar esta cor".</summary>
    private Color? _naRoda;

    static SeletorDeCor()
    {
        CorProperty.Changed.AddClassHandler<SeletorDeCor>((s, _) => s.Fechar());
        QuantidadeProperty.Changed.AddClassHandler<SeletorDeCor>((s, _) => s.Montar());
    }

    public SeletorDeCor()
    {
        Montar();
    }

    /// <summary>Outra cor entrou em vigor: a roda fecha e a faixa se refaz.</summary>
    private void Fechar()
    {
        _abrindoRoda = false;
        Montar();
    }

    private void Montar()
    {
        var quantidade = Math.Clamp(Quantidade, 1, CoresDoAplicativo.Quantidade);

        var faixa = new WrapPanel
        {
            Orientation = Orientation.Horizontal, MaxWidth = 5 * 30, HorizontalAlignment = HorizontalAlignment.Left
        };
        for (var n = 1; n <= quantidade; n++)
            faixa.Children.Add(Amostra(n, CoresDoAplicativo.Nome(n)));

        var painel = new StackPanel { Spacing = 8 };
        painel.Children.Add(faixa);

        // ------------------------------------------------------ personalizada
        // A personalizada que está valendo aparece como mais uma amostra, com o
        // aro: sem isso a pessoa não veria qual foi a cor que escolheu.
        var linha = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (CoresDoAplicativo.EhPersonalizada(Cor))
            linha.Children.Add(Amostra(Cor, CoresDoAplicativo.Hex(Cor)));

        var abrir = new Button { Content = _abrindoRoda ? "Fechar a roda de cores" : "Cor personalizada…" };
        abrir.Classes.Add("secundario");
        abrir.Classes.Add("compacto");
        abrir.Click += (_, _) =>
        {
            _abrindoRoda = !_abrindoRoda;
            Montar();
        };
        linha.Children.Add(abrir);
        painel.Children.Add(linha);

        if (_abrindoRoda)
            painel.Children.Add(Roda());

        Content = painel;
    }

    /// <summary>
    /// A roda de cores completa, a mesma do Briefing. Começa na cor que está
    /// valendo (ou, se for da lista, no tom de partida dela), e só grava
    /// quando a pessoa aperta "Usar esta cor" — arrastar pela roda não deve
    /// trocar a cor do cartão a cada pixel.
    /// </summary>
    private Control Roda()
    {
        var inicial = _naRoda
            ?? (CoresDoAplicativo.EhPersonalizada(Cor)
                    ? Color.Parse(CoresDoAplicativo.Hex(Cor))
                    : Cor >= 1 && Cor <= CoresDoAplicativo.Lista.Count
                        ? Color.Parse(CoresDoAplicativo.Lista[Cor - 1].Hex)
                        : Colors.Gray);

        var roda = new ColorView
        {
            Color = inicial,
            IsAlphaVisible = false,
            IsAlphaEnabled = false,
            Width = 260
        };
        roda.ColorChanged += (_, e) => _naRoda = e.NewColor;

        var usar = new Button { Content = "Usar esta cor", HorizontalAlignment = HorizontalAlignment.Right };
        usar.Classes.Add("primario");
        usar.Classes.Add("compacto");
        usar.Click += (_, _) =>
        {
            var c = roda.Color;
            _naRoda = null;
            Aplicar(CoresDoAplicativo.Personalizada(c.R, c.G, c.B));
        };

        var caixa = new StackPanel { Spacing = 8 };
        caixa.Children.Add(roda);
        caixa.Children.Add(usar);
        return caixa;
    }

    private Button Amostra(int cor, string dica)
    {
        var botao = new Button
        {
            Content = new AmostraDeCategoria { Cor = cor, Width = 20, Height = 20 }
        };
        botao.Classes.Add("amostraCor");
        botao.Classes.Set("selecionada", Cor == cor);
        ToolTip.SetTip(botao, dica);
        botao.Click += (_, _) => Aplicar(cor);
        return botao;
    }

    private void Aplicar(int cor)
    {
        if (Escolher?.CanExecute(cor) == true)
            Escolher.Execute(cor);

        Cor = cor;
    }
}
