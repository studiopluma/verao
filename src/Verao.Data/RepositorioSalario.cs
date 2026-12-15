using Microsoft.Data.Sqlite;
using Verao.Core;
using Verao.Core.Modelos;

namespace Verao.Data;

/// <summary>
/// O que o contador ao vivo do cronômetro (tela Tempo) precisa para se
/// desenhar: o valor por hora do local que está rodando, quanto de jornada
/// normal ainda resta hoje (nulo = sem limite, é o caso de "Fixo/mês") e o
/// multiplicador da hora extra.
/// </summary>
public sealed record InfoValorHora(double ValorHora);

/// <summary>
/// A tela de Salário: quanto cada pessoa tem a receber desde o último
/// pagamento, a chave PIX de cada uma e a confirmação de pagamento.
///
/// Ver servidor/22_pagamento_pix.sql para a divisão em duas tabelas e por
/// quê: "chave_pix_membro" o dono grava, "pagamento_membro" só o servidor
/// grava (pela função "marcar_pagamento_feito", chamada em
/// <see cref="Servidor.Sessao.MarcarPagamentoFeitoAsync"/>) — este
/// repositório nunca escreve em "ultimo_pagamento_em" diretamente.
///
/// Ver servidor/24_hora_extra_local_trabalho.sql para presencial/remoto e a
/// hora extra: a conta cruza registro_tempo com linha_produtividade dia a
/// dia, então mora aqui — não cabe numa política de RLS.
/// </summary>
public sealed partial class Repositorio
{
    public Membro? ObterMembroPorUsuario(Guid usuarioId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = $"SELECT {CamposMembro} FROM membro WHERE usuario_id = $u LIMIT 1;";
        cmd.Parameters.AddWithValue("$u", usuarioId.ToString());

        using var r = cmd.ExecuteReader();
        return r.Read() ? LerMembro(r) : null;
    }

    /// <summary>
    /// A chave, e o tipo dela — precisa dos dois, porque CPF e celular têm o
    /// mesmo tanto de dígitos e só o tipo diz qual formatação aplicar (ver
    /// servidor/23_tipo_chave_pix.sql). "CPF/CNPJ" é o padrão de quem nunca
    /// cadastrou nada, e é inofensivo: sem chave, não há tipo errado.
    /// </summary>
    public (string Chave, string Tipo) ObterChavePix(Guid membroId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT chave_pix, tipo_chave FROM chave_pix_membro WHERE membro_id = $m;";
        cmd.Parameters.AddWithValue("$m", membroId.ToString());

        using var r = cmd.ExecuteReader();
        return r.Read() ? (r.GetString(0), r.GetString(1)) : ("", "CPF/CNPJ");
    }

