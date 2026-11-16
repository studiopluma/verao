using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

/// <summary>
/// Experimento (não é o produto): o Avalonia desenha emoji COLORIDO nesta máquina, com a fonte da interface do Verão (Lexend,
/// que não tem emoji) e com a fonte de emoji do Windows? Foi a dúvida em aberto do PLANO-1.0 (seção 15). A imagem responde.
/// </summary>
public static class PreviaEmoji
{
    public static void Rodar(string pasta)
    {
        Directory.CreateDirectory(pasta);

        TextBlock Linha(string rotulo, string texto, string? fonte)
        {
            var tb = new TextBlock { Text = $"{rotulo}  {texto}", FontSize = 22, Margin = new Avalonia.Thickness(0, 4) };
            if (fonte is not null) tb.FontFamily = new FontFamily(fonte);
            else tb[!TextBlock.FontFamilyProperty] = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("FontUi");
            return tb;
        }

        const string amostra = "Bom dia ☀️ 😀 ❤️ 👍 ✅ 🏗️ 📐 🔥 🎉 🙏 💡 ⚠️ 👍🏽 🇧🇷";
        var painel = new StackPanel { Margin = new Avalonia.Thickness(20), Spacing = 2 };
        painel.Children.Add(Linha("fonte do Verão:", amostra, null));
        painel.Children.Add(Linha("Segoe UI Emoji:", amostra, "Segoe UI Emoji"));
        painel.Children.Add(Linha("Segoe UI Symbol:", "☀ ❤ ✔ ⚠ ✏ ⚙", "Segoe UI Symbol"));

        var janela = new Window { Width = 900, Height = 220, Background = Brushes.White, Content = painel };
        janela.Show();
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        janela.CaptureRenderedFrame()?.Save(Path.Combine(pasta, "emoji-teste-de-fonte.png"), new PngBitmapEncoderOptions());
        janela.Close();
        Console.WriteLine("Captura em " + pasta);
    }
}
