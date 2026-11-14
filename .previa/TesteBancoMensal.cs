using Verao.Core;
using Verao.Data;

/// <summary>
/// Prova do banco de horas MENSAL (Verao.Core/BancoDeHoras.cs) e do que o Salário paga a partir dele.
/// Datas FIXAS (teste que usa DateTime.Today muda de resposta conforme o dia). Calendário de 2026:
/// outubro começa numa quinta; novembro, num domingo (segundas: 2, 9, 16, 23 e 30); dezembro, numa terça.
/// Jornada de 4 h × 5 dias = 20 h por semana, para as contas ficarem curtas.
/// </summary>
public static class TesteBancoMensal
{
    private static int _falhas;

    private static void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "  ok  " : " ERRO ")} {nome}{(ok || detalhe.Length == 0 ? "" : "  -> " + detalhe)}");
        if (!ok) _falhas++;
    }

    private static bool Perto(double a, double b) => Math.Abs(a - b) < 0.001;

    private static BancoDeHoras.Entrada E(int mes, int dia, double horas, int inicio = 9) =>
        new(new DateTime(2026, mes, dia, inicio, 0, 0), new DateTime(2026, mes, dia, inicio, 0, 0).AddHours(horas), true);

    /// <summary>Segunda a sexta, as mesmas horas por dia, a partir da segunda dada.</summary>
    private static IEnumerable<BancoDeHoras.Entrada> Semana(int mes, int segunda, double horasPorDia) =>
        Enumerable.Range(0, 5).Select(i => E(mes, segunda + i, horasPorDia));

    /// <summary>Novembro com as quatro semanas cheias (2, 9, 16 e 23): 80 h, meta 80 h.</summary>
    private static IEnumerable<BancoDeHoras.Entrada> NovembroCheio() =>
        Semana(11, 2, 4).Concat(Semana(11, 9, 4)).Concat(Semana(11, 16, 4)).Concat(Semana(11, 23, 4));

    private static BancoDeHoras.Mes Mes(BancoDeHoras.Resultado r, int numero) => r.Meses.First(m => m.Numero == numero);

    public static int Rodar(Repositorio repo, Banco banco)
    {
        Console.WriteLine("== Banco de horas mensal ==");
        var depoisDeNovembro = new DateOnly(2026, 12, 1);

        // A. a hora extra só existe com o mês fechado
        var aberto = BancoDeHoras.Processar(4, 5, NovembroCheio().Append(E(11, 7, 4)), new DateOnly(2026, 11, 29));
        Confere("A1 mês ainda aberto: 4 h a mais no sábado, e nada é extra ainda",
            !Mes(aberto, 11).Encerrado && Perto(Mes(aberto, 11).Extras, 0) && aberto.Partes.All(p => Perto(p.Extra, 0)));

        var fechado = BancoDeHoras.Processar(4, 5, NovembroCheio().Append(E(11, 7, 4)), depoisDeNovembro);
        Confere("A2 no dia 1º do mês seguinte o mês fecha, e as 4 h acima da meta (84 de 80) são extras",
            Mes(fechado, 11).Encerrado && Perto(Mes(fechado, 11).Meta, 80) && Perto(Mes(fechado, 11).Feitas, 84)
            && Perto(Mes(fechado, 11).Extras, 4));
        Confere("A3 um dia antes (30/11) ainda estava aberto",
            !Mes(BancoDeHoras.Processar(4, 5, NovembroCheio(), new DateOnly(2026, 11, 30)), 11).Encerrado);

        // B. o mês compensa os dias
        var compensado = BancoDeHoras.Processar(4, 5,
            [E(11, 2, 6), E(11, 3, 2), E(11, 4, 4), E(11, 5, 4), E(11, 6, 4)], depoisDeNovembro);
        Confere("B1 dia de 6 h compensado por dia de 2 h: 20 h na semana de 20 h, nenhuma extra",
            Perto(Mes(compensado, 11).Extras, 0) && compensado.Partes.All(p => Perto(p.Extra, 0)));

        var semUmDia = BancoDeHoras.Processar(4, 5, [E(11, 2, 4), E(11, 3, 4), E(11, 4, 4), E(11, 5, 4), E(11, 7, 4)], depoisDeNovembro);
        Confere("B2 dia útil sem registro (sexta) é pago com o sábado: 20 h de 20 h, nenhuma extra", Perto(Mes(semUmDia, 11).Extras, 0));

        var devendo = BancoDeHoras.Processar(4, 5,
            Semana(11, 2, 4).Concat(Semana(11, 9, 4)).Concat(Semana(11, 16, 4)).Concat(Semana(11, 23, 2.4)), depoisDeNovembro);
        Confere("B3 fechou o mês devendo (72 de 80 h): não há extra", Perto(Mes(devendo, 11).Extras, 0));

        var semDividaAdiante = BancoDeHoras.Processar(4, 5,
            Semana(11, 2, 2).Concat(Semana(12, 7, 5)), new DateOnly(2027, 1, 15));
        Confere("B4 a dívida de novembro (10 de 20 h) NÃO passa para dezembro: dezembro (25 de 20 h) tem 5 h extras, e não 15",
            Perto(Mes(semDividaAdiante, 12).Extras, 5) && Perto(Mes(semDividaAdiante, 11).Extras, 0));

        // C. semana sem registro não entra na meta
        var ferias = BancoDeHoras.Processar(4, 5, Semana(11, 2, 4).Concat(Semana(11, 16, 4)), depoisDeNovembro);
        Confere("C1 semana inteira sem registro (férias, dia 9) não vira dívida: meta de só duas semanas = 40 h",
            Perto(Mes(ferias, 11).Meta, 40) && Perto(Mes(ferias, 11).Extras, 0));
        var feriasComExtra = BancoDeHoras.Processar(4, 5, Semana(11, 2, 4).Concat(Semana(11, 16, 4.8)), depoisDeNovembro);
        Confere("C2 ...e as 4 h acima de 40 h são extras", Perto(Mes(feriasComExtra, 11).Extras, 4));

        // D. folga, dias por semana, fim de semana
        var folga = new[] { new DateOnly(2026, 11, 4) };
        var comFeriado = BancoDeHoras.Processar(4, 5, [E(11, 2, 4), E(11, 3, 4), E(11, 5, 4), E(11, 6, 4)], depoisDeNovembro, folgas: folga);
        Confere("D1 feriado na quarta: a meta da semana é 16 h, e quem fez 16 h não deve nada",
            Perto(Mes(comFeriado, 11).Meta, 16) && Perto(Mes(comFeriado, 11).Extras, 0));
        var trabalhouNoFeriado = BancoDeHoras.Processar(4, 5,
            [E(11, 2, 4), E(11, 3, 4), E(11, 4, 4), E(11, 5, 4), E(11, 6, 4)], depoisDeNovembro, folgas: folga);
        Confere("D2 trabalhar no feriado dá 20 h contra meta de 16 h: 4 h extras", Perto(Mes(trabalhouNoFeriado, 11).Extras, 4));

        var quatroDias = BancoDeHoras.Processar(4, 4, Semana(11, 2, 4), depoisDeNovembro);
        Confere("D3 com 4 dias de trabalho por semana a meta é 16 h: 20 h feitas dão 4 h extras",
            Perto(Mes(quatroDias, 11).Meta, 16) && Perto(Mes(quatroDias, 11).Extras, 4));

        var domingo = BancoDeHoras.Processar(4, 5, NovembroCheio().Append(E(11, 1, 4)), depoisDeNovembro);
        Confere("D4 domingo (1/11) não tem meta: as 4 h trabalhadas nele são extras do mês", Perto(Mes(domingo, 11).Extras, 4));

        // E. semana partida entre dois meses
        var partida = BancoDeHoras.Processar(4, 5,
            [E(11, 30, 4), E(12, 1, 4), E(12, 2, 4), E(12, 3, 4), E(12, 4, 4)], new DateOnly(2027, 1, 15));
        Confere("E1 semana de 30/11 a 4/12: a segunda é de novembro (meta 4 h) e o resto de dezembro (meta 16 h)",
            Perto(Mes(partida, 11).Meta, 4) && Perto(Mes(partida, 12).Meta, 16)
            && Perto(Mes(partida, 11).Extras, 0) && Perto(Mes(partida, 12).Extras, 0));

        // F. o início do controle
        var quinta = new DateOnly(2026, 10, 1);
        var curta = BancoDeHoras.Processar(4, 5,
            [E(10, 1, 4), E(10, 2, 4), E(10, 3, 4)], new DateOnly(2026, 11, 5), inicioDoControle: quinta);
        Confere("F1 o escritório começou numa quinta: a primeira semana vale 2 dias (8 h); 12 h feitas = 4 h extras",
            Perto(Mes(curta, 10).Meta, 8) && Perto(Mes(curta, 10).Extras, 4));
        var entrouDepois = BancoDeHoras.Processar(4, 5,
            [E(10, 7, 4), E(10, 8, 4), E(10, 9, 4)], new DateOnly(2026, 11, 5), inicioDoControle: quinta);
        Confere("F2 quem entrou na quarta (7/10) de uma semana posterior ao início do controle conta a partir do dia dele: quarta a sexta = 12 h, sem extra",
            Perto(Mes(entrouDepois, 10).Extras, 0));

        // G. onde caem as extras
        var ultimas = BancoDeHoras.Processar(4, 5, NovembroCheio().Concat([E(11, 7, 4), E(11, 14, 4)]), depoisDeNovembro);
        Confere("G1 as 8 h extras caem nos ÚLTIMOS registros do mês (26 e 27/11)",
            Perto(ultimas.Partes.Sum(p => p.Extra), 8)
            && ultimas.Partes.Where(p => p.Extra > 0).All(p => p.Entrada.Inicio.Day >= 26));
        Confere("G2 normal + extra de cada registro é sempre a duração dele",
            ultimas.Partes.All(p => Perto(p.Normal + p.Extra, (p.Entrada.Fim - p.Entrada.Inicio).TotalHours)));
        Confere("G3 sem registros não há conta", BancoDeHoras.Processar(4, 5, [], depoisDeNovembro).Meses.Count == 0);

        // H. o Salário, pelo caminho de verdade (banco descartável)
        Salario(repo, banco);

        Console.WriteLine(_falhas == 0 ? "TUDO CERTO" : $"HÁ {_falhas} ERRO(S)");
        return _falhas == 0 ? 0 : 1;
    }

    private static void Salario(Repositorio repo, Banco banco)
    {
        var membroId = repo.CriarMembro("Pessoa do Banco Mensal", "PB");
        var usuarioId = Guid.NewGuid();
        using (var con = banco.Abrir())
        using (var cmd = con.CreateCommand())
        {
            cmd.CommandText = "update membro set usuario_id = $u where id = $id;";
            cmd.Parameters.AddWithValue("$u", usuarioId.ToString());
            cmd.Parameters.AddWithValue("$id", membroId.ToString());
            cmd.ExecuteNonQuery();
        }
        var linhaId = repo.AdicionarLinhaProdutividade("Pessoa do Banco Mensal", membroId);
        var linha = repo.ListarProdutividade().First(l => l.Id == linhaId);
        linha.RemuneracaoPorHora = true;
        linha.JornadaHorasDia = 4;
        linha.DiasSemana = 5;
        linha.ValorHoraPresencial = 10;
        linha.ValorHoraRemoto = 10;
        linha.MultiplicadorHoraExtra = 2;
        repo.SalvarLinhaProdutividade(linha);

        var tarefa = repo.ListarTarefasDoQuadro()[0].Tarefa.Id;
        foreach (var e in NovembroCheio().Concat([E(11, 7, 4), E(11, 14, 4)]))   // 88 h; meta 80 h
            repo.LancarTempo(tarefa, usuarioId, e.Inicio, e.Fim, presencial: true);

        Confere("H1 mês aberto (20/11): as 88 h valem o valor normal, R$ 880, sem acréscimo",
            Perto(repo.CalcularAReceberDesde(membroId, null, new DateOnly(2026, 11, 20)), 880));
        Confere("H2 mês fechado (2/12): R$ 880 mais o acréscimo de 8 h extras × R$ 10 × (2 - 1) = R$ 960",
            Perto(repo.CalcularAReceberDesde(membroId, null, new DateOnly(2026, 12, 2)), 960));

        // Um pagamento no meio do mês: as horas até ali já foram pagas, mas o acréscimo ainda não existia.
        var pagoNoMeio = new DateTime(2026, 11, 20, 18, 0, 0);
        Confere("H3 pagamento em 20/11 às 18h: depois do fecho sobram só as horas de 23 a 27/11 (R$ 200) e o acréscimo (R$ 80)",
            Perto(repo.CalcularAReceberDesde(membroId, pagoNoMeio, new DateOnly(2026, 12, 2)), 280));

        Confere("H4 pagamento em 1/12 às 10h, já com o mês fechado: o acréscimo foi pago junto, não sobra nada",
            Perto(repo.CalcularAReceberDesde(membroId, new DateTime(2026, 12, 1, 10, 0, 0), new DateOnly(2026, 12, 2)), 0));

        Confere("H5 pagamento em 30/11, antes do fecho: o acréscimo ainda vai aparecer (R$ 80)",
            Perto(repo.CalcularAReceberDesde(membroId, new DateTime(2026, 11, 30, 12, 0, 0), new DateOnly(2026, 12, 2)), 80));

        // O contador ao vivo não finge saber da hora extra.
        var info = repo.ObterInfoCronometro(usuarioId, presencial: true);
        Confere("H6 o contador ao vivo usa só o valor normal da hora (R$ 10)", info is { } && Perto(info.ValorHora, 10));
    }
}