    public void DefinirChavePix(Guid membroId, string chavePix, string tipoChave)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO chave_pix_membro (id, membro_id, chave_pix, tipo_chave)
            VALUES ($id, $membro, $chave, $tipo)
            ON CONFLICT(membro_id) DO UPDATE
                SET chave_pix = excluded.chave_pix, tipo_chave = excluded.tipo_chave;
            """;
        cmd.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
        cmd.Parameters.AddWithValue("$membro", membroId.ToString());
        cmd.Parameters.AddWithValue("$chave", chavePix);
        cmd.Parameters.AddWithValue("$tipo", tipoChave);
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Nulo quando nunca houve pagamento confirmado — nesse caso a conta do
    /// que falta receber corre desde o primeiro registro de tempo que
    /// existir, e não desde uma data arbitrária.
    /// </summary>
    public DateTime? ObterUltimoPagamento(Guid membroId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT ultimo_pagamento_em FROM pagamento_membro WHERE membro_id = $m;";
        cmd.Parameters.AddWithValue("$m", membroId.ToString());

        return cmd.ExecuteScalar() is string texto && texto.Length > 0
               && DateTime.TryParse(texto, out var d) ? d : null;
    }

    private const string ColunasLinhaCompleta =
        "jornada_horas_dia, dias_semana, produtividade_pct, remuneracao_por_hora, " +
        "valor_remuneracao, valor_hora_remoto, valor_hora_presencial, multiplicador_hora_extra";

    private static LinhaProdutividade LerLinhaCompleta(SqliteDataReader r) => new()
    {
        JornadaHorasDia = r.GetDouble(0),
        DiasSemana = r.GetInt32(1),
        ProdutividadePct = r.GetDouble(2),
        RemuneracaoPorHora = r.GetInt32(3) == 1,
        ValorRemuneracao = r.GetDouble(4),
        ValorHoraRemoto = r.GetDouble(5),
        ValorHoraPresencial = r.GetDouble(6),
        MultiplicadorHoraExtra = r.GetDouble(7)
    };

    private LinhaProdutividade? ObterLinhaDoMembro(Guid membroId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = $"SELECT {ColunasLinhaCompleta} FROM linha_produtividade WHERE membro_id = $m LIMIT 1;";
        cmd.Parameters.AddWithValue("$m", membroId.ToString());

        using var r = cmd.ExecuteReader();
        return r.Read() ? LerLinhaCompleta(r) : null;
    }

    /// <summary>
    /// O valor de um integrante específico, só para exibir — não é o que o
    /// Salário paga de fato (ver <see cref="CalcularAReceberDesde"/>), é o
    /// número mostrado na ficha da Equipe e na revoada. Sem ser administrador
    /// nem a própria pessoa, a linha nunca chega ao espelho — devolve nulo do
    /// mesmo jeito que "sem linha cadastrada".
    /// </summary>
    public double? ObterValorHora(Guid membroId)
    {
        var linha = ObterLinhaDoMembro(membroId);
        return linha is null ? null : ValorHoraInformativo(linha, presencial: true);
    }

    /// <summary>
    /// Fixo: deriva um valor por hora do Custo Mensal, como sempre. Por hora:
    /// o valor do local pedido, ou a média dos dois se não houver um valor
    /// por local para mostrar (ex.: a ficha da Equipe, que não sabe ainda em
    /// qual dos dois a pessoa vai bater o ponto).
    /// </summary>
    private static double? ValorHoraInformativo(LinhaProdutividade linha, bool presencial)
    {
        if (!linha.RemuneracaoPorHora)
            return linha.HorasProdutivasMes > 0 ? linha.CustoMensal / linha.HorasProdutivasMes : null;

        var valor = presencial ? linha.ValorHoraPresencial : linha.ValorHoraRemoto;
        return valor > 0 ? valor : null;
    }

    private sealed record EntradaConcluida(DateTime Inicio, DateTime Fim, bool Presencial, bool ParaSemana);

    private List<EntradaConcluida> ListarEntradasConcluidasDesde(Guid membroId, DateTime? desde)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT r.inicio, r.fim, r.presencial, r.para_semana
              FROM registro_tempo r
              JOIN membro m ON m.usuario_id = r.usuario_id
             WHERE m.id = $membro AND r.fim IS NOT NULL;
            """;
        cmd.Parameters.AddWithValue("$membro", membroId.ToString());

        // A comparação de data é feita aqui, em C#, nunca dentro do SQL — o
        // mesmo cuidado do resto do aplicativo (ver CLAUDE.md, "Nunca
        // compare data com data dentro do SQL local"): o que esta máquina
        // gravou traz o fuso daqui, o que desceu do servidor vem em UTC, e
        // como texto um parece anterior ao outro sem ser.
        var lista = new List<EntradaConcluida>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            if (!DateTime.TryParse(r.GetString(0), out var inicio) ||
                !DateTime.TryParse(r.GetString(1), out var fim) ||
                fim <= inicio)
                continue;

            if (desde is { } d && inicio < d) continue;

