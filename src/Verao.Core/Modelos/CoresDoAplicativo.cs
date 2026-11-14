namespace Verao.Core.Modelos;

/// <summary>
/// A lista de cores que o aplicativo usa para separar coisas umas das outras:
/// as categorias do Financeiro (pizza), as tarefas (pizza do Tempo e a etiqueta
/// do cartão) e os projetos (etiqueta do cartão). Uma lista só, para a mesma
/// cor querer dizer a mesma coisa em qualquer tela.
///
/// Quem guarda a cor de alguma coisa guarda um número (<see cref="int"/>), e
/// nunca o tom: o tom que aparece na tela muda com a hora do dia, porque cada
/// cor é puxada até um contraste mínimo sobre o fundo daquele momento
/// (ver Tema/Paleta.cs). O número quer dizer:
///
///   0                          sem cor escolhida — a tela usa uma automática
///   1 a <see cref="Quantidade"/>   a posição na lista abaixo
///   a partir de 0x1000000      cor personalizada: o 0x1000000 liga a marca, e
///                              os 24 bits de baixo são o vermelho, o verde e
///                              o azul. Cabe num inteiro de 32 bits, então a
///                              coluna que já existia (integer) serve — não
///                              foi preciso mudar o servidor para as categorias.
///
/// A ORDEM da lista importa: as dez primeiras são as dez mais distantes entre
/// si (o Financeiro usa só elas), e as dez seguintes completam as vinte do
/// Tempo. Foram escolhidas por distância de cor (CIELAB) a partir do terracota
/// da marca, sempre com contraste mínimo de 3:1 sobre o fundo claro; trocar a
/// ordem faz duas categorias vizinhas ficarem parecidas.
/// </summary>
public static class CoresDoAplicativo
{
    /// <summary>Quantas cores o Financeiro oferece às categorias.</summary>
    public const int ParaCategorias = 10;

    /// <summary>Quantas cores o Tempo, as tarefas e os projetos oferecem.</summary>
    public const int Quantidade = 20;

    /// <summary>O bit que marca "personalizada": 0x1000000.</summary>
    private const int MarcaPersonalizada = 1 << 24;

    public static readonly IReadOnlyList<(string Nome, string Hex)> Lista =
    [
        ("Terracota", "#A65B44"),
        ("Azul",      "#0084E5"),
        ("Verde",     "#009550"),
        ("Ameixa",    "#92277B"),
        ("Petróleo",  "#1D5D67"),
        ("Oliva",     "#8A8409"),
        ("Malva",     "#987792"),
        ("Cáqui",     "#838360"),
        ("Rosa",      "#DB4F76"),
        ("Lilás",     "#946ED1"),
        // A partir daqui: só o Tempo, as tarefas e os projetos.
        ("Âmbar",     "#B7711D"),
        ("Índigo",    "#42528A"),
        ("Musgo",     "#3A5E09"),
        ("Turquesa",  "#24917C"),
        ("Céu",       "#2889BA"),
        ("Vinho",     "#883C52"),
        ("Carmim",    "#A2232C"),
        ("Bronze",    "#6C501B"),
        ("Ferrugem",  "#923804"),
        ("Cobalto",   "#2E4EAC"),
    ];

    public static bool EhPersonalizada(int cor) =>
        cor >= MarcaPersonalizada && cor <= (MarcaPersonalizada | 0xFFFFFF);

    public static int Personalizada(byte vermelho, byte verde, byte azul) =>
        MarcaPersonalizada | (vermelho << 16) | (verde << 8) | azul;

    public static (byte Vermelho, byte Verde, byte Azul) Rgb(int personalizada) =>
        ((byte)(personalizada >> 16), (byte)(personalizada >> 8), (byte)personalizada);

    /// <summary>
    /// Escreve a cor personalizada do jeito que a pessoa digita: "#RRGGBB".
    /// </summary>
    public static string Hex(int personalizada)
    {
        var (r, g, b) = Rgb(personalizada);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    /// <summary>
    /// Lê "#RRGGBB", "RRGGBB" ou "#RGB". Devolve falso para qualquer outra
    /// coisa — quem digita a cor erra, e o campo não deve aceitar o erro em
    /// silêncio.
    /// </summary>
    public static bool TentarLerHex(string? texto, out int cor)
    {
        cor = 0;
        var t = (texto ?? "").Trim().TrimStart('#');

        if (t.Length == 3)
            t = string.Concat(t.Select(c => $"{c}{c}"));

        if (t.Length != 6 || !t.All(Uri.IsHexDigit)) return false;

        cor = Personalizada(
            Convert.ToByte(t[..2], 16), Convert.ToByte(t[2..4], 16), Convert.ToByte(t[4..], 16));
        return true;
    }

    /// <summary>
    /// Deixa só valores que fazem sentido. Algo fora da lista (uma versão
    /// futura que ofereça mais cores, um dado estragado) vira "sem cor", e a
    /// tela usa a automática — melhor que um quadradinho transparente.
    /// </summary>
    public static int Normalizar(int cor, int limite = Quantidade) =>
        EhPersonalizada(cor) || (cor >= 1 && cor <= limite) ? cor : 0;

    /// <summary>
    /// A cor que vale quando ninguém escolheu uma: sai do identificador, e por
    /// isso é sempre a mesma para o mesmo item, em qualquer computador. As
    /// cores novas nascem diferentes umas das outras (o repositório escolhe a
    /// menos usada); isto só cobre o que veio de outra versão do aplicativo.
    /// </summary>
    public static int Automatica(Guid id, int limite = Quantidade)
    {
        var bytes = id.ToByteArray();
        var n = BitConverter.ToUInt32(bytes, 0);
        return (int)(n % (uint)limite) + 1;
    }

    /// <summary>A cor que a tela deve usar: a escolhida, ou a automática.</summary>
    public static int Valer(int cor, Guid id, int limite = Quantidade)
    {
        var n = Normalizar(cor, limite);
        return n != 0 ? n : Automatica(id, limite);
    }

    /// <summary>Nome para a dica ao apontar o mouse: "Terracota", "#3A7BD5".</summary>
    public static string Nome(int cor) =>
        EhPersonalizada(cor) ? Hex(cor)
        : cor >= 1 && cor <= Lista.Count ? Lista[cor - 1].Nome
        : "Automática";
}
