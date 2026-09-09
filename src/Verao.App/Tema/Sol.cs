using Avalonia.Platform;

namespace Verao.App.Tema;

/// <summary>
/// O nascer e o pôr do sol de verdade, no lugar onde a pessoa está.
///
/// O Verão se chama Verão: um aplicativo com esse nome anoitecendo às 19h36 em
/// junho, quando lá fora escureceu às 17h25, erra por uma hora e meia — todo
/// dia, e justo na estação que dá nome a ele.
///
/// A conta é o algoritmo do NOAA, que é a referência pública para isto. Ele
/// não precisa de rede nem de serviço nenhum: dia do ano, latitude, longitude.
/// </summary>
internal static class Sol
{
    /// <summary>
    /// As horas em que o aplicativo *pensa* que o sol nasce e se põe. Todas as
    /// tabelas de cor e de céu são escritas nesta escala; o sol de verdade
    /// entra esticando o tempo até caber nela, e não reescrevendo as tabelas.
    /// </summary>
    public const double Aurora = 6 + 12 / 60.0;
    public const double Crepusculo = 19 + 36 / 60.0;

    private static (double lat, double lon)? _lugar;
    private static DateOnly _dia;
    private static (double nascer, double por)? _hoje;

    /// <summary>
    /// Onde a pessoa está. Sai do fuso horário do computador: o banco de fusos
    /// da IANA traz a coordenada da cidade de referência de cada um, então
    /// "America/Sao_Paulo" já vem com a latitude de São Paulo.
    ///
    /// Não é o endereço exato, e não precisa ser. Dentro de um mesmo fuso o
    /// erro é de minutos — em Belo Horizonte contra São Paulo, treze. Para a
    /// cor do fundo isso não existe, e a alternativa (pedir localização) custa
    /// uma permissão que a maioria mantém desligada.
    /// </summary>
    public static (double lat, double lon)? Lugar => _lugar ??= Descobrir();

    private static (double lat, double lon)? Descobrir()
    {
        try
        {
            var id = TimeZoneInfo.Local.Id;
            if (!TimeZoneInfo.TryConvertWindowsIdToIanaId(id, out var iana))
                iana = id;   // fora do Windows o Id já é o da IANA

            using var fluxo = AssetLoader.Open(new Uri("avares://Verao/Assets/fusos.csv"));
            using var leitor = new StreamReader(fluxo);

            while (leitor.ReadLine() is { } linha)
            {
                if (linha.Length == 0 || linha[0] == '#') continue;
                var p = linha.Split(',');
                if (p.Length != 3 || !p[0].Equals(iana, StringComparison.OrdinalIgnoreCase)) continue;
                if (double.TryParse(p[1], System.Globalization.CultureInfo.InvariantCulture, out var la) &&
                    double.TryParse(p[2], System.Globalization.CultureInfo.InvariantCulture, out var lo))
                    return (la, lo);
            }
        }
        catch { /* sem lugar, o aplicativo cai nas horas fixas */ }
        return null;
    }

    /// <summary>Nascer e pôr de hoje, em horas locais decimais.</summary>
    public static (double nascer, double por)? Hoje()
    {
        var hoje = DateOnly.FromDateTime(DateTime.Now);
        if (_hoje is not null && _dia == hoje) return _hoje;

        _dia = hoje;
        _hoje = Lugar is { } l ? Calcular(hoje, l.lat, l.lon) : null;
        return _hoje;
    }

