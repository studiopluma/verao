using System.Text;

namespace Verao.Core.Modelos;

public enum TipoReuniao { Video, Presencial, Telefone }

/// <summary>Uma reunião do projeto. O número (VÍDEO 1, PRESENCIAL 2...) não é guardado: ver <see cref="Numeracao"/>.</summary>
public sealed class Reuniao
{
    public Guid Id { get; set; }
    public Guid ProjetoId { get; set; }
    public TipoReuniao Tipo { get; set; } = TipoReuniao.Video;
    public DateOnly RealizadaEm { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    /// <summary>O que foi decidido.</summary>
    public string Resumo { get; set; } = "";

    public DateTime CriadoEm { get; set; } = DateTime.Now;
}

public sealed record ReuniaoNumerada(Reuniao Reuniao, int Numero)
{
    /// <summary>"VÍDEO 1", "PRESENCIAL 2", "TELEFONE 1".</summary>
    public string Rotulo => $"{Numeracao.NomeDoTipo(Reuniao.Tipo)} {Numero}";
}

/// <summary>
/// O que o escritório acompanha de cada projeto além das tarefas: quantas propostas de layout já
/// foram enviadas e quantas o contrato prevê. Zero contratadas = limite não definido.
/// </summary>
public sealed class AcompanhamentoProjeto
{
    public Guid ProjetoId { get; set; }
    public int PropostasEnviadas { get; set; }
    public int PropostasContratadas { get; set; }

    public bool TemLimite => PropostasContratadas > 0;
    public bool PassouDoLimite => TemLimite && PropostasEnviadas > PropostasContratadas;
    public int Excedentes => PassouDoLimite ? PropostasEnviadas - PropostasContratadas : 0;
}

/// <summary>
/// A numeração das reuniões é CALCULADA, nunca gravada: duas pessoas que registram reuniões ao
/// mesmo tempo, em computadores diferentes, gravariam o mesmo número. Calculando, a conta é a
/// mesma em todo lugar. Conta por tipo, na ordem em que as reuniões aconteceram (data; empate
/// pela hora do registro e, no último caso, pelo id, só para a ordem ser sempre a mesma).
/// </summary>
public static class Numeracao
{
    public static string NomeDoTipo(TipoReuniao tipo) => tipo switch
    {
        TipoReuniao.Video => "VÍDEO",
        TipoReuniao.Presencial => "PRESENCIAL",
        TipoReuniao.Telefone => "TELEFONE",
        _ => tipo.ToString().ToUpperInvariant(),
    };

    /// <summary>Devolve as reuniões numeradas, da mais antiga para a mais recente.</summary>
    public static List<ReuniaoNumerada> Numerar(IEnumerable<Reuniao> reunioes)
    {
        var contagem = new Dictionary<TipoReuniao, int>();
        var resultado = new List<ReuniaoNumerada>();

        foreach (var r in reunioes
                     .OrderBy(r => r.RealizadaEm)
                     .ThenBy(r => r.CriadoEm)
                     .ThenBy(r => r.Id))
        {
            contagem[r.Tipo] = contagem.GetValueOrDefault(r.Tipo) + 1;
            resultado.Add(new ReuniaoNumerada(r, contagem[r.Tipo]));
        }

        return resultado;
    }
}

/// <summary>
/// O texto do e-mail mensal ao cliente. O Verão NÃO envia e-mail: monta o texto, a pessoa copia,
/// confere e cola no e-mail dela (decisão do dono, PLANO-1.0). Por isso o texto sai SEMPRE da
/// ficha do projeto que está aberto: nunca de uma lista, para não trocar um cliente pelo outro.
/// É um rascunho para a pessoa editar, não uma mensagem pronta para sair sem leitura.
/// </summary>
public static class EmailMensal
{
    public static string Montar(string cliente, string projeto,
                                IReadOnlyList<ReuniaoNumerada> reunioes,
                                AcompanhamentoProjeto acompanhamento)
    {
        var tratamento = PrimeiroNome(cliente);
        var texto = new StringBuilder();

        texto.AppendLine(tratamento.Length > 0 ? $"Olá, {tratamento}!" : "Olá!");
        texto.AppendLine();
        texto.AppendLine($"Segue o acompanhamento do projeto {projeto}.");

        if (reunioes.Count > 0)
        {
            texto.AppendLine();
            texto.AppendLine("Reuniões:");
            foreach (var n in reunioes)
            {
                var resumo = n.Reuniao.Resumo.Trim();
                texto.AppendLine(resumo.Length > 0
                    ? $"- {n.Rotulo} ({n.Reuniao.RealizadaEm:dd/MM/yyyy}): {resumo}"
                    : $"- {n.Rotulo} ({n.Reuniao.RealizadaEm:dd/MM/yyyy})");
            }
        }

        if (acompanhamento.PropostasEnviadas > 0 || acompanhamento.TemLimite)
        {
            texto.AppendLine();
            if (acompanhamento.TemLimite)
            {
                texto.AppendLine(
                    $"Propostas de layout: {acompanhamento.PropostasEnviadas} enviadas, de {acompanhamento.PropostasContratadas} previstas no contrato.");

                if (acompanhamento.PassouDoLimite)
                    texto.AppendLine(
                        $"Como já foram enviadas {acompanhamento.Excedentes} " +
                        $"{(acompanhamento.Excedentes == 1 ? "proposta" : "propostas")} além do contratado, " +
                        "as próximas serão tratadas como acréscimo, a combinar.");
            }
            else
            {
                texto.AppendLine($"Propostas de layout enviadas até aqui: {acompanhamento.PropostasEnviadas}.");
            }
        }

        texto.AppendLine();
        texto.Append("Qualquer dúvida, é só me chamar.");
        return texto.ToString();
    }

    /// <summary>"Família Duarte" → "Família"; "  maria  souza " → "maria". Vazio se não há nome.</summary>
    public static string PrimeiroNome(string nome) =>
        nome.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";
}
