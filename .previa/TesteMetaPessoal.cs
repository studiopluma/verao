using Verao.Core;

/// <summary>
/// Prova da meta pessoal da semana (Verao.Core/MetaPessoal.cs), com datas FIXAS: teste que depende de
/// DateTime.Today muda de resposta conforme o dia em que roda. Novembro de 2026 começa num domingo.
/// </summary>
public static class TesteMetaPessoal
{
    private static int _falhas;

    private static void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "  ok  " : " ERRO ")} {nome}{(ok || detalhe.Length == 0 ? "" : "  -> " + detalhe)}");
        if (!ok) _falhas++;
    }

    private static bool Perto(double a, double b) => Math.Abs(a - b) < 0.001;

    /// <summary>Um período de trabalho: dia, hora de início e duração em horas.</summary>
    private static MetaPessoal.Registro Hora(int dia, double horas, int inicio = 9) =>
        new(new DateTime(2026, 11, dia, inicio, 0, 0), new DateTime(2026, 11, dia, inicio, 0, 0).AddHours(horas));

    /// <summary>Uma semana inteira: as mesmas horas por dia, de segunda a sexta, a partir da segunda dada.</summary>
    private static IEnumerable<MetaPessoal.Registro> Semana(int segunda, double horasPorDia) =>
        Enumerable.Range(0, 5).Select(i => Hora(segunda + i, horasPorDia));

    public static int Rodar()
    {
        Console.WriteLine("== Meta pessoal da semana ==");
        var quarta18 = new DateOnly(2026, 11, 18);   // semana de 16 a 22; antes dela, as de 2 e 9 (e o domingo 1)

        // A. sugestão
        Confere("A1 sugerida = jornada × dias (8 × 5 = 40)", Perto(MetaPessoal.Sugerida(8, 5, quarta18), 40));
        Confere("A2 semana de 4 dias de trabalho = 32", Perto(MetaPessoal.Sugerida(8, 4, quarta18), 32));
        Confere("A3 feriado na quarta tira uma jornada (32)",
            Perto(MetaPessoal.Sugerida(8, 5, quarta18, [new DateOnly(2026, 11, 18)]), 32));
        Confere("A4 o controle começou numa quinta (01/10/2026): só quinta e sexta valem = 16",
            Perto(MetaPessoal.Sugerida(8, 5, new DateOnly(2026, 10, 2), null, new DateOnly(2026, 10, 1)), 16));

        // B. devido nas semanas anteriores do mês
        var semana1 = Semana(2, 8);   // 40 h
        var semana2Curta = Semana(9, 6.4);   // 32 h
        Confere("B1 deveu 8 h na segunda semana: máximo = 40 + 8",
            Perto(MetaPessoal.CalcularLimites(8, 5, semana1.Concat(semana2Curta), quarta18).Maximo, 48));

        var semana1Longa = Semana(2, 8.8);   // 44 h
        var semana2Normal = Semana(9, 7.2);   // 36 h
        Confere("B2 sobra de uma semana abate a falta de outra (44 + 36 = 80 = meta): devido 0",
            Perto(MetaPessoal.DevidoNoMes(8, 5, semana1Longa.Concat(semana2Normal), quarta18), 0));

        Confere("B3 passou da meta antes: devido nunca fica negativo",
            Perto(MetaPessoal.DevidoNoMes(8, 5, Semana(2, 10).Concat(Semana(9, 10)), quarta18), 0));

        Confere("B4 a semana de hoje não conta como anterior",
            Perto(MetaPessoal.DevidoNoMes(8, 5, Semana(16, 2), quarta18), 0));

        Confere("B5 semana sem nenhum registro não cria dívida (férias): só a de 2/11 tem registro (40 h), a de 9/11 é ignorada",
            Perto(MetaPessoal.DevidoNoMes(8, 5, Semana(2, 8), quarta18), 0));
        Confere("B5b se a semana de 2/11 fosse a única, com 20 h, a dívida seria só dela (20), e não de duas semanas (60)",
            Perto(MetaPessoal.DevidoNoMes(8, 5, Semana(2, 4), quarta18), 20));

        Confere("B6 dívida de um mês anterior não entra: dia 1 de dezembro é terça, a semana de hoje abre o mês",
            Perto(MetaPessoal.DevidoNoMes(8, 5, Semana(2, 4), new DateOnly(2026, 12, 2)), 0));

        Confere("B7 primeira semana da pessoa começou numa quarta (11/11): vale quarta a sexta = 24, fez 20, deve 4",
            Perto(MetaPessoal.DevidoNoMes(8, 5, [Hora(11, 8), Hora(12, 6), Hora(13, 6)], new DateOnly(2026, 11, 18)), 4));

        Confere("B8 domingo 01/11 trabalhado não vira dívida (semana sem dia útil)",
            Perto(MetaPessoal.DevidoNoMes(8, 5, [Hora(1, 3)], new DateOnly(2026, 11, 4)), 0));

        // C. a meta que vale
        var lim = MetaPessoal.CalcularLimites(8, 5, semana1.Concat(semana2Curta), quarta18);
        Confere("C1 sem meta da pessoa vale a sugerida (40)", Perto(MetaPessoal.Efetiva(null, lim), 40));
        Confere("C2 meta da pessoa abaixo do máximo vale (36)", Perto(MetaPessoal.Efetiva(36, lim), 36));
        Confere("C3 meta acima do máximo é limitada ao máximo (48)", Perto(MetaPessoal.Efetiva(60, lim), 48));
        Confere("C4 a meta pode subir até sugerida + devido (48)", Perto(MetaPessoal.Efetiva(48, lim), 48));

        // D. o que se guarda: vale só na semana
        var guardado = MetaPessoal.Guardar(new DateOnly(2026, 11, 16), 36.5);
        Confere("D1 guardada nesta semana volta (36,5)", MetaPessoal.LerGuardado(guardado, quarta18) is { } g && Perto(g, 36.5));
        Confere("D2 na semana seguinte já não vale", MetaPessoal.LerGuardado(guardado, new DateOnly(2026, 11, 25)) is null);
        Confere("D3 vazio e lixo não valem",
            MetaPessoal.LerGuardado("", quarta18) is null && MetaPessoal.LerGuardado("abc", quarta18) is null);

        // E. o que a pessoa digita
        Confere("E1 \"36\" = 36", MetaPessoal.Ler("36") is { } a && Perto(a, 36));
        Confere("E2 \"36,5\" = 36,5", MetaPessoal.Ler("36,5") is { } b && Perto(b, 36.5));
        Confere("E3 \"36.5\" = 36,5", MetaPessoal.Ler("36.5") is { } c && Perto(c, 36.5));
        Confere("E4 \"36:30\" = 36,5", MetaPessoal.Ler("36:30") is { } d && Perto(d, 36.5));
        Confere("E5 \"36h30\" = 36,5", MetaPessoal.Ler("36h30") is { } e && Perto(e, 36.5));
        Confere("E6 \"36h\" = 36", MetaPessoal.Ler("36h") is { } f && Perto(f, 36));
        Confere("E7 vazio, texto, negativo e minuto 75 não valem",
            MetaPessoal.Ler("") is null && MetaPessoal.Ler("abc") is null && MetaPessoal.Ler("-3") is null
            && MetaPessoal.Ler("3h75") is null);

        Console.WriteLine(_falhas == 0 ? "TUDO CERTO" : $"HÁ {_falhas} ERRO(S)");
        return _falhas == 0 ? 0 : 1;
    }
}
