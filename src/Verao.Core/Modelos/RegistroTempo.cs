namespace Verao.Core.Modelos;

/// <summary>
/// Um intervalo de trabalho numa tarefa.
///
/// Enquanto <see cref="Fim"/> for nulo, o cronômetro está correndo — e continua
/// nulo mesmo que o aplicativo feche ou a máquina desligue. Fechar sozinho, com
/// a hora do fechamento, inventaria um número que ninguém conferiu; deixar em
/// aberto faz a pessoa reencontrar o registro e dizer quando parou de fato.
/// </summary>
public sealed class RegistroTempo
{
    public Guid Id { get; set; }
    public Guid TarefaId { get; set; }

    /// <summary>Quem trabalhou. É a conta de acesso, não o cadastro de equipe:
    /// horas se lançam em nome de quem está usando o aplicativo.</summary>
    public Guid UsuarioId { get; set; }

    public DateTime Inicio { get; set; }
    public DateTime? Fim { get; set; }
    public string Descricao { get; set; } = "";
    public DateTime CriadoEm { get; set; } = DateTime.Now;

    /// <summary>
    /// A própria pessoa diz, ao apertar "Iniciar" — nunca adivinhado por
    /// localização (ver servidor/24_hora_extra_local_trabalho.sql). Decide
    /// qual dos dois valores por hora vale para este intervalo.
    /// </summary>
    public bool Presencial { get; set; } = true;

    /// <summary>
    /// A pessoa pediu, ao parar, que o que passou da jornada do dia valha como
    /// hora da semana e não como extra (ver <c>BancoDeHoras</c>).
    /// </summary>
    public bool ParaSemana { get; set; }

    public bool EmAndamento => Fim is null;

    /// <summary>
    /// Consequência do início e do fim, nunca uma coluna no banco. Guardar
    /// minutos ao lado das duas pontas criaria duas respostas para a mesma
    /// pergunta, e a errada seria a que ninguém atualizou.
    /// </summary>
    public TimeSpan Duracao => (Fim ?? DateTime.Now) - Inicio;

    /// <summary>"2h 15min", "48min". Formato único, usado na lista e nos totais.</summary>
    public static string Formatar(TimeSpan d)
    {
        if (d < TimeSpan.Zero) d = TimeSpan.Zero;

        var horas = (int)d.TotalHours;
        var minutos = d.Minutes;

        if (horas == 0) return $"{minutos}min";
        return minutos == 0 ? $"{horas}h" : $"{horas}h {minutos}min";
    }

    /// <summary>
    /// "00:12:37" — o formato do cronômetro. Enquanto conta, o que a pessoa
    /// quer é ver o número andar; "0min" fica parado por um minuto inteiro e
    /// parece que o aplicativo não fez nada.
    /// </summary>
    public static string Relogio(TimeSpan d)
    {
        if (d < TimeSpan.Zero) d = TimeSpan.Zero;
        return $"{(int)d.TotalHours:00}:{d.Minutes:00}:{d.Seconds:00}";
    }
}