            lista.Add(new EntradaConcluida(inicio, fim, !r.IsDBNull(2) && r.GetInt32(2) == 1,
                !r.IsDBNull(3) && r.GetInt32(3) == 1));
        }
        return lista;
    }

    /// <summary>
    /// A primeira data em que o escritório contou horas: a semana em que isso
    /// aconteceu pode ser curta (começou numa quinta, vale 2 dias úteis). Sai dos
    /// registros de todo o escritório, e não de um ajuste digitado — assim ela não
    /// se perde nem precisa de tela. Lê só os mais antigos: o texto da data varia
    /// de fuso, então ordenar já basta para achar o começo, e o C# confere.
    /// </summary>
    public DateOnly? ObterInicioDoControleDeHoras()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT inicio FROM registro_tempo ORDER BY inicio LIMIT 50;";

        DateOnly? primeira = null;
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            if (!DateTime.TryParse(r.GetString(0), out var d)) continue;
            var dia = DateOnly.FromDateTime(d);
            if (primeira is null || dia < primeira) primeira = dia;
        }
        return primeira;
    }

    /// <summary>
    /// O miolo da hora extra, compartilhado entre <see cref="CalcularAReceberDesde"/>
    /// (o total que o Salário paga) e <see cref="ObterInfoCronometro"/> (o
    /// contador ao vivo da tela Tempo). As regras do banco de horas semanal moram
    /// em <see cref="BancoDeHoras"/>; aqui só se entrega o histórico inteiro (a
    /// dívida atravessa pagamentos), o início do controle e as folgas do calendário.
    /// </summary>
    private BancoDeHoras.Resultado ProcessarBancoDeHoras(LinhaProdutividade linha, List<EntradaConcluida> historico,
                                                         DateOnly? hoje = null) =>
        BancoDeHoras.Processar(
            linha.JornadaHorasDia, linha.DiasSemana,
            historico.Select(e => new BancoDeHoras.Entrada(e.Inicio, e.Fim, e.Presencial)),
            hoje ?? DateOnly.FromDateTime(DateTime.Today), ObterInicioDoControleDeHoras(), ListarDiasSemTrabalho());

    /// <summary>
    /// Quanto esta pessoa tem a receber desde "desde" (ou desde sempre, se
    /// nulo) — só horas já concluídas. O cronômetro ainda correndo entra na
    /// conta quando parar, não antes: um valor "a receber" que muda a cada
    /// segundo enquanto o relógio corre confundiria mais do que ajudaria
    /// aqui — o contador ao vivo é aproximado por natureza (ver
    /// <see cref="ObterInfoCronometro"/>), o Salário não pode ser.
    ///
    /// Sem remuneração por hora, o cálculo é o de sempre: horas × o valor
    /// derivado do Custo Mensal, sem hora extra nem distinção de local — o
    /// dono pediu isso só para quem ganha por hora.
    /// </summary>
    public double CalcularAReceberDesde(Guid membroId, DateTime? desde, DateOnly? hoje = null)
    {
        var linha = ObterLinhaDoMembro(membroId);
        if (linha is null) return 0;

        // O histórico inteiro, e não só o que veio depois do último pagamento: a
        // dívida de horas atravessa o pagamento, e contar só dali faria a semana
        // que o cruza parecer incompleta. O que se PAGA é só o que veio depois.
        var historico = ListarEntradasConcluidasDesde(membroId, null);

        if (!linha.RemuneracaoPorHora)
        {
            var valorHora = linha.HorasProdutivasMes > 0 ? linha.CustoMensal / linha.HorasProdutivasMes : 0;
            var horas = historico.Where(e => desde is null || e.Inicio >= desde)
                                 .Sum(e => (e.Fim - e.Inicio).TotalHours);
            return horas * valorHora;
        }

        // Banco de horas MENSAL: toda hora trabalhada é paga pelo valor normal na data em que foi feita;
        // o ACRÉSCIMO da hora extra só existe depois que o mês fecha e entra a partir do dia do fecho.
        // Separar as duas coisas é o que impede uma hora extra de se perder quando um pagamento cai
        // no meio do mês: a hora já foi paga, mas o acréscimo ainda não existia naquele dia.
        double total = 0;
        foreach (var p in ProcessarBancoDeHoras(linha, historico, hoje).Partes)
        {
            var valor = p.Entrada.Presencial ? linha.ValorHoraPresencial : linha.ValorHoraRemoto;

            if (desde is null || p.Entrada.Inicio >= desde)
                total += (p.Normal + p.Extra) * valor;

            if (p.Extra > 0 && (desde is null || BancoDeHoras.FechaEm(p.Entrada.Inicio).ToDateTime(TimeOnly.MinValue) >= desde))
                total += p.Extra * valor * (linha.MultiplicadorHoraExtra - 1);
        }
        return total;
    }

    // ----------------------------------------------------------- o mês, separado

    /// <summary>
    /// O que as horas feitas DENTRO de um mês valem — a conta da tela de Salário "por mês". É a mesma de
    /// <see cref="CalcularAReceberDesde"/> (presencial e remoto, banco de horas mensal), só que recortada pelo mês em que cada
    /// hora foi feita, e não pela data do último pagamento. Por isso não depende de pagamento nenhum: dá o mesmo número
    /// antes e depois de se pagar. Só horas concluídas contam, como no resto do Salário.
    ///
    /// O acréscimo da hora extra de um mês só existe depois que ele fecha (ver <see cref="BancoDeHoras"/>); num mês ainda
    /// aberto o total é só o valor normal das horas, e o acréscimo entra quando o mês fecha.
    /// </summary>
    public double CalcularTotalDoMes(Guid membroId, int ano, int mes, DateOnly? hoje = null) =>
        ValoresDasHoras(membroId, hoje).Where(v => v.Inicio.Year == ano && v.Inicio.Month == mes).Sum(v => v.Valor);

    /// <summary>
    /// O valor de cada hora feita (início e quanto vale), com a regra do Salário: presencial ou remoto, e o acréscimo da hora
    /// extra do banco de horas mensal. É daqui que saem tanto o total de um mês quanto o que ainda está em aberto.
    /// </summary>
    private List<(DateTime Inicio, double Valor)> ValoresDasHoras(Guid membroId, DateOnly? hoje)
    {
        var linha = ObterLinhaDoMembro(membroId);
        if (linha is null) return [];

        var historico = ListarEntradasConcluidasDesde(membroId, null);

        if (!linha.RemuneracaoPorHora)
        {
            var valorHora = linha.HorasProdutivasMes > 0 ? linha.CustoMensal / linha.HorasProdutivasMes : 0;
            return historico.Select(e => (e.Inicio, (e.Fim - e.Inicio).TotalHours * valorHora)).ToList();
        }

        var lista = new List<(DateTime, double)>();
        foreach (var p in ProcessarBancoDeHoras(linha, historico, hoje).Partes)
        {
            var valor = p.Entrada.Presencial ? linha.ValorHoraPresencial : linha.ValorHoraRemoto;
            var total = (p.Normal + p.Extra) * valor;
            if (p.Extra > 0) total += p.Extra * valor * (linha.MultiplicadorHoraExtra - 1);
            lista.Add((p.Entrada.Inicio, total));
        }
        return lista;
    }

    /// <summary>Os três números do mês na tela de Salário. <c>Pago</c> nunca passa de <c>Total</c>.</summary>
    public sealed record ResumoDoMes(double Total, double Pago, double PagoAMais);

    /// <summary>
    /// O mês escolhido, com o dinheiro pago ABATENDO O TRABALHO MAIS ANTIGO PRIMEIRO. "Já pago no mês" é quanto do que se
    /// trabalhou NAQUELE mês já foi pago, mesmo que o dinheiro tenha saído depois: o pagamento de dezembro que quita o resto
    /// de novembro conta em novembro, e não em dezembro. Se contasse pela data em que o dinheiro saiu, o mês seguinte
    /// mostraria "pago a mais" por ter quitado o anterior, e o anterior continuaria devendo.
    ///
    /// A conta começa no último pagamento COMPLETO (o botão "Pagamento feito"): o que veio antes dele está quitado, e só o
    /// que saiu depois dele abate trabalho novo. Sem pagamento completo registrado, começa no primeiro mês com horas.
    /// O que sobrar depois do último mês com horas é "pago a mais" (adiantamento) e aparece no mês de hoje.
    /// </summary>
    public ResumoDoMes CalcularResumoDoMes(Guid membroId, int ano, int mes, DateOnly? hoje = null)
    {
        var hojeData = hoje ?? DateOnly.FromDateTime(DateTime.Today);
        var horas = ValoresDasHoras(membroId, hoje);
        double TotalNoMes(int a, int m, DateTime? desde = null) =>
            horas.Where(v => v.Inicio.Year == a && v.Inicio.Month == m && (desde is null || v.Inicio >= desde))
                 .Sum(v => v.Valor);

        var desde = ObterUltimoPagamento(membroId);
        var primeiro = desde is { } d0 ? new DateOnly(d0.Year, d0.Month, 1) : PrimeiroMesDoSalario(hojeData);
        var alvo = new DateOnly(ano, mes, 1);

        // Antes do mês do último pagamento completo: tudo já foi pago.
        if (alvo < primeiro)
        {
            var t = TotalNoMes(ano, mes);
            return new ResumoDoMes(t, t, 0);
        }

        var diaDoPagamento = desde is { } d1 ? DateOnly.FromDateTime(d1) : DateOnly.MinValue;
        var sobra = SomarPagoA(membroId, d => DateOnly.FromDateTime(d) > diaDoPagamento);

        var ultimoMes = new DateOnly(hojeData.Year, hojeData.Month, 1);
        var pago = 0.0;
        var total = 0.0;
        for (var m = primeiro; m <= alvo; m = m.AddMonths(1))
        {
            total = TotalNoMes(m.Year, m.Month);
            var emAberto = TotalNoMes(m.Year, m.Month, desde);
            var quitado = total - emAberto;                // horas de antes do último pagamento completo
            var abatido = Math.Min(emAberto, sobra);
            sobra -= abatido;
            pago = quitado + abatido;
        }

        var pagoAMais = alvo >= ultimoMes && sobra > 0.004 ? sobra : 0;
        return new ResumoDoMes(total, pago, pagoAMais);
    }

    /// <summary>
    /// Quanto já foi pago a esta pessoa DENTRO de um mês: as saídas realizadas (não as "previstas") em Entradas/Saídas, na
    /// data do pagamento, em nome dela. Vale qualquer descrição ("Salário", "Pix para...", "Adiantamento", sem descrição):
    /// um pagamento a um integrante da equipe é pagamento a ele, e o escritório descreve de jeitos diferentes. O nome é
    /// ligado com cuidado (ver <see cref="NomesDePessoa"/>): nome que serviria para duas pessoas não conta para nenhuma.
    ///
    /// É pela data em que o dinheiro SAIU: o salário de outubro pago em 5 de novembro conta em novembro, e é por isso que
    /// o "a pagar" de um mês pode ficar zerado ou negativo (pago a mais do que o mês rendeu).
    /// </summary>
    public double ObterPagoNoMes(Guid membroId, int ano, int mes) =>
        SomarPagoA(membroId, d => d.Year == ano && d.Month == mes);

    /// <summary>As saídas realizadas em nome da pessoa cuja data passa no filtro (ver <see cref="ObterPagoNoMes"/>).</summary>
    private double SomarPagoA(Guid membroId, Func<DateTime, bool> naData)
    {
        var todos = ListarMembros(incluirInativos: true);
        if (todos.FirstOrDefault(m => m.Id == membroId) is not { } membro) return 0;
        var nomes = todos.Select(m => m.Nome).ToList();

        return ListarLancamentos()
            .Where(l => l.Tipo == TipoLancamento.Saida && !l.Previsto
                        && l.DataTransacao is { } d && naData(d)
                        && NomesDePessoa.EhDa(l.NomeContraparte, membro.Nome, nomes))
            .Sum(l => l.Valor);
    }

    /// <summary>O mês mais antigo em que há o que mostrar (o do primeiro registro de horas do escritório), ou o de hoje.</summary>
    public DateOnly PrimeiroMesDoSalario(DateOnly hoje)
    {
        var inicio = ObterInicioDoControleDeHoras() ?? hoje;
        if (inicio > hoje) inicio = hoje;
        return new DateOnly(inicio.Year, inicio.Month, 1);
    }

    /// <summary>
    /// O que o contador ao vivo da tela Tempo precisa: o valor por hora do local escolhido. Nulo quando
    /// não há valor cadastrado para o local (o contador simplesmente não aparece).
    ///
    /// O valor é SEMPRE o normal: a hora extra só se apura no fim do mês (banco de horas mensal,
    /// ver <see cref="BancoDeHoras"/>), então o contador ao vivo não tem como saber, no meio do mês,
    /// se esta hora vai virar extra. O acréscimo aparece no Salário quando o mês fecha.
    /// </summary>
    public InfoValorHora? ObterInfoCronometro(Guid usuarioId, bool presencial)
    {
        if (LinhaDoUsuario(usuarioId) is not { } achado) return null;
        return ValorHoraInformativo(achado.Linha, presencial) is { } vh ? new InfoValorHora(vh) : null;
    }

    // ----------------------------------------------------- horas da semana

    /// <summary>
    /// Onde a pessoa está na semana de hoje, para o contador da tela Tempo. A <c>Meta</c> é a que
    /// ELA definiu (ou a <c>Sugerida</c>, se não definiu), dentro do <c>Maximo</c>; <c>Feita</c> são
    /// todas as horas da semana. Nada disto alimenta o Salário (ver <see cref="MetaPessoal"/>).
    /// </summary>
    public sealed record SemanaDeHoras(double Meta, double Sugerida, double Maximo, double Feita, bool Personalizada);

    private (Guid MembroId, LinhaProdutividade Linha)? LinhaDoUsuario(Guid usuarioId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = $"""
            SELECT {ColunasLinhaCompleta}, m.id
              FROM linha_produtividade lp
              JOIN membro m ON m.id = lp.membro_id
             WHERE m.usuario_id = $usuario
             LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("$usuario", usuarioId.ToString());

        using var r = cmd.ExecuteReader();
        return r.Read() ? (Guid.Parse(r.GetString(8)), LerLinhaCompleta(r)) : null;
    }

    /// <summary>Nulo quando a pessoa não tem linha de produtividade (não há meta a mostrar).</summary>
    public SemanaDeHoras? ObterSemanaDeHoras(Guid usuarioId, DateOnly hoje)
    {
        if (LinhaDoUsuario(usuarioId) is not { } achado) return null;

        var registros = ListarEntradasConcluidasDesde(achado.MembroId, null)
            .Select(e => new MetaPessoal.Registro(e.Inicio, e.Fim)).ToList();

        var limites = MetaPessoal.CalcularLimites(achado.Linha.JornadaHorasDia, achado.Linha.DiasSemana, registros,
                                                  hoje, ListarDiasSemTrabalho(), ObterInicioDoControleDeHoras());
        var guardada = MetaPessoal.LerGuardado(LerConfig(ChaveMetaDaSemana(usuarioId)), hoje);

        var segunda = MetaPessoal.Segunda(hoje);
        var feita = registros
            .Where(r => r.Fim > r.Inicio && DateOnly.FromDateTime(r.Inicio) >= segunda
                        && DateOnly.FromDateTime(r.Inicio) <= segunda.AddDays(6))
            .Sum(r => (r.Fim - r.Inicio).TotalHours);

        return new SemanaDeHoras(MetaPessoal.Efetiva(guardada, limites), limites.Sugerida, limites.Maximo,
                                 feita, guardada is not null);
    }

    // A meta pessoal mora em "config" (que já sincroniza), uma chave por pessoa: não pede tabela
    // nem SQL novo no servidor. Guarda a segunda-feira da semana junto, e por isso some sozinha
    // quando a semana muda (ver MetaPessoal.LerGuardado).
    private static string ChaveMetaDaSemana(Guid usuarioId) => $"meta_semana.{usuarioId}";

    /// <summary>
    /// Grava a meta que a pessoa quer para ESTA semana; nulo volta à sugerida. Quem chama
    /// confere o máximo antes (a tela diz o limite): aqui só se guarda.
    /// </summary>
    public void DefinirMetaDaSemana(Guid usuarioId, double? horas, DateOnly hoje) =>
        GravarConfig(ChaveMetaDaSemana(usuarioId),
                     horas is { } h ? MetaPessoal.Guardar(MetaPessoal.Segunda(hoje), h) : "");

    // -------------------------------------------------------- interruptor

    private const string ChaveContadorDinheiro = "mostrar_valor_hora";

    /// <summary>
    /// Liga ou desliga o contador para o escritório inteiro. Fica em
    /// "config" — a mesma tabela de outras preferências do escritório — e não
    /// esconde dinheiro nenhum: só decide se o número aparece na tela de
    /// quem já tem acesso a ele.
    /// </summary>
    public bool ContadorDeDinheiroLigado => LerConfig(ChaveContadorDinheiro, "0") == "1";

    public void DefinirContadorDeDinheiro(bool ligado) =>
        GravarConfig(ChaveContadorDinheiro, ligado ? "1" : "0");
}