    private static (double nascer, double por)? Calcular(DateOnly dia, double lat, double lon)
    {
        var n = dia.DayOfYear;
        var g = 2 * Math.PI / 365 * (n - 1 + 0.5);

        // Equação do tempo: o sol "adianta" e "atrasa" ao longo do ano porque a
        // órbita não é circular e o eixo é inclinado. Chega a dezesseis minutos.
        var eq = 229.18 * (0.000075 + 0.001868 * Math.Cos(g) - 0.032077 * Math.Sin(g)
                           - 0.014615 * Math.Cos(2 * g) - 0.040849 * Math.Sin(2 * g));

        var dec = 0.006918 - 0.399912 * Math.Cos(g) + 0.070257 * Math.Sin(g)
                  - 0.006758 * Math.Cos(2 * g) + 0.000907 * Math.Sin(2 * g)
                  - 0.002697 * Math.Cos(3 * g) + 0.00148 * Math.Sin(3 * g);

        var la = lat * Math.PI / 180;

        // 90,833° e não 90°: o disco do sol tem tamanho, e a atmosfera o levanta
        // um pouco. É a diferença entre "o centro cruzou o horizonte" e "sumiu".
        var c = Math.Cos(90.833 * Math.PI / 180) / (Math.Cos(la) * Math.Cos(dec))
                - Math.Tan(la) * Math.Tan(dec);

        // Sol da meia-noite ou noite polar: não há nascer nem pôr neste dia.
        if (c is < -1 or > 1) return null;

        var ha = Math.Acos(c) * 180 / Math.PI;
        var fuso = TimeZoneInfo.Local.GetUtcOffset(dia.ToDateTime(TimeOnly.MinValue)).TotalHours;

        var nascer = (720 - 4 * (lon + ha) - eq) / 60 + fuso;
        var por = (720 - 4 * (lon - ha) - eq) / 60 + fuso;

        static double Volta(double h) => (h % 24 + 24) % 24;
        return (Volta(nascer), Volta(por));
    }

    /// <summary>
    /// Traduz a hora do relógio para a escala em que as tabelas foram escritas:
    /// o nascer de verdade vira <see cref="Aurora"/> e o pôr vira
    /// <see cref="Crepusculo"/>, e o que está no meio é esticado junto.
    ///
    /// Assim o dia inteiro do aplicativo acompanha a estação sem que nenhuma
    /// das duas tabelas — a das cores e a do céu — precise ser reescrita. Em
    /// dezembro o app clareia mais cedo e escurece mais tarde porque o dia
    /// real é mais longo, não porque alguém somou uma hora em algum lugar.
    ///
    /// Sem lugar conhecido, ou em latitude polar, devolve a hora como está: o
    /// comportamento antigo, de horas fixas.
    /// </summary>
    public static double Canonica(double hora)
    {
        if (Hoje() is not { } s) return hora;

        var diaReal = s.por - s.nascer;
        var noiteReal = 24 - diaReal;
        if (diaReal <= 0.5 || noiteReal <= 0.5) return hora;

        const double DiaTabela = Crepusculo - Aurora;
        var noiteTabela = 24 - DiaTabela;

        if (hora >= s.nascer && hora < s.por)
            return Aurora + (hora - s.nascer) / diaReal * DiaTabela;

        // Noite: conta a partir do pôr do sol, dando a volta na meia-noite.
        var desde = hora >= s.por ? hora - s.por : hora + 24 - s.por;
        return (Crepusculo + desde / noiteReal * noiteTabela) % 24;
    }

    /// <summary>
    /// Uma frase curta com o nascer e o pôr de hoje, para a tela mostrar. É o
    /// que permite conferir a conta sem abrir o código: se disser um horário
    /// que não é o da janela, está errado.
    /// </summary>
    public static string? Resumo()
    {
        if (Hoje() is not { } s) return null;

        static string Hhmm(double h)
        {
            var t = TimeSpan.FromHours(h);
            return $"{t.Hours:00}h{t.Minutes:00}";
        }

        var agora = DateTime.Now.TimeOfDay.TotalHours;
        var verbo = agora >= s.por || agora < s.nascer ? "se pôs" : "se põe";
        return $"Aqui o sol nasceu às {Hhmm(s.nascer)} e {verbo} às {Hhmm(s.por)}.";
    }
}
