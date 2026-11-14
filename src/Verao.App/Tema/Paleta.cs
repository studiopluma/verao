using Avalonia.Media;
using Verao.Core.Modelos;

namespace Verao.App.Tema;

/// <summary>
/// As vinte e seis cores do Verão, calculadas a partir da hora.
///
/// Só TRÊS valores são escritos por hora — fundo, superfície e marca. Os
/// outros vinte e três saem de conta a partir deles, com o contraste como
/// condição, não como conferência. Foi assim de propósito: uma tabela com
/// vinte e cinco cores × vinte e quatro horas seria impossível de manter
/// coerente, e o primeiro erro só apareceria às três da manhã.
///
/// O dia tem dois modos. Ao amanhecer o escritório apaga a luz; ao
/// anoitecer, acende. A virada é um interruptor no crepúsculo, e não uma
/// passagem suave: passar devagar do claro ao escuro obrigaria o texto a
/// atravessar um cinza-médio em que nada se lê.
/// </summary>
internal static class Paleta
{
    // Ficam em Sol.cs: são a escala em que estas tabelas foram escritas, e é
    // o Sol que traduz a hora do relógio para ela.
    public const double Aurora = Sol.Aurora;
    public const double Crepusculo = Sol.Crepusculo;

    private static Color C(string s) => Color.Parse(s);

    // (hora, fundo, superfície, marca). A marca aqui é o matiz desejado, não
    // o valor final: ela ainda passa pelo ajuste de contraste lá embaixo.
    private static readonly (double H, string Fundo, string Sup, string Marca)[] Claro =
    [
        (Aurora,     "#F1F0F1", "#FBFBFC", "#A8695F"),
        (10.0,       "#F3F2F1", "#FDFDFC", "#B06A5C"),
        (14.0,       "#F5F4F1", "#FEFDFB", "#B76B57"),
        (18.0,       "#F6F3EE", "#FFFCF7", "#BB6F58"),
        (Crepusculo, "#EDE5DC", "#FAF4EC", "#B25E43"),
    ];

    // Depois da meia-noite as horas continuam contando (26 = 02:00), para a
    // interpolação não ter de tratar a virada do dia como caso especial.
    private static readonly (double H, string Fundo, string Sup, string Marca)[] Escuro =
    [
        (Crepusculo,  "#241E20", "#2F2829", "#D08466"),
        (22.0,        "#1B181D", "#252126", "#CC7E62"),
        (26.0,        "#161418", "#201D21", "#C87A5E"),
        (24 + Aurora, "#1D1A20", "#272329", "#CE8064"),
    ];

    private static readonly Color TintaClara = C("#1F1B18");
    private static readonly Color TintaEscura = C("#F0EAE5");

    /// <summary>No escuro o texto sobre a marca não é branco: é este preto quente.</summary>
    private static readonly Color SobreNoEscuro = C("#241E1A");

    public static bool EhNoite(double hora) => hora < Aurora || hora >= Crepusculo;

    private static (Color fundo, Color sup, Color marca) Bases(double hora, bool escuro)
    {
        var ch = escuro ? Escuro : Claro;
        var h = escuro && hora < Aurora ? hora + 24 : hora;

        var (a, b, t) = (ch[0], ch[0], 0.0);
        if (h >= ch[^1].H) (a, b) = (ch[^1], ch[^1]);
        else
            for (var i = 0; i < ch.Length - 1; i++)
                if (h >= ch[i].H && h <= ch[i + 1].H)
                {
                    (a, b) = (ch[i], ch[i + 1]);
                    t = (h - a.H) / (b.H - a.H);
                    break;
                }

        return (Cor.Misturar(C(a.Fundo), C(b.Fundo), t),
                Cor.Misturar(C(a.Sup), C(b.Sup), t),
                Cor.Misturar(C(a.Marca), C(b.Marca), t));
    }

