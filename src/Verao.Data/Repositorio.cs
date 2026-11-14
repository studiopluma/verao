using Verao.Core;
using Verao.Core.Modelos;
using Microsoft.Data.Sqlite;

namespace Verao.Data;

/// <summary>
/// Leitura e gravação de tudo que o quadro de tarefas precisa.
/// Sem framework de ORM de propósito: o SQL fica visível e o aplicativo
/// continua leve. Datas são guardadas como texto ISO para não depender do
/// idioma da máquina.
/// </summary>
public sealed partial class Repositorio(Banco banco)
{
    private readonly Banco _banco = banco;

    private const string Iso = "yyyy-MM-dd";

    /// <summary>
    /// Data vinda do banco, tolerante ao que não é data.
    ///
    /// O espelho pode receber campo vazio quando o servidor ainda não gravou o
    /// valor. Uma lista inteira não pode deixar de abrir por causa disso: o
    /// registro aparece com data de hoje e a vida segue.
    /// </summary>
    private static DateTime LerDataHora(SqliteDataReader r, int coluna)
    {
        var texto = r.IsDBNull(coluna) ? null : r.GetString(coluna);
        return DateTime.TryParse(texto, out var d) ? d : DateTime.Now;
    }

    private static DateTime? LerDataHoraOuNulo(SqliteDataReader r, int coluna)
    {
        if (r.IsDBNull(coluna)) return null;
        return DateTime.TryParse(r.GetString(coluna), out var d) ? d : null;
    }

    private static DateOnly? LerDataOuNulo(SqliteDataReader r, int coluna)
    {
        if (r.IsDBNull(coluna)) return null;
        var texto = r.GetString(coluna);
        return DateOnly.TryParse(texto, out var d) ? d : null;
    }

    // ------------------------------------------------------------- preferências

