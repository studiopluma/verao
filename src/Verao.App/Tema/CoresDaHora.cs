using Avalonia;
using Avalonia.Media;
using Verao.Core.Modelos;

namespace Verao.App.Tema;

/// <summary>
/// Do número que se guarda ("a cor 7 da lista", ou uma personalizada) ao
/// pincel que se desenha agora. É a ponte entre <see cref="CoresDoAplicativo"/>
/// (o que o banco sabe) e a <see cref="Paleta"/> (o tom de cada hora).
///
/// As cores da lista já saem prontas da paleta da hora (chaves "Cat1" a
/// "Cat20"). A personalizada não está na paleta, então passa pela mesma conta
/// aqui: é puxada até 3,0 de contraste sobre o fundo de agora, só na
/// luminosidade — o matiz que a pessoa escolheu não muda. Sem isso, um cinza
/// claro escolhido de manhã sumiria no fundo claro, e um azul-marinho à noite
/// sumiria no escuro.
/// </summary>
internal static class CoresDaHora
{
    /// <summary>Zero (ou um valor que não existe) é "sem cor": um cinza neutro.</summary>
    public static IBrush Pincel(int cor)
    {
        if (CoresDoAplicativo.EhPersonalizada(cor))
        {
            var (r, g, b) = CoresDoAplicativo.Rgb(cor);
            var fundo = (Recurso("Fundo") as ISolidColorBrush)?.Color ?? Colors.White;
            var escurecer = Cor.Luz(fundo) > 0.4;
            return new SolidColorBrush(Cor.Ajustar(Color.FromRgb(r, g, b), fundo, 3.0, escurecer));
        }

        var n = CoresDoAplicativo.Normalizar(cor);
        return Recurso(n == 0 ? "LinhaForte" : $"Cat{n}") as IBrush ?? Brushes.Gray;
    }

    /// <summary>
    /// A cor do texto que vai SOBRE uma pastilha desta cor, com 4,5:1 de
    /// contraste no mínimo. Tenta o branco, depois o tom escuro da casa, depois
    /// o preto — e para no primeiro que passa. Para qualquer cor, o melhor de
    /// branco e preto passa de 4,58, então sempre há resposta; o tom escuro da
    /// casa fica no meio só para o texto não ser preto puro quando não precisa.
    /// </summary>
    public static Color TintaSobre(Color fundo)
    {
        foreach (var tinta in new[] { Colors.White, Color.Parse("#1F1B18"), Colors.Black })
            if (Cor.Contraste(tinta, fundo) >= 4.5) return tinta;

        return Colors.Black;
    }

    private static object? Recurso(string chave) =>
        Application.Current?.Resources.TryGetResource(chave, null, out var valor) == true ? valor : null;
}
