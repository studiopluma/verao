using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Verao.App.Tutoriais;

/// <summary>
/// Acha, na tela que está aberta, o controle que um passo do guia quer destacar (ver
/// <see cref="PassoDoTutorial"/> para a forma do alvo). Procura pelo que a pessoa VÊ: o texto do botão, o
/// texto de sugestão da caixa, ou o <c>Name</c>. Assim o guia não obriga nenhuma tela a carregar marcações
/// próprias, e uma tela nova ganha destaque só de escrever o texto do botão no catálogo.
///
/// Só vale controle que está VISÍVEL de verdade (ele e todos os pais) e com tamanho: o mesmo texto pode existir
/// em uma aba escondida, e destacar o que não se vê deixaria o balão apontando para o nada.
/// </summary>
public static class GuiaDeAlvos
{
    public const string Botao = "botao";
    public const string Campo = "campo";
    public const string Nome = "nome";

    /// <summary>Separa "tipo:valor". Nulo quando o alvo não tem a forma certa (ou está vazio).</summary>
    public static (string Tipo, string Valor)? Ler(string alvo)
    {
        var i = alvo.IndexOf(':');
        if (i <= 0 || i == alvo.Length - 1) return null;

        var tipo = alvo[..i].Trim().ToLowerInvariant();
        var valor = alvo[(i + 1)..].Trim();
        return tipo is Botao or Campo or Nome && valor.Length > 0 ? (tipo, valor) : null;
    }

    private static bool Igual(string? a, string b) =>
        a is not null && string.Equals(a.Trim(), b, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>O primeiro controle visível, de cima para baixo, que bate com o alvo. Nulo se não houver.</summary>
    public static Control? Achar(Visual raiz, string alvo)
    {
        if (Ler(alvo) is not { } a) return null;

        foreach (var visual in raiz.GetVisualDescendants())
        {
            if (visual is not Control c || !c.IsEffectivelyVisible || c.Bounds.Width <= 0 || c.Bounds.Height <= 0)
                continue;

            var bate = a.Tipo switch
            {
                Botao => c is ContentControl { Content: string texto } && Igual(texto, a.Valor),
                Campo => c is TextBox t && Igual(t.PlaceholderText, a.Valor),
                Nome => Igual(c.Name, a.Valor),
                _ => false
            };

            if (bate) return c;
        }

        return null;
    }
}