    public string LerConfig(string chave, string padrao = "")
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT valor FROM config WHERE chave = $c;";
        cmd.Parameters.AddWithValue("$c", chave);
        return cmd.ExecuteScalar() as string ?? padrao;
    }

    public void GravarConfig(string chave, string valor)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        // O identificador só vale para linha nova: se a chave já existe, a
        // linha mantém o dela — é assim que o servidor reconhece a mesma.
        cmd.CommandText = """
            INSERT INTO config (id, chave, valor) VALUES ($id, $c, $v)
            ON CONFLICT(chave) DO UPDATE SET valor = excluded.valor;
            """;
        cmd.Parameters.AddWithValue("$id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("$c", chave);
        cmd.Parameters.AddWithValue("$v", valor);
        cmd.ExecuteNonQuery();
    }

    // ---------------------------------------------------------------- colunas

    public List<Coluna> ListarColunas()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT id, nome, ordem, conclui FROM coluna ORDER BY ordem, id;";

        var lista = new List<Coluna>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            lista.Add(new Coluna
            {
                Id = Guid.Parse(r.GetString(0)),
                Nome = r.GetString(1),
                Ordem = r.GetInt32(2),
                Conclui = r.GetInt32(3) == 1
            });
        }
        return lista;
    }

    public Guid CriarColuna(string nome)
    {
        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO coluna (id, nome, ordem, conclui)
            VALUES ($id, $nome, COALESCE((SELECT MAX(ordem) + 1 FROM coluna), 0), 0);
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$nome", nome);
        cmd.ExecuteNonQuery();
        return id;
    }

    public void RenomearColuna(Guid id, string nome)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE coluna SET nome = $nome WHERE id = $id;";
        cmd.Parameters.AddWithValue("$nome", nome);
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    public int ContarTarefasDaColuna(Guid colunaId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM tarefa WHERE coluna_id = $id;";
        cmd.Parameters.AddWithValue("$id", colunaId.ToString());
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    /// <summary>Só remove se estiver vazia — evita apagar trabalho sem querer.</summary>
    public bool ExcluirColunaSeVazia(Guid id)
    {
        using var con = _banco.Abrir();

        using var conta = con.CreateCommand();
        conta.CommandText = "SELECT COUNT(*) FROM tarefa WHERE coluna_id = $id;";
        conta.Parameters.AddWithValue("$id", id.ToString());
        if (Convert.ToInt32(conta.ExecuteScalar()) > 0)
            return false;

        using var cmd = con.CreateCommand();
        cmd.CommandText = "DELETE FROM coluna WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
        return true;
    }

    // --------------------------------------------------------------- projetos

    /// <summary>Projeto com os números que o cartão mostra.</summary>
    public sealed record ProjetoNoPainel(Projeto Projeto, int TarefasAbertas, int TarefasConcluidas);

    private const string CamposProjeto =
        "id, nome, codigo, cliente, situacao, inicio, entrega, criado_em, contato_id, " +
        "tipo_projeto_id, area_construida, pasta_drive_id";

    private static Projeto LerProjeto(SqliteDataReader r) => new()
    {
        Id = Guid.Parse(r.GetString(0)),
        Nome = r.GetString(1),
        Codigo = r.GetString(2),
        Cliente = r.GetString(3),
        Situacao = (SituacaoProjeto)r.GetInt32(4),
        Inicio = LerDataOuNulo(r, 5),
        Entrega = LerDataOuNulo(r, 6),
        CriadoEm = LerDataHora(r, 7),
        ContatoId = r.IsDBNull(8) ? null : Guid.Parse(r.GetString(8)),
        TipoProjetoId = r.IsDBNull(9) ? null : Guid.Parse(r.GetString(9)),
        AreaConstruida = r.IsDBNull(10) ? null : r.GetDouble(10),
        PastaDriveId = r.IsDBNull(11) ? null : r.GetString(11)
    };

    /// <summary>
    /// Usada nas listas de escolha e no quadro. Arquivados ficam de fora, mas
    /// continuam no banco com todo o histórico.
    /// </summary>
    public List<Projeto> ListarProjetos(bool incluirArquivados = false)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = incluirArquivados
            ? $"SELECT {CamposProjeto} FROM projeto ORDER BY situacao, nome;"
            : $"SELECT {CamposProjeto} FROM projeto WHERE situacao <> 3 ORDER BY situacao, nome;";

        var lista = new List<Projeto>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(LerProjeto(r));
        return lista;
    }

    public Projeto? ObterProjeto(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = $"SELECT {CamposProjeto} FROM projeto WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());

        using var r = cmd.ExecuteReader();
        return r.Read() ? LerProjeto(r) : null;
    }

    /// <summary>
    /// Devolve todos os projetos, inclusive arquivados. Quais situações ficam
    /// visíveis é decisão da tela, não do banco.
    /// </summary>
    public List<ProjetoNoPainel> ListarProjetosDoPainel()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = $"""
            SELECT {string.Join(", ", CamposProjeto.Split(", ").Select(c => "p." + c))},
                   (SELECT COUNT(*) FROM tarefa t
                     WHERE t.projeto_id = p.id AND t.concluida_em IS NULL),
                   (SELECT COUNT(*) FROM tarefa t
                     WHERE t.projeto_id = p.id AND t.concluida_em IS NOT NULL)
              FROM projeto p
             ORDER BY p.situacao, p.nome;
            """;

        var lista = new List<ProjetoNoPainel>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(new ProjetoNoPainel(LerProjeto(r), r.GetInt32(12), r.GetInt32(13)));
        return lista;
    }

    public Guid CriarProjeto(string nome, string codigo = "", string cliente = "")
    {
        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = $"""
            INSERT INTO projeto (id, nome, codigo, cliente, situacao, criado_em, cor)
            VALUES ($id, $nome, $codigo, $cliente, 0, $criado, {CorMenosUsada("projeto")});
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$nome", nome);
        cmd.Parameters.AddWithValue("$codigo", codigo);
        cmd.Parameters.AddWithValue("$cliente", cliente);
        cmd.Parameters.AddWithValue("$criado", DateTime.Now.ToString("o"));
        cmd.ExecuteNonQuery();
        return id;
    }

    public void SalvarProjeto(Projeto p)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            UPDATE projeto
               SET nome             = $nome,
                   codigo           = $codigo,
                   cliente          = $cliente,
                   contato_id       = $contato,
                   situacao         = $situacao,
                   inicio           = $inicio,
                   entrega          = $entrega,
                   tipo_projeto_id  = $tipo,
                   area_construida  = $area,
                   pasta_drive_id   = $pasta
             WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$nome", p.Nome);
        cmd.Parameters.AddWithValue("$codigo", p.Codigo);
        cmd.Parameters.AddWithValue("$cliente", p.Cliente);
        cmd.Parameters.AddWithValue("$contato", (object?)p.ContatoId?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$situacao", (int)p.Situacao);
        cmd.Parameters.AddWithValue("$inicio", p.Inicio is { } i ? i.ToString(Iso) : DBNull.Value);
        cmd.Parameters.AddWithValue("$entrega", p.Entrega is { } e ? e.ToString(Iso) : DBNull.Value);
        cmd.Parameters.AddWithValue("$tipo", (object?)p.TipoProjetoId?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$area", (object?)p.AreaConstruida ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$pasta", (object?)p.PastaDriveId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$id", p.Id.ToString());
        cmd.ExecuteNonQuery();
    }

    public int ContarTarefasDoProjeto(Guid projetoId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM tarefa WHERE projeto_id = $id;";
        cmd.Parameters.AddWithValue("$id", projetoId.ToString());
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    /// <summary>
    /// Remove o projeto. As tarefas dele não são apagadas: perdem o vínculo e
    /// continuam no quadro, para que nada de trabalho suma por engano.
    /// </summary>
    public void ExcluirProjeto(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        // O servidor leva reuniões e propostas junto (on delete cascade); o espelho local não
        // repete a cascata, então apaga aqui, primeiro os filhos.
        cmd.CommandText = """
            DELETE FROM reuniao WHERE projeto_id = $id;
            DELETE FROM acompanhamento_projeto WHERE id = $id;
            DELETE FROM projeto WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    // ---------------------------------------------------------------- membros

    private const string CamposMembro =
        "id, nome, cargo, iniciais, email, telefone, documento, cep, logradouro, " +
        "numero, complemento, bairro, cidade, uf, observacoes, ativo, criado_em, usuario_id";

    private static Membro LerMembro(SqliteDataReader r) => new()
    {
        Id = Guid.Parse(r.GetString(0)),
        Nome = r.GetString(1),
        Cargo = r.GetString(2),
        Iniciais = r.GetString(3),
        Email = r.GetString(4),
        Telefone = r.GetString(5),
        Documento = r.GetString(6),
        Cep = r.GetString(7),
        Logradouro = r.GetString(8),
        Numero = r.GetString(9),
        Complemento = r.GetString(10),
        Bairro = r.GetString(11),
        Cidade = r.GetString(12),
        Uf = r.GetString(13),
        Observacoes = r.GetString(14),
        Ativo = r.GetInt32(15) == 1,
        CriadoEm = LerDataHora(r, 16),
        UsuarioId = r.IsDBNull(17) ? null : Guid.Parse(r.GetString(17))
    };

    public List<Membro> ListarMembros(bool incluirInativos = false)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = incluirInativos
            ? $"SELECT {CamposMembro} FROM membro ORDER BY ativo DESC, nome;"
            : $"SELECT {CamposMembro} FROM membro WHERE ativo = 1 ORDER BY nome;";

        var lista = new List<Membro>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(LerMembro(r));
        return lista;
    }

    public Membro? ObterMembro(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = $"SELECT {CamposMembro} FROM membro WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());

        using var r = cmd.ExecuteReader();
        return r.Read() ? LerMembro(r) : null;
    }

    public Guid CriarMembro(string nome = "Novo integrante", string iniciais = "", string email = "")
    {
        if (string.IsNullOrWhiteSpace(iniciais))
            iniciais = Iniciais(nome);

        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = $"""
            INSERT INTO membro (id, nome, iniciais, email, ativo, criado_em, cor)
            VALUES ($id, $nome, $iniciais, $email, 1, $criado,
                    {CorMenosUsada("membro", CoresDoAplicativo.ParaCategorias)});
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$nome", nome);
        cmd.Parameters.AddWithValue("$iniciais", iniciais);
        cmd.Parameters.AddWithValue("$email", email);
        cmd.Parameters.AddWithValue("$criado", DateTime.Now.ToString("o"));
        cmd.ExecuteNonQuery();
        return id;
    }

    public void SalvarMembro(Membro m)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            UPDATE membro
               SET nome = $nome, cargo = $cargo, iniciais = $iniciais, email = $email,
                   telefone = $telefone, documento = $documento, cep = $cep,
                   logradouro = $logradouro, numero = $numero, complemento = $complemento,
                   bairro = $bairro, cidade = $cidade, uf = $uf,
                   observacoes = $observacoes, ativo = $ativo
             WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$nome", m.Nome);
        cmd.Parameters.AddWithValue("$cargo", m.Cargo);
        cmd.Parameters.AddWithValue("$iniciais", m.Iniciais);
        cmd.Parameters.AddWithValue("$email", m.Email);
        cmd.Parameters.AddWithValue("$telefone", m.Telefone);
        cmd.Parameters.AddWithValue("$documento", m.Documento);
        cmd.Parameters.AddWithValue("$cep", m.Cep);
        cmd.Parameters.AddWithValue("$logradouro", m.Logradouro);
        cmd.Parameters.AddWithValue("$numero", m.Numero);
        cmd.Parameters.AddWithValue("$complemento", m.Complemento);
        cmd.Parameters.AddWithValue("$bairro", m.Bairro);
        cmd.Parameters.AddWithValue("$cidade", m.Cidade);
        cmd.Parameters.AddWithValue("$uf", m.Uf);
        cmd.Parameters.AddWithValue("$observacoes", m.Observacoes);
        cmd.Parameters.AddWithValue("$ativo", m.Ativo ? 1 : 0);
        cmd.Parameters.AddWithValue("$id", m.Id.ToString());
        cmd.ExecuteNonQuery();
    }

    public int ContarTarefasDoMembro(Guid membroId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM tarefa WHERE membro_id = $id;";
        cmd.Parameters.AddWithValue("$id", membroId.ToString());
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    /// <summary>
    /// Remove o integrante. As tarefas dele não são apagadas: ficam sem
    /// responsável, do mesmo jeito que acontece ao excluir um projeto.
    /// </summary>
    public void ExcluirMembro(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "DELETE FROM membro WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    public static string Iniciais(string nome)
    {
        var partes = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length == 0) return "?";
        if (partes.Length == 1) return partes[0][..Math.Min(2, partes[0].Length)].ToUpperInvariant();
        return $"{partes[0][0]}{partes[^1][0]}".ToUpperInvariant();
    }

    // ---------------------------------------------------------------- tarefas

    /// <summary>Uma tarefa junto com os dados que o cartão mostra.</summary>
    public sealed record TarefaNoQuadro(
        Tarefa Tarefa,
        string ProjetoNome,
        string ProjetoCodigo,
        string ResponsavelIniciais,
        int ChecklistTotal,
        int ChecklistFeitos);

    public List<TarefaNoQuadro> ListarTarefasDoQuadro()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT  t.id, t.titulo, t.descricao, t.projeto_id, t.membro_id, t.coluna_id,
                    t.prioridade, t.etapa, t.prazo, t.ordem, t.criada_em, t.concluida_em,
                    COALESCE(p.nome, ''), COALESCE(p.codigo, ''), COALESCE(m.iniciais, ''),
                    (SELECT COUNT(*) FROM checklist_item c WHERE c.tarefa_id = t.id),
                    (SELECT COUNT(*) FROM checklist_item c WHERE c.tarefa_id = t.id AND c.feito = 1),
                    t.modelo_origem_id
            FROM tarefa t
            LEFT JOIN projeto p ON p.id = t.projeto_id
            LEFT JOIN membro  m ON m.id = t.membro_id
            ORDER BY t.coluna_id, t.ordem, t.id;
            """;

        var lista = new List<TarefaNoQuadro>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var tarefa = new Tarefa
            {
                Id = Guid.Parse(r.GetString(0)),
                Titulo = r.GetString(1),
                Descricao = r.GetString(2),
                ProjetoId = r.IsDBNull(3) ? null : Guid.Parse(r.GetString(3)),
                MembroId = r.IsDBNull(4) ? null : Guid.Parse(r.GetString(4)),
                ColunaId = Guid.Parse(r.GetString(5)),
                Prioridade = (Prioridade)r.GetInt32(6),
                Etapa = r.GetString(7),
                Prazo = LerDataOuNulo(r, 8),
                Ordem = r.GetInt32(9),
                CriadaEm = LerDataHora(r, 10),
                ConcluidaEm = LerDataHoraOuNulo(r, 11),
                ModeloOrigemId = r.IsDBNull(17) ? null : Guid.Parse(r.GetString(17))
            };

            lista.Add(new TarefaNoQuadro(
                tarefa, r.GetString(12), r.GetString(13), r.GetString(14),
                r.GetInt32(15), r.GetInt32(16)));
        }
        return lista;
    }

    public Guid CriarTarefa(string titulo, Guid colunaId, Guid? projetoId = null)
    {
        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        // Se a tarefa já nasce numa coluna que encerra o trabalho, ela também já
        // nasce concluída — senão apareceria como atrasada para sempre.
        cmd.CommandText = $"""
            INSERT INTO tarefa (id, titulo, descricao, projeto_id, coluna_id, prioridade, ordem, criada_em, concluida_em, cor)
            VALUES ($id, $titulo, '', $projeto, $coluna, 1,
                    COALESCE((SELECT MAX(ordem) + 1 FROM tarefa WHERE coluna_id = $coluna), 0),
                    $criada,
                    CASE WHEN (SELECT conclui FROM coluna WHERE id = $coluna) = 1
                         THEN $criada ELSE NULL END,
                    {CorMenosUsada("tarefa")});
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$titulo", titulo);
        cmd.Parameters.AddWithValue("$projeto", (object?)projetoId?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$coluna", colunaId.ToString());
        cmd.Parameters.AddWithValue("$criada", DateTime.Now.ToString("o"));
        cmd.ExecuteNonQuery();
        return id;
    }

    /// <summary>
    /// Move a tarefa para outra coluna. Se a coluna de destino encerra o
    /// trabalho, grava a data de conclusão; ao sair dela, a data é apagada.
    /// </summary>
    public void MoverTarefa(Guid tarefaId, Guid colunaDestinoId, bool destinoConclui)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            UPDATE tarefa
               SET coluna_id    = $coluna,
                   ordem        = COALESCE((SELECT MAX(ordem) + 1 FROM tarefa WHERE coluna_id = $coluna), 0),
                   concluida_em = CASE WHEN $conclui = 1 THEN COALESCE(concluida_em, $agora) ELSE NULL END
             WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$coluna", colunaDestinoId);
        cmd.Parameters.AddWithValue("$conclui", destinoConclui ? 1 : 0);
        cmd.Parameters.AddWithValue("$agora", DateTime.Now.ToString("o"));
        cmd.Parameters.AddWithValue("$id", tarefaId.ToString());
        cmd.ExecuteNonQuery();

        // Tarefa que chega à coluna que encerra o trabalho não pode ficar com
        // checklist pela metade: o cartão mostraria "3/8" numa tarefa
        // concluída. Só marca o que ainda não estava marcado, para não
        // regravar à toa (cada linha alterada entra na fila de sincronismo).
        // O contrário não vale: sair da coluna não desmarca nada, porque quem
        // reabre uma tarefa não quer perder o que já tinha conferido.
        if (!destinoConclui) return;

        using var marcar = con.CreateCommand();
        marcar.CommandText = "UPDATE checklist_item SET feito = 1 WHERE tarefa_id = $id AND feito = 0;";
        marcar.Parameters.AddWithValue("$id", tarefaId.ToString());
        marcar.ExecuteNonQuery();
    }

    public void ExcluirTarefa(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "DELETE FROM tarefa WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }


    // -------------------------------------------------------- edição da tarefa

    public Tarefa? ObterTarefa(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT id, titulo, descricao, projeto_id, membro_id, coluna_id,
                   prioridade, etapa, prazo, ordem, criada_em, concluida_em,
                   inicio, duracao_dias, depende_de, folga_dias
              FROM tarefa WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());

        using var r = cmd.ExecuteReader();
        if (!r.Read())
            return null;

        return new Tarefa
        {
            Id = Guid.Parse(r.GetString(0)),
            Titulo = r.GetString(1),
            Descricao = r.GetString(2),
            ProjetoId = r.IsDBNull(3) ? null : Guid.Parse(r.GetString(3)),
            MembroId = r.IsDBNull(4) ? null : Guid.Parse(r.GetString(4)),
            ColunaId = Guid.Parse(r.GetString(5)),
            Prioridade = (Prioridade)r.GetInt32(6),
            Etapa = r.GetString(7),
            Prazo = LerDataOuNulo(r, 8),
            Ordem = r.GetInt32(9),
            CriadaEm = LerDataHora(r, 10),
            ConcluidaEm = LerDataHoraOuNulo(r, 11),
            Inicio = LerDataOuNulo(r, 12),
            DuracaoDias = r.GetInt32(13),
            DependeDe = r.IsDBNull(14) ? null : Guid.Parse(r.GetString(14)),
            FolgaDias = r.GetInt32(15)
        };
    }

    /// <summary>Tarefa mais o andamento do checklist, para preencher a barra.</summary>
    public sealed record TarefaNoCronograma(Tarefa Tarefa, int ChecklistTotal, int ChecklistFeitos)
    {
        /// <summary>
        /// Quanto da tarefa já está pronto, de 0 a 1. Sem checklist não há como
        /// medir parcial: ou está concluída, ou está em branco.
        /// </summary>
        public double Progresso => Tarefa.ConcluidaEm is not null
            ? 1
            : ChecklistTotal == 0 ? 0 : (double)ChecklistFeitos / ChecklistTotal;
    }

    public List<TarefaNoCronograma> ListarCronograma()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT t.id, t.titulo, t.descricao, t.projeto_id, t.membro_id, t.coluna_id,
                   t.prioridade, t.etapa, t.prazo, t.ordem, t.criada_em, t.concluida_em,
                   t.inicio, t.duracao_dias, t.depende_de, t.folga_dias,
                   (SELECT COUNT(*) FROM checklist_item c WHERE c.tarefa_id = t.id),
                   (SELECT COUNT(*) FROM checklist_item c WHERE c.tarefa_id = t.id AND c.feito = 1)
              FROM tarefa t
             ORDER BY t.projeto_id, t.ordem, t.id;
            """;

        var lista = new List<TarefaNoCronograma>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var tarefa = new Tarefa
            {
                Id = Guid.Parse(r.GetString(0)),
                Titulo = r.GetString(1),
                Descricao = r.GetString(2),
                ProjetoId = r.IsDBNull(3) ? null : Guid.Parse(r.GetString(3)),
                MembroId = r.IsDBNull(4) ? null : Guid.Parse(r.GetString(4)),
                ColunaId = Guid.Parse(r.GetString(5)),
                Prioridade = (Prioridade)r.GetInt32(6),
                Etapa = r.GetString(7),
                Prazo = LerDataOuNulo(r, 8),
                Ordem = r.GetInt32(9),
                CriadaEm = LerDataHora(r, 10),
                ConcluidaEm = LerDataHoraOuNulo(r, 11),
                Inicio = LerDataOuNulo(r, 12),
                DuracaoDias = r.GetInt32(13),
                DependeDe = r.IsDBNull(14) ? null : Guid.Parse(r.GetString(14)),
                FolgaDias = r.GetInt32(15)
            };

            lista.Add(new TarefaNoCronograma(tarefa, r.GetInt32(16), r.GetInt32(17)));
        }
        return lista;
    }

    /// <summary>Todas as tarefas, com o que o cronograma precisa para desenhar.</summary>
    public List<Tarefa> ListarTarefasParaCronograma()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT id, titulo, descricao, projeto_id, membro_id, coluna_id,
                   prioridade, etapa, prazo, ordem, criada_em, concluida_em,
                   inicio, duracao_dias, depende_de, folga_dias
              FROM tarefa
             ORDER BY projeto_id, ordem, id;
            """;

        var lista = new List<Tarefa>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            lista.Add(new Tarefa
            {
                Id = Guid.Parse(r.GetString(0)),
                Titulo = r.GetString(1),
                Descricao = r.GetString(2),
                ProjetoId = r.IsDBNull(3) ? null : Guid.Parse(r.GetString(3)),
                MembroId = r.IsDBNull(4) ? null : Guid.Parse(r.GetString(4)),
                ColunaId = Guid.Parse(r.GetString(5)),
                Prioridade = (Prioridade)r.GetInt32(6),
                Etapa = r.GetString(7),
                Prazo = LerDataOuNulo(r, 8),
                Ordem = r.GetInt32(9),
                CriadaEm = LerDataHora(r, 10),
                ConcluidaEm = LerDataHoraOuNulo(r, 11),
                Inicio = LerDataOuNulo(r, 12),
                DuracaoDias = r.GetInt32(13),
                DependeDe = r.IsDBNull(14) ? null : Guid.Parse(r.GetString(14)),
                FolgaDias = r.GetInt32(15)
            });
        }
        return lista;
    }

    /// <summary>Grava os campos editáveis. A coluna é mudada pelo arrasto, não aqui.</summary>
    public void SalvarTarefa(Tarefa t)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            UPDATE tarefa
               SET titulo     = $titulo,
                   descricao  = $descricao,
                   projeto_id = $projeto,
                   membro_id  = $membro,
                   prioridade = $prioridade,
                   etapa      = $etapa,
                   prazo      = $prazo,
                   inicio     = $inicio,
                   duracao_dias = $duracao,
                   depende_de = $depende,
                   folga_dias = $folga
             WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$titulo", t.Titulo);
        cmd.Parameters.AddWithValue("$descricao", t.Descricao);
        cmd.Parameters.AddWithValue("$projeto", (object?)t.ProjetoId?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$membro", (object?)t.MembroId?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$prioridade", (int)t.Prioridade);
        cmd.Parameters.AddWithValue("$etapa", t.Etapa);
        cmd.Parameters.AddWithValue("$prazo", t.Prazo is { } p ? p.ToString(Iso) : DBNull.Value);
        cmd.Parameters.AddWithValue("$inicio", t.Inicio is { } i ? i.ToString(Iso) : DBNull.Value);
        cmd.Parameters.AddWithValue("$duracao", Math.Max(1, t.DuracaoDias));
        cmd.Parameters.AddWithValue("$depende", (object?)t.DependeDe?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$folga", Math.Max(0, t.FolgaDias));
        cmd.Parameters.AddWithValue("$id", t.Id.ToString());
        cmd.ExecuteNonQuery();
    }

    // ------------------------------------------------------------------ checklist

    public List<ItemChecklist> ListarChecklist(Guid tarefaId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT id, tarefa_id, texto, feito, ordem
              FROM checklist_item WHERE tarefa_id = $t ORDER BY ordem, id;
            """;
        cmd.Parameters.AddWithValue("$t", tarefaId);

        var lista = new List<ItemChecklist>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            lista.Add(new ItemChecklist
            {
                Id = Guid.Parse(r.GetString(0)),
                TarefaId = Guid.Parse(r.GetString(1)),
                Texto = r.GetString(2),
                Feito = r.GetInt32(3) == 1,
                Ordem = r.GetInt32(4)
            });
        }
        return lista;
    }

    public Guid AdicionarItemChecklist(Guid tarefaId, string texto)
    {
        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO checklist_item (id, tarefa_id, texto, feito, ordem)
            VALUES ($id, $t, $x, 0,
                    COALESCE((SELECT MAX(ordem) + 1 FROM checklist_item WHERE tarefa_id = $t), 0));
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$t", tarefaId.ToString());
        cmd.Parameters.AddWithValue("$x", texto);
        cmd.ExecuteNonQuery();
        return id;
    }

    public void SalvarItemChecklist(Guid id, string texto, bool feito)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE checklist_item SET texto = $x, feito = $f WHERE id = $id;";
        cmd.Parameters.AddWithValue("$x", texto);
        cmd.Parameters.AddWithValue("$f", feito ? 1 : 0);
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    /// <summary>Regrava a ordem de todos os itens de uma vez.</summary>
    public void ReordenarChecklist(IEnumerable<Guid> idsNaOrdem)
    {
        using var con = _banco.Abrir();
        using var tx = con.BeginTransaction();

        var ordem = 0;
        foreach (var id in idsNaOrdem)
        {
            using var cmd = con.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE checklist_item SET ordem = $o WHERE id = $id;";
            cmd.Parameters.AddWithValue("$o", ordem++);
            cmd.Parameters.AddWithValue("$id", id.ToString());
            cmd.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public void ExcluirItemChecklist(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "DELETE FROM checklist_item WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    // --------------------------------------------------------------- contatos

    private const string CamposContato =
        "id, nome, tipo, papel, documento, email, telefone, cep, logradouro, " +
        "numero, complemento, bairro, cidade, uf, observacoes, criado_em";

    private static Contato LerContato(SqliteDataReader r) => new()
    {
        Id = Guid.Parse(r.GetString(0)),
        Nome = r.GetString(1),
        Tipo = (TipoPessoa)r.GetInt32(2),
        Papel = (PapelContato)r.GetInt32(3),
        Documento = r.GetString(4),
        Email = r.GetString(5),
        Telefone = r.GetString(6),
        Cep = r.GetString(7),
        Logradouro = r.GetString(8),
        Numero = r.GetString(9),
        Complemento = r.GetString(10),
        Bairro = r.GetString(11),
        Cidade = r.GetString(12),
        Uf = r.GetString(13),
        Observacoes = r.GetString(14),
        CriadoEm = LerDataHora(r, 15)
    };

    /// <summary>
    /// Lista os contatos, opcionalmente filtrando por texto. A busca ignora a
    /// pontuação do documento, então "123.456" e "123456" encontram o mesmo.
    /// </summary>
    public List<Contato> ListarContatos(string busca = "", PapelContato? papel = null)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();

        var termo = busca.Trim();
        var digitos = Documentos.SoDigitos(termo);

        cmd.CommandText = $"""
            SELECT {CamposContato} FROM contato
             WHERE ($busca = ''
                    OR nome     LIKE '%' || $busca || '%'
                    OR email    LIKE '%' || $busca || '%'
                    OR cidade   LIKE '%' || $busca || '%'
                    OR bairro   LIKE '%' || $busca || '%'
                    OR ($digitos <> '' AND documento LIKE '%' || $digitos || '%')
                    OR ($digitos <> '' AND telefone  LIKE '%' || $digitos || '%'))
               AND ($papel < 0 OR papel = $papel)
             ORDER BY nome;
            """;
        cmd.Parameters.AddWithValue("$busca", termo);
        cmd.Parameters.AddWithValue("$digitos", digitos);
        cmd.Parameters.AddWithValue("$papel", papel is null ? -1 : (int)papel);

        var lista = new List<Contato>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(LerContato(r));
        return lista;
    }

    /// <summary>Contatos de um papel específico, para os campos de escolha.</summary>
    public List<Contato> ListarContatosPorPapel(PapelContato papel) =>
        ListarContatos(papel: papel);

    public Guid CriarContato(string nome = "Novo contato")
    {
        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO contato (id, nome, criado_em) VALUES ($id, $nome, $criado);
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$nome", nome);
        cmd.Parameters.AddWithValue("$criado", DateTime.Now.ToString("o"));
        cmd.ExecuteNonQuery();
        return id;
    }

    public void SalvarContato(Contato c)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            UPDATE contato
               SET nome = $nome, tipo = $tipo, papel = $papel, documento = $documento,
                   email = $email, telefone = $telefone, cep = $cep,
                   logradouro = $logradouro, numero = $numero, complemento = $complemento,
                   bairro = $bairro, cidade = $cidade, uf = $uf, observacoes = $observacoes
             WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$nome", c.Nome);
        cmd.Parameters.AddWithValue("$tipo", (int)c.Tipo);
        cmd.Parameters.AddWithValue("$papel", (int)c.Papel);
        cmd.Parameters.AddWithValue("$documento", c.Documento);
        cmd.Parameters.AddWithValue("$email", c.Email);
        cmd.Parameters.AddWithValue("$telefone", c.Telefone);
        cmd.Parameters.AddWithValue("$cep", c.Cep);
        cmd.Parameters.AddWithValue("$logradouro", c.Logradouro);
        cmd.Parameters.AddWithValue("$numero", c.Numero);
        cmd.Parameters.AddWithValue("$complemento", c.Complemento);
        cmd.Parameters.AddWithValue("$bairro", c.Bairro);
        cmd.Parameters.AddWithValue("$cidade", c.Cidade);
        cmd.Parameters.AddWithValue("$uf", c.Uf);
        cmd.Parameters.AddWithValue("$observacoes", c.Observacoes);
        cmd.Parameters.AddWithValue("$id", c.Id.ToString());
        cmd.ExecuteNonQuery();
    }

    public void ExcluirContato(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "DELETE FROM contato WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    // O prazo deixou de ser gravado. Ele é consequência do início, da duração
    // e da corrente de dependências, e é calculado na hora de mostrar — no
    // quadro, no cronograma e no painel, pelo mesmo caminho. A coluna continua
    // no banco com o último valor escrito, e ninguém a lê para exibir.

    /// <summary>Grava o plano da tarefa de uma vez: início, duração e folga.</summary>
    public void AtualizarPlano(Guid tarefaId, DateOnly? inicio, int duracao, int folga)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            UPDATE tarefa
               SET inicio = $i, duracao_dias = $d, folga_dias = $f
             WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$i", inicio is { } x ? x.ToString(Iso) : DBNull.Value);
        cmd.Parameters.AddWithValue("$d", Math.Max(1, duracao));
        cmd.Parameters.AddWithValue("$f", Math.Max(0, folga));
        cmd.Parameters.AddWithValue("$id", tarefaId.ToString());
        cmd.ExecuteNonQuery();
    }

    /// <summary>Grava só a duração, usada ao esticar a barra no cronograma.</summary>
    public void AtualizarDuracao(Guid tarefaId, int dias)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE tarefa SET duracao_dias = $d WHERE id = $id;";
        cmd.Parameters.AddWithValue("$d", Math.Max(1, dias));
        cmd.Parameters.AddWithValue("$id", tarefaId.ToString());
        cmd.ExecuteNonQuery();
    }

    // ------------------------------------------------ calendário de trabalho

    public List<DateOnly> ListarDiasSemTrabalho()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT data FROM dia_sem_trabalho ORDER BY data;";

        var lista = new List<DateOnly>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(DateOnly.ParseExact(r.GetString(0), Iso));
        return lista;
    }

    public CalendarioTrabalho CarregarCalendario() => new(ListarDiasSemTrabalho());

    public void MarcarDiaSemTrabalho(DateOnly dia, string motivo = "")
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dia_sem_trabalho (id, data, motivo) VALUES ($id, $d, $m)
            ON CONFLICT(data) DO UPDATE SET motivo = excluded.motivo;
            """;
        cmd.Parameters.AddWithValue("$id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("$d", dia.ToString(Iso));
        cmd.Parameters.AddWithValue("$m", motivo);
        cmd.ExecuteNonQuery();
    }

    public void DesmarcarDiaSemTrabalho(DateOnly dia)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "DELETE FROM dia_sem_trabalho WHERE data = $d;";
        cmd.Parameters.AddWithValue("$d", dia.ToString(Iso));
        cmd.ExecuteNonQuery();
    }

    // ------------------------------------------------------- primeira abertura

    /// <summary>
    /// Na primeira vez, deixa o quadro com um exemplo de cada coisa para você
    /// enxergar o formato. Some assim que existirem dados de verdade.
    /// </summary>
    public void SemearSePrimeiraVez()
    {
        using var con = _banco.Abrir();
        using var conta = con.CreateCommand();
        conta.CommandText = "SELECT COUNT(*) FROM tarefa;";
        if (Convert.ToInt32(conta.ExecuteScalar()) > 0)
            return;

        var membro = CriarMembro("Mayckon Vares", "MV");
        var casa = CriarProjeto("Residência Vila Nova", "RVN", "Família Duarte");
        var loja = CriarProjeto("Reforma Loja Centro", "RLC", "Ótica Miraflores");

        // datas de exemplo, para o cartão do projeto não nascer vazio
        var pCasa = ObterProjeto(casa)!;
        pCasa.Inicio = DateOnly.FromDateTime(DateTime.Today.AddDays(-45));
        pCasa.Entrega = DateOnly.FromDateTime(DateTime.Today.AddDays(60));
        SalvarProjeto(pCasa);

        var pLoja = ObterProjeto(loja)!;
        pLoja.Inicio = DateOnly.FromDateTime(DateTime.Today.AddDays(-20));
        pLoja.Entrega = DateOnly.FromDateTime(DateTime.Today.AddDays(25));
        SalvarProjeto(pLoja);

        // No escritório de verdade quem cria as colunas iniciais é o servidor,
        // ao criar a empresa. Aqui não há servidor, então elas nascem junto.
        if (ListarColunas().Count == 0)
            foreach (var nome in new[] { "A fazer", "Em andamento", "Concluído" })
                CriarColuna(nome);

        var colunas = ListarColunas();
        Guid Col(string nome) => colunas.First(c => c.Nome == nome).Id;

        void Nova(string titulo, string coluna, Guid projeto, Prioridade p, int? diasAtePrazo, string[] check)
        {
            var id = CriarTarefa(titulo, Col(coluna), projeto);

            using var con2 = _banco.Abrir();
            using var up = con2.CreateCommand();
            up.CommandText = "UPDATE tarefa SET prioridade = $p, prazo = $prazo, membro_id = $m WHERE id = $id;";
            up.Parameters.AddWithValue("$p", (int)p);
            up.Parameters.AddWithValue("$prazo", diasAtePrazo is null
                ? DBNull.Value
                : DateOnly.FromDateTime(DateTime.Today.AddDays(diasAtePrazo.Value)).ToString(Iso));
            up.Parameters.AddWithValue("$m", membro);
            up.Parameters.AddWithValue("$id", id.ToString());
            up.ExecuteNonQuery();

            for (var i = 0; i < check.Length; i++)
            {
                using var ci = con2.CreateCommand();
                ci.CommandText = """
                    INSERT INTO checklist_item (id, tarefa_id, texto, feito, ordem)
                    VALUES ($id, $t, $x, $f, $o);
                    """;
                ci.Parameters.AddWithValue("$id", Guid.NewGuid());
                ci.Parameters.AddWithValue("$t", id);
                ci.Parameters.AddWithValue("$x", check[i]);
                ci.Parameters.AddWithValue("$f", i == 0 ? 1 : 0);
                ci.Parameters.AddWithValue("$o", i);
                ci.ExecuteNonQuery();
            }
        }

        Nova("Levantamento do terreno", "Concluído", casa, Prioridade.Media, -12, []);
        Nova("Estudo preliminar — implantação", "Em andamento", casa, Prioridade.Alta, 5,
             ["Definir recuos", "Estudo de insolação", "Fluxos internos"]);
        Nova("Detalhamento das esquadrias", "A fazer", casa, Prioridade.Baixa, 21, []);
        Nova("Aprovação na prefeitura", "Em andamento", casa, Prioridade.Alta, -3,
             ["Montar prancha", "Protocolar"]);
        Nova("Medição da loja", "Concluído", loja, Prioridade.Media, -20, []);
        Nova("Layout comercial", "Em andamento", loja, Prioridade.Media, 9,
             ["Vitrine", "Balcão de atendimento", "Depósito", "Iluminação"]);
        Nova("Orçamento de marcenaria", "A fazer", loja, Prioridade.Alta, 14, []);
    }
}