    /// <summary>As vinte e seis cores da hora pedida, prontas para o dicionário.</summary>
    public static Dictionary<string, Color> Para(double hora)
    {
        var escuro = EhNoite(hora);
        var (fundo, sup, marcaBruta) = Bases(hora, escuro);

        var tinta = escuro ? TintaEscura : TintaClara;
        var sobre = escuro ? SobreNoEscuro : Colors.White;
        var claro = !escuro;   // "escurecer?" é sempre isto

        var p = new Dictionary<string, Color>(26)
        {
            ["Fundo"] = fundo,
            ["Superficie"] = sup,
            ["SuperficieAlta"] = Cor.Misturar(sup, escuro ? tinta : Colors.White, escuro ? 0.10 : 0.55),
            ["Linha"] = Cor.Misturar(sup, tinta, escuro ? 0.14 : 0.11),
            ["Realce"] = Cor.Misturar(fundo, tinta, escuro ? 0.07 : 0.05),

            // Os três níveis de texto são a mesma tinta, diluída no fundo em
            // proporções diferentes e depois puxada de volta até o contraste
            // que o nível exige. Diluir sem puxar de volta é o que produz o
            // terceiro nível ilegível que quase todo aplicativo tem.
            ["Texto"] = Cor.Ajustar(tinta, sup, 12.0, claro),
            ["Texto2"] = Cor.Ajustar(Cor.Misturar(tinta, fundo, 0.30), fundo, 7.0, claro),
            ["Texto3"] = Cor.Ajustar(Cor.Misturar(tinta, fundo, 0.52), fundo, 4.6, claro),

            // Não é texto: é o polegar da rolagem e a borda que reage ao
            // mouse. Por isso 3,0 — o mínimo do WCAG para coisa que não se lê.
            ["LinhaForte"] = Cor.Ajustar(Cor.Misturar(tinta, fundo, 0.66), fundo, 3.0, claro),
        };

        // A marca é escolhida no olho e corrigida na conta: o terracota que a
        // casa usa é claro demais para receber texto branco, então ele desce
        // até o branco em cima dele dar 5,0. Às 18h isto devolve #A65B44.
        var marca = Cor.Afastar(marcaBruta, sobre, 5.0, escuro);
        p["Marca"] = marca;
        p["MarcaSuave"] = Cor.Misturar(sup, marca, escuro ? 0.20 : 0.14);
        p["MarcaForte"] = Cor.Ajustar(marca, p["MarcaSuave"], 4.5, claro);
        p["SobreMarca"] = sobre;

        // O subtítulo sobre a marca: o mais próximo da cor do fundo que ainda
        // passa. Com a marca neste tom sobra pouca faixa, e o resultado fica
        // quase igual ao SobreMarca — é a conta dizendo que, aqui, o que
        // separa título de subtítulo tem de ser tamanho, não cor.
        var t2 = 1.0;
        while (t2 > 0 && Cor.Contraste(Cor.Misturar(marca, sobre, t2 - 0.02), marca) >= 4.5)
            t2 -= 0.02;
        p["SobreMarcaFraca"] = Cor.Misturar(marca, sobre, t2);

        // Campos e selos dentro de um bloco de marca. Eles se afastam do
        // texto que levam em cima, e não da marca: no claro isso é descer,
        // no escuro é subir.
        p["MarcaVeu"] = Cor.Afastar(marca, sobre, 7.5, escuro);
        p["MarcaVeu2"] = Cor.Afastar(marca, sobre, 8.8, escuro);
        p["MarcaVeuLinha"] = Cor.Ajustar(Cor.Misturar(p["MarcaVeu"], sobre, 0.45),
                                         p["MarcaVeu"], 3.0, escuro);

        // Sinal não é marca: atraso, atenção e conclusão têm cor própria, e
        // cada uma é puxada até 4,5 sobre o fundo da hora.
        p["Alerta"] = Cor.Ajustar(C("#9E3B4E"), fundo, 4.5, claro);
        p["Atencao"] = Cor.Ajustar(C("#A8802F"), fundo, 4.5, claro);
        p["Bom"] = Cor.Ajustar(C("#5F7F63"), fundo, 4.5, claro);
        p["AlertaSuave"] = Cor.Misturar(sup, p["Alerta"], escuro ? 0.20 : 0.12);

        // Único tom novo para a escala de temperatura do lead (Acompanhamento
        // e Briefing): o azul de "muito frio". Os outros quatro níveis já
        // tinham cor que serve — Bom (verde-azulado) para "frio", neutro
        // (Texto3) para "morno", Atencao para "quente" e Alerta para "muito
        // quente" — então a escala inteira custou uma chave só, não cinco.
        p["Gelo"] = Cor.Ajustar(C("#3D6E9E"), fundo, 4.5, claro);

        // As vinte cores de separar coisas — categorias do Financeiro (as dez
        // primeiras), tarefas e projetos (as vinte). Cada uma é puxada até 3,0
        // sobre o fundo da hora: é preenchimento de gráfico, não texto, e 3,0
        // é o mínimo do WCAG para o que não se lê (o mesmo da LinhaForte).
        // Quem guarda a cor de alguma coisa guarda o número (1 a 20), nunca o
        // tom: o tom muda com a hora. A lista e a ordem moram em
        // CoresDoAplicativo, que o resto do aplicativo também lê.
        for (var i = 0; i < CoresDoAplicativo.Lista.Count; i++)
            p[$"Cat{i + 1}"] = Cor.Ajustar(C(CoresDoAplicativo.Lista[i].Hex), fundo, 3.0, claro);

        return p;
    }
}
