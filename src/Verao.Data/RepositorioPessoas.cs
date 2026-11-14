using Verao.Core.Modelos;

namespace Verao.Data;

/// <summary>
/// O que cruza horas, pessoas e dinheiro: quem trabalha no escritório (com a
/// cor de cada um), quem está contando tempo em qual tarefa, e o pagamento de
/// salário em partes. Fica à parte do resto por ser leitura feita para a tela,
/// e não regra: nada aqui decide quanto alguém recebe (isso mora em
/// <c>CalcularAReceberDesde</c>).
/// </summary>
public sealed partial class Repositorio
{
    /// <summary>
    /// Um integrante que já tem login. É por ele que as horas se ligam a uma
    /// pessoa: <c>registro_tempo.usuario_id</c> é a conta, e o nome e a cor
    /// moram no cadastro da Equipe, ligado à conta por <c>membro.usuario_id</c>.
    /// </summary>
    public sealed record PessoaComLogin(Guid MembroId, Guid UsuarioId, string Nome, string Iniciais, int Cor);

    /// <summary>
    /// Quem tem conta no escritório, inclusive quem foi desligado: as horas
    /// antigas dele continuam na lista, e precisam de um nome e uma cor.
    /// </summary>
    public List<PessoaComLogin> ListarPessoasComLogin()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT id, usuario_id, nome, iniciais, cor
              FROM membro
             WHERE usuario_id IS NOT NULL AND usuario_id <> ''
             ORDER BY nome COLLATE NOCASE;
            """;

        var lista = new List<PessoaComLogin>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var nome = r.GetString(2);
            var iniciais = r.GetString(3);
            lista.Add(new PessoaComLogin(
                Guid.Parse(r.GetString(0)), Guid.Parse(r.GetString(1)), nome,
                iniciais.Length > 0 ? iniciais : Iniciais(nome),
                CoresDoAplicativo.Normalizar((int)r.GetInt64(4), CoresDoAplicativo.ParaCategorias)));
        }
        return lista;
    }

    /// <summary>Alguém com o cronômetro correndo numa tarefa, agora.</summary>
    public sealed record ContagemEmAndamento(
        Guid TarefaId, Guid UsuarioId, Guid MembroId, string Nome, string Iniciais, int Cor, DateTime Inicio);

    /// <summary>
    /// Todos os cronômetros abertos do escritório. É o que o cartão da tarefa
    /// usa para dizer quem está trabalhando nela. Quem tem cronômetro mas não
    /// está na Equipe (conta sem ficha) entra como "Alguém do escritório".
    /// </summary>
    public List<ContagemEmAndamento> ListarContagensEmAndamento()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT r.tarefa_id, r.usuario_id, COALESCE(m.id, ''), COALESCE(m.nome, ''),
                   COALESCE(m.iniciais, ''), COALESCE(m.cor, 0), r.inicio
              FROM registro_tempo r
              LEFT JOIN membro m ON m.usuario_id = r.usuario_id
             WHERE r.fim IS NULL AND r.tarefa_id IS NOT NULL AND r.tarefa_id <> '';
            """;

        var lista = new List<ContagemEmAndamento>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var nome = r.GetString(3);
            var iniciais = r.GetString(4);
            if (nome.Length == 0) nome = "Alguém do escritório";
            if (iniciais.Length == 0) iniciais = Iniciais(nome);

            lista.Add(new ContagemEmAndamento(
                Guid.Parse(r.GetString(0)),
                r.GetString(1).Length == 0 ? Guid.Empty : Guid.Parse(r.GetString(1)),
                r.GetString(2).Length == 0 ? Guid.Empty : Guid.Parse(r.GetString(2)),
                nome, iniciais,
                CoresDoAplicativo.Normalizar((int)r.GetInt64(5), CoresDoAplicativo.ParaCategorias),
                LerDataHora(r, 6)));
        }
        return lista;
    }

    // ------------------------------------------------------- salário em partes

    /// <summary>
    /// Quanto já foi pago em partes desde o último pagamento completo. O que
    /// falta pagar é o que as horas valem (<c>CalcularAReceberDesde</c>) menos
    /// isto — a conta das horas não muda por causa de um pagamento parcial.
    /// </summary>
    public double ObterParcialPago(Guid membroId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT parcial_pago FROM pagamento_membro WHERE membro_id = $m;";
        cmd.Parameters.AddWithValue("$m", membroId.ToString());

        return cmd.ExecuteScalar() is { } v and not DBNull ? Convert.ToDouble(v) : 0;
    }

    /// <summary>
    /// Registra no Entradas/Saídas o pagamento de salário que acabou de ser
    /// feito: uma saída com o nome da pessoa. Entra na categoria "Equipe" se o
    /// escritório tiver uma com esse nome (as saídas de salário já caem ali na
    /// pizza); se não tiver, fica sem categoria — criar categoria por conta
    /// própria é decisão do escritório, não do aplicativo.
    /// </summary>
    public Guid LancarPagamentoDeSalario(string nomeDaPessoa, double valor, bool parcial)
    {
        var categoria = ListarCategoriasDeLancamento()
            .FirstOrDefault(c => string.Equals(c.Nome, "Equipe", StringComparison.OrdinalIgnoreCase));

        return CriarLancamento(new Lancamento
        {
            Tipo = TipoLancamento.Saida,
            Valor = Math.Round(valor, 2),
            Descricao = parcial ? "Salário (pagamento parcial)" : "Salário",
            NomeContraparte = nomeDaPessoa,
            DataTransacao = DateTime.Today,
            CategoriaId = categoria?.Id
        });
    }
}
