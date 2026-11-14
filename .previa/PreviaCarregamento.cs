using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

/// <summary>
/// Desenho (só visual, não é o produto) das duas opções da tela de carregamento ao abrir o Verão (C7), para o dono
/// escolher olhando: A = tela própria com a marca grande; B = a própria janela de entrada, com os passos.
/// </summary>
public static class PreviaCarregamento
{
    private static IBrush Pincel(string chave) => (IBrush)Application.Current!.FindResource(chave)!;

    private static TextBlock Texto(string t, double tam, bool negrito = false, string cor = "Texto", Thickness? margem = null,
                                   HorizontalAlignment h = HorizontalAlignment.Left, string? fonte = null)
    {
        var tb = new TextBlock { Text = t, FontSize = tam, Foreground = Pincel(cor), HorizontalAlignment = h, TextWrapping = TextWrapping.Wrap };
        if (negrito) tb.FontWeight = FontWeight.Bold;
        if (margem is { } m) tb.Margin = m;
        if (fonte is not null) tb[!TextBlock.FontFamilyProperty] = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension(fonte);
        return tb;
    }

    private static Border Marca(double lado, double fonte) => new()
    {
        Width = lado, Height = lado, CornerRadius = new CornerRadius(lado * 0.32), Background = Pincel("Marca"),
        Child = new TextBlock
        {
            Text = "Verão", FontSize = fonte * 0.8, FontWeight = FontWeight.Bold, Foreground = Pincel("SobreMarca"),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        }
    };

    private static ProgressBar Barra(double valor, double largura) => new()
    {
        Minimum = 0, Maximum = 100, Value = valor, Width = largura, Height = 6, CornerRadius = new CornerRadius(3),
        Foreground = Pincel("Marca"), Background = Pincel("Linha"), HorizontalAlignment = HorizontalAlignment.Center
    };

    /// <summary>Opção A: uma tela só para carregar, com a marca no centro e o passo atual embaixo.</summary>
    private static Control OpcaoA(string passo, double valor)
    {
        var centro = new StackPanel { Spacing = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        centro.Children.Add(new Border { Child = Marca(110, 30), HorizontalAlignment = HorizontalAlignment.Center });
        centro.Children.Add(Texto("Verão", 30, true, "Texto", new Thickness(0, 4, 0, 0), HorizontalAlignment.Center, "FontTitulo"));
        centro.Children.Add(Barra(valor, 300));
        centro.Children.Add(Texto(passo, 13, false, "Texto2", null, HorizontalAlignment.Center));
        return new Border { Background = Pincel("Fundo"), Child = centro };
    }

    private static Control Passo(string estado, string texto)
    {
        var (sinal, cor, peso) = estado switch
        {
            "feito" => ("✓", "Bom", false),
            "agora" => ("●", "Marca", true),
            _ => ("○", "Texto3", false),
        };
        var linha = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        linha.Children.Add(Texto(sinal, 14, true, cor));
        linha.Children.Add(Texto(texto, 13, peso, estado == "espera" ? "Texto3" : "Texto"));
        return linha;
    }

    /// <summary>Opção B: a mesma moldura da janela de entrada, mas com os passos no lugar do formulário.</summary>
    private static Control OpcaoB(string a, string b, string c, double valor)
    {
        var raiz = new StackPanel { Margin = new Thickness(34, 48, 34, 34), Spacing = 22 };

        var marca = new StackPanel { Spacing = 14 };
        marca.Children.Add(Marca(62, 18));
        var titulos = new StackPanel { Spacing = 4 };
        titulos.Children.Add(Texto("Abrindo o Verão", 26, true, "Texto", null, HorizontalAlignment.Left, "FontTitulo"));
        titulos.Children.Add(Texto("Só um instante: estamos preparando o escritório.", 13, false, "Texto2"));
        marca.Children.Add(titulos);
        raiz.Children.Add(marca);

        var cartao = new StackPanel { Spacing = 14 };
        cartao.Children.Add(Barra(valor, 330));
        cartao.Children.Add(Passo(a, "Conferindo a sua conta"));
        cartao.Children.Add(Passo(b, "Trazendo os dados do escritório"));
        cartao.Children.Add(Passo(c, "Abrindo as telas"));
        raiz.Children.Add(new Border
        {
            Background = Pincel("Superficie"), BorderBrush = Pincel("Linha"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18), Padding = new Thickness(24, 22), Child = cartao
        });
        raiz.Children.Add(Texto("Se a internet estiver lenta, isto pode levar alguns segundos mais.", 11, false, "Texto3"));
        return new Border { Background = Pincel("Fundo"), Child = raiz };
    }

    private static void Foto(string pasta, string nome, Control conteudo, int largura, int altura)
    {
        var janela = new Window { Width = largura, Height = altura, Content = conteudo };
        janela.Show();
        janela.CaptureRenderedFrame()?.Save(Path.Combine(pasta, nome + ".png"), new PngBitmapEncoderOptions());
        janela.Close();
    }

    /// <summary>A janela de entrada DE VERDADE (a do aplicativo), com a logo e com os passos.</summary>
    public static void RodarReal(string pasta)
    {
        Directory.CreateDirectory(pasta);
        foreach (var (nome, etapa) in new[] { ("entrada-formulario", -1), ("entrada-abrindo-1", 0), ("entrada-abrindo-2", 1), ("entrada-abrindo-3", 2) })
        {
            var vm = new Verao.App.ViewModels.EntradaViewModel();
            if (etapa >= 0) vm.ComecarEtapa(etapa);
            var janela = new Verao.App.Views.JanelaEntrada { DataContext = vm };
            janela.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            janela.CaptureRenderedFrame()?.Save(Path.Combine(pasta, nome + ".png"), new PngBitmapEncoderOptions());
            janela.Close();
        }
        Console.WriteLine("Capturas reais em " + pasta);
    }

    public static void Rodar(string pasta)
    {
        Directory.CreateDirectory(pasta);
        Foto(pasta, "carregamento-A-tela-propria", OpcaoA("Trazendo os dados do escritório…", 55), 560, 420);
        Foto(pasta, "carregamento-B-janela-de-entrada", OpcaoB("feito", "agora", "espera", 55), 460, 600);
        Console.WriteLine("Capturas em " + pasta);
    }
}
