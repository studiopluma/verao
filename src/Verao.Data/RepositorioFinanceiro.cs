using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Verao.Core.Modelos;
using Microsoft.Data.Sqlite;

namespace Verao.Data;

/// <summary>
/// A base de cálculo da precificação: a Calculadora de Custo Fixo Inicial
/// (custos mensais, produtividade da equipe, pedágio, markup) e o catálogo
/// de Tipos de Projeto com o fator m²/hora que converte o Valor da Hora
/// Técnica em valor por metro quadrado.
///
/// Descrito em claude/verao-financeiro-precificacao-base.md. Fica separado
/// do resto do repositório pela mesma razão dos modelos: é um assunto
/// inteiro, com sensibilidade diferente do resto — os quatro passos da
/// calculadora só chegam ao espelho de quem administra, porque as políticas
/// do servidor filtram antes de a linha sair de lá.
/// </summary>
public sealed partial class Repositorio
{
    // ---------------------------------------------------------- tipo de projeto

    private const string ColunasTipoProjeto =
        "id, nome, fator_m2_hora, fator_sugerido, fator_sugerido_amostra, " +
        "fator_sugerido_calculado_em, ativo, criado_em, estrategia_precificacao, " +
        "preco_por_m2, area_direta, area_slider, multiplas_tipologias, " +
        "quantidade_tipologias, ambientes_json";

    public List<TipoProjeto> ListarTiposDeProjeto(bool incluirInativos = false)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = incluirInativos
            ? $"SELECT {ColunasTipoProjeto} FROM tipo_projeto ORDER BY nome;"
            : $"SELECT {ColunasTipoProjeto} FROM tipo_projeto WHERE ativo = 1 ORDER BY nome;";

        var lista = new List<TipoProjeto>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(LerTipoProjeto(r));
        return lista;
    }

    public TipoProjeto? ObterTipoDeProjeto(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = $"SELECT {ColunasTipoProjeto} FROM tipo_projeto WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());

        using var r = cmd.ExecuteReader();
        return r.Read() ? LerTipoProjeto(r) : null;
    }

    private static TipoProjeto LerTipoProjeto(SqliteDataReader r) => new()
    {
        Id = Guid.Parse(r.GetString(0)),
        Nome = r.GetString(1),
        FatorM2Hora = r.GetDouble(2),
        FatorSugerido = r.IsDBNull(3) ? null : r.GetDouble(3),
        FatorSugeridoAmostra = r.GetInt32(4),
        FatorSugeridoCalculadoEm = LerDataHoraOuNulo(r, 5),
        Ativo = r.GetInt32(6) == 1,
        CriadoEm = LerDataHora(r, 7),
        Estrategia = EstrategiaPrecificacaoTexto.DoBanco(r.GetString(8)),
        PrecoPorM2 = r.GetDouble(9),
        AreaDireta = r.GetDouble(10),
        AreaSlider = r.GetDouble(11),
        MultiplasTipologias = r.GetInt32(12) == 1,
        QuantidadeTipologias = r.GetInt32(13),
        Ambientes = LerAmbientes(r.GetString(14))
    };

    private static List<AmbientePrecificacao> LerAmbientes(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<AmbientePrecificacao>>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];   // JSON estragado não pode derrubar a lista inteira
        }
    }

    public Guid CriarTipoDeProjeto(string nome, double fatorInicial = 0)
    {
        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO tipo_projeto (id, nome, fator_m2_hora, ativo, criado_em)
            VALUES ($id, $nome, $fator, 1, $criado);
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$nome", nome);
        cmd.Parameters.AddWithValue("$fator", fatorInicial);
        cmd.Parameters.AddWithValue("$criado", DateTime.Now.ToString("o"));
        cmd.ExecuteNonQuery();
        return id;
    }

    /// <summary>
    /// Grava nome, situação, o fator vigente digitado à mão, e tudo que o
    /// formulário público usa (estratégia, preço por m², áreas, tipologias e
    /// o catálogo de ambientes). Uma troca feita por aqui não entra no
    /// histórico de <see cref="AplicarFatorSugerido"/>: aquele existe para
    /// responder "por que mudou", e uma digitação direta já é a resposta.
    /// </summary>
    public void SalvarTipoDeProjeto(TipoProjeto t)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            UPDATE tipo_projeto
               SET nome = $nome, fator_m2_hora = $fator, ativo = $ativo,
                   estrategia_precificacao = $estrategia, preco_por_m2 = $precoM2,
                   area_direta = $areaDireta, area_slider = $areaSlider,
                   multiplas_tipologias = $multiplas, quantidade_tipologias = $qtdTipologias,
                   ambientes_json = $ambientes
             WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$nome", t.Nome);
        cmd.Parameters.AddWithValue("$fator", t.FatorM2Hora);
        cmd.Parameters.AddWithValue("$ativo", t.Ativo ? 1 : 0);
        cmd.Parameters.AddWithValue("$estrategia", EstrategiaPrecificacaoTexto.ParaBanco(t.Estrategia));
        cmd.Parameters.AddWithValue("$precoM2", t.PrecoPorM2);
        cmd.Parameters.AddWithValue("$areaDireta", t.AreaDireta);
        cmd.Parameters.AddWithValue("$areaSlider", t.AreaSlider);
        cmd.Parameters.AddWithValue("$multiplas", t.MultiplasTipologias ? 1 : 0);
        cmd.Parameters.AddWithValue("$qtdTipologias", Math.Max(1, t.QuantidadeTipologias));
        cmd.Parameters.AddWithValue("$ambientes", JsonSerializer.Serialize(t.Ambientes));
        cmd.Parameters.AddWithValue("$id", t.Id.ToString());
        cmd.ExecuteNonQuery();
    }

    // ------------------------------------------------- formulário público

    private const string ChaveFormularioPrecificacao = "precificacao.formulario";

    /// <summary>Grava enums do formulário público (hoje só
    /// <see cref="ModoDominioPublicacao"/>) pelo nome ("PadraoEstudio"), não
    /// pelo número — o site público lê esse JSON direto no Supabase (função
    /// `formulario_publico_por_dominio`, ver servidor/18_briefing_publicacao.sql)
    /// comparando texto, e um número mudaria de significado se a ordem do
    /// enum um dia mudasse. Continua lendo números antigos sem quebrar —
    /// o conversor aceita os dois formatos na leitura.</summary>
    private static readonly JsonSerializerOptions OpcoesFormularioPrecificacao = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Lê a configuração do formulário público — título, descrição,
    /// campos do cliente, perguntas/blocos e tema. Nunca retorna nulo: sem
    /// nada gravado ainda, vem com os valores padrão de <see cref="FormularioPrecificacao"/>.</summary>
    public FormularioPrecificacao LerFormularioPrecificacao()
    {
        var json = LerConfig(ChaveFormularioPrecificacao, "");
        if (json.Length == 0) return new FormularioPrecificacao();

        try
        {
            return JsonSerializer.Deserialize<FormularioPrecificacao>(json, OpcoesFormularioPrecificacao)
                   ?? new FormularioPrecificacao();
        }
        catch (JsonException)
        {
            return new FormularioPrecificacao();   // JSON estragado não pode travar a tela
        }
    }

    public void SalvarFormularioPrecificacao(FormularioPrecificacao f) =>
        GravarConfig(ChaveFormularioPrecificacao, JsonSerializer.Serialize(f, OpcoesFormularioPrecificacao));

    public void ExcluirTipoDeProjeto(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "DELETE FROM tipo_projeto WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Recalcula a sugestão de fator para um tipo de projeto, a partir dos
    /// últimos <paramref name="amostra"/> projetos concluídos desse tipo com
    /// área e horas registradas. Não muda o fator vigente — só grava a
    /// sugestão para alguém decidir se aplica.
    ///
    /// Devolve null quando não há projeto concluído o bastante para sugerir
    /// nada; nesse caso a sugestão anterior (se houver) é mantida como está.
    /// </summary>
    public double? RecalcularSugestaoDeFator(Guid tipoProjetoId, int amostra = 5)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        // "Mais recente" aqui é aproximado pela entrega (ou, na falta dela,
        // por quando o projeto nasceu) — o projeto não guarda a data em que
        // passou a Concluído.
        cmd.CommandText = """
            SELECT id, area_construida
              FROM projeto
             WHERE tipo_projeto_id = $tipo
               AND situacao = $concluido
               AND area_construida IS NOT NULL
               AND area_construida > 0
             ORDER BY COALESCE(entrega, criado_em) DESC
             LIMIT $amostra;
            """;
        cmd.Parameters.AddWithValue("$tipo", tipoProjetoId.ToString());
        cmd.Parameters.AddWithValue("$concluido", (int)SituacaoProjeto.Concluido);
        cmd.Parameters.AddWithValue("$amostra", Math.Max(1, amostra));

        var pontos = new List<double>();
        using (var r = cmd.ExecuteReader())
        {
            while (r.Read())
            {
                var projetoId = Guid.Parse(r.GetString(0));
                var area = r.GetDouble(1);
                var horas = HorasTotaisDoProjeto(projetoId);
                if (horas > 0)
                    pontos.Add(area / horas);
            }
        }

        if (pontos.Count == 0)
            return null;

        var sugestao = pontos.Average();

        using var gravar = con.CreateCommand();
        gravar.CommandText = """
            UPDATE tipo_projeto
               SET fator_sugerido = $sugestao,
                   fator_sugerido_amostra = $amostra,
                   fator_sugerido_calculado_em = $agora
             WHERE id = $id;
            """;
        gravar.Parameters.AddWithValue("$sugestao", sugestao);
        gravar.Parameters.AddWithValue("$amostra", pontos.Count);
        gravar.Parameters.AddWithValue("$agora", DateTime.Now.ToString("o"));
        gravar.Parameters.AddWithValue("$id", tipoProjetoId.ToString());
        gravar.ExecuteNonQuery();

        return sugestao;
    }

    /// <summary>
    /// Faz o fator sugerido virar o fator vigente, e registra a troca no
    /// histórico. Nunca acontece sozinho — é sempre uma pessoa apertando um
    /// botão depois de ver os dois números lado a lado.
    /// </summary>
    public void AplicarFatorSugerido(Guid tipoProjetoId)
    {
        var tipo = ObterTipoDeProjeto(tipoProjetoId);
        if (tipo?.FatorSugerido is not { } novo)
            return;

        using var con = _banco.Abrir();
        using var tx = con.BeginTransaction();

        using (var cmd = con.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE tipo_projeto SET fator_m2_hora = $novo WHERE id = $id;";
            cmd.Parameters.AddWithValue("$novo", novo);
            cmd.Parameters.AddWithValue("$id", tipoProjetoId.ToString());
            cmd.ExecuteNonQuery();
        }

        using (var cmd = con.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO tipo_projeto_fator_historico
                    (id, tipo_projeto_id, fator_anterior, fator_novo, aplicado_em)
                VALUES ($id, $tipo, $anterior, $novo, $agora);
                """;
            cmd.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
            cmd.Parameters.AddWithValue("$tipo", tipoProjetoId.ToString());
            cmd.Parameters.AddWithValue("$anterior", tipo.FatorM2Hora);
            cmd.Parameters.AddWithValue("$novo", novo);
            cmd.Parameters.AddWithValue("$agora", DateTime.Now.ToString("o"));
            cmd.ExecuteNonQuery();
        }

        tx.Commit();
    }

    /// <summary>
    /// Soma as horas já fechadas (cronômetro parado) de todas as tarefas de
    /// um projeto. Cronômetros ainda correndo não entram — um projeto
    /// concluído não deveria ter nenhum, mas a conta não confia nisso.
    /// </summary>
    public double HorasTotaisDoProjeto(Guid projetoId)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT r.inicio, r.fim
              FROM registro_tempo r
              JOIN tarefa t ON t.id = r.tarefa_id
             WHERE t.projeto_id = $projeto AND r.fim IS NOT NULL;
            """;
        cmd.Parameters.AddWithValue("$projeto", projetoId.ToString());

        var total = TimeSpan.Zero;
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            if (DateTime.TryParse(r.GetString(0), out var inicio) &&
                DateTime.TryParse(r.GetString(1), out var fim) &&
                fim > inicio)
                total += fim - inicio;
        }
        return total.TotalHours;
    }

    // -------------------------------------------------- custo fixo (passo 1)

    public List<CustoFixoItem> ListarCustosFixos()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT id, descricao, valor_mensal, ordem FROM custo_fixo_item ORDER BY ordem, id;";

        var lista = new List<CustoFixoItem>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(new CustoFixoItem
            {
                Id = Guid.Parse(r.GetString(0)),
                Descricao = r.GetString(1),
                ValorMensal = r.GetDouble(2),
                Ordem = r.GetInt32(3)
            });
        return lista;
    }

    public Guid AdicionarCustoFixo(string descricao, double valorMensal = 0)
    {
        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO custo_fixo_item (id, descricao, valor_mensal, ordem)
            VALUES ($id, $desc, $valor,
                    COALESCE((SELECT MAX(ordem) + 1 FROM custo_fixo_item), 0));
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$desc", descricao);
        cmd.Parameters.AddWithValue("$valor", valorMensal);
        cmd.ExecuteNonQuery();
        return id;
    }

    public void SalvarCustoFixo(CustoFixoItem item)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE custo_fixo_item SET descricao = $desc, valor_mensal = $valor, ordem = $ordem WHERE id = $id;";
        cmd.Parameters.AddWithValue("$desc", item.Descricao);
        cmd.Parameters.AddWithValue("$valor", item.ValorMensal);
        cmd.Parameters.AddWithValue("$ordem", item.Ordem);
        cmd.Parameters.AddWithValue("$id", item.Id.ToString());
        cmd.ExecuteNonQuery();
    }

    public void ExcluirCustoFixo(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "DELETE FROM custo_fixo_item WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    // --------------------------------------------- equipe / produtividade (passo 2)

    public List<LinhaProdutividade> ListarProdutividade()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            SELECT id, membro_id, nome, jornada_horas_dia, dias_semana, produtividade_pct, ordem,
                   remuneracao_por_hora, valor_remuneracao,
                   valor_hora_remoto, valor_hora_presencial, multiplicador_hora_extra
              FROM linha_produtividade ORDER BY ordem, id;
            """;

        var lista = new List<LinhaProdutividade>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(new LinhaProdutividade
            {
                Id = Guid.Parse(r.GetString(0)),
                MembroId = r.IsDBNull(1) ? null : Guid.Parse(r.GetString(1)),
                Nome = r.GetString(2),
                JornadaHorasDia = r.GetDouble(3),
                DiasSemana = r.GetInt32(4),
                ProdutividadePct = r.GetDouble(5),
                Ordem = r.GetInt32(6),
                RemuneracaoPorHora = r.GetInt32(7) == 1,
                ValorRemuneracao = r.GetDouble(8),
                ValorHoraRemoto = r.GetDouble(9),
                ValorHoraPresencial = r.GetDouble(10),
                MultiplicadorHoraExtra = r.GetDouble(11)
            });
        return lista;
    }

    /// <summary>
    /// O id da linha de produtividade de uma pessoa da equipe é SEMPRE o mesmo
    /// para a mesma pessoa. Com id sorteado, dois computadores que abrem o Custo
    /// Fixo antes de o espelho trazer as linhas criam cada um o seu conjunto, e o
    /// servidor (que não tem regra de uma linha por pessoa) guarda os dois: a tela
    /// mostrava todo mundo em dobro e o custo mensal somava em dobro. Com id fixo,
    /// os dois sobem a MESMA linha e o upsert os une. Mesma ideia de
    /// <see cref="IdDoVoto"/>.
    /// </summary>
    public static Guid IdDaLinhaDoMembro(Guid membroId)
    {
        var bytes = System.Security.Cryptography.MD5.HashData(
            System.Text.Encoding.UTF8.GetBytes($"linha_produtividade:{membroId:N}"));
        return new Guid(bytes);
    }

    public Guid AdicionarLinhaProdutividade(string nome, Guid? membroId = null)
    {
        var id = membroId is { } m ? IdDaLinhaDoMembro(m) : Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO linha_produtividade (id, membro_id, nome, ordem)
            VALUES ($id, $membro, $nome,
                    COALESCE((SELECT MAX(ordem) + 1 FROM linha_produtividade), 0));
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$membro", (object?)membroId?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$nome", nome);
        cmd.ExecuteNonQuery();
        return id;
    }

    public void SalvarLinhaProdutividade(LinhaProdutividade l)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            UPDATE linha_produtividade
               SET membro_id = $membro, nome = $nome, jornada_horas_dia = $jornada,
                   dias_semana = $dias, produtividade_pct = $prod, ordem = $ordem,
                   remuneracao_por_hora = $porHora, valor_remuneracao = $valorRem,
                   valor_hora_remoto = $valorRemoto, valor_hora_presencial = $valorPresencial,
                   multiplicador_hora_extra = $multiplicador
             WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$membro", (object?)l.MembroId?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$nome", l.Nome);
        cmd.Parameters.AddWithValue("$jornada", l.JornadaHorasDia);
        cmd.Parameters.AddWithValue("$dias", l.DiasSemana);
        cmd.Parameters.AddWithValue("$prod", l.ProdutividadePct);
        cmd.Parameters.AddWithValue("$ordem", l.Ordem);
        cmd.Parameters.AddWithValue("$porHora", l.RemuneracaoPorHora ? 1 : 0);
        cmd.Parameters.AddWithValue("$valorRem", l.ValorRemuneracao);
        cmd.Parameters.AddWithValue("$valorRemoto", l.ValorHoraRemoto);
        cmd.Parameters.AddWithValue("$valorPresencial", l.ValorHoraPresencial);
        cmd.Parameters.AddWithValue("$multiplicador", l.MultiplicadorHoraExtra);
        cmd.Parameters.AddWithValue("$id", l.Id.ToString());
        cmd.ExecuteNonQuery();
    }

    public void ExcluirLinhaProdutividade(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "DELETE FROM linha_produtividade WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Alinha as linhas de produtividade com quem está ativo em
    /// <see cref="ListarMembros"/>: quem entra na equipe ganha uma linha
    /// aqui, com jornada padrão; quem sai (ou é desativado) perde a dela.
    /// A Equipe manda — esta tela só ajusta o ritmo de cada um. Uma linha
    /// solta, sem vínculo a um membro, não é mexida: continua sendo um
    /// jeito de lançar um custo de produtividade sem cadastro.
    /// </summary>
    public void SincronizarProdutividadeComEquipe()
    {
        var membros = ListarMembros().ToDictionary(m => m.Id);

        // Sem nenhum integrante, o espelho provavelmente ainda não trouxe a equipe do
        // servidor. Seguir daria "ninguém é membro de ninguém" e apagaria TODAS as linhas
        // ligadas a pessoas (e o apagar subiria para o servidor). Uma equipe de verdade
        // nunca está vazia, porque quem cria o escritório entra nela.
        if (membros.Count == 0) return;

        var linhas = ListarProdutividade();

        foreach (var linha in linhas)
        {
            if (linha.MembroId is not { } id) continue;

            if (!membros.TryGetValue(id, out var membro))
            {
                ExcluirLinhaProdutividade(linha.Id);
                continue;
            }

            if (linha.Nome != membro.Nome)
            {
                linha.Nome = membro.Nome;
                SalvarLinhaProdutividade(linha);
            }
        }

        var jaTem = linhas.Where(l => l.MembroId is not null)
            .Select(l => l.MembroId!.Value).ToHashSet();

        foreach (var m in membros.Values)
            if (!jaTem.Contains(m.Id))
                AdicionarLinhaProdutividade(m.Nome, m.Id);
    }

    // ---------------------------------------------------------- pedágio (passo 3)

    public List<PedagioItem> ListarPedagio()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT id, nome, horas, ordem FROM pedagio_item ORDER BY ordem, id;";

        var lista = new List<PedagioItem>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            lista.Add(new PedagioItem
            {
                Id = Guid.Parse(r.GetString(0)),
                Nome = r.GetString(1),
                Horas = r.GetDouble(2),
                Ordem = r.GetInt32(3)
            });
        return lista;
    }

    public Guid AdicionarPedagio(string nome, double horas = 0)
    {
        var id = Guid.NewGuid();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO pedagio_item (id, nome, horas, ordem)
            VALUES ($id, $nome, $horas,
                    COALESCE((SELECT MAX(ordem) + 1 FROM pedagio_item), 0));
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.Parameters.AddWithValue("$nome", nome);
        cmd.Parameters.AddWithValue("$horas", horas);
        cmd.ExecuteNonQuery();
        return id;
    }

    public void SalvarPedagio(PedagioItem item)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE pedagio_item SET nome = $nome, horas = $horas, ordem = $ordem WHERE id = $id;";
        cmd.Parameters.AddWithValue("$nome", item.Nome);
        cmd.Parameters.AddWithValue("$horas", item.Horas);
        cmd.Parameters.AddWithValue("$ordem", item.Ordem);
        cmd.Parameters.AddWithValue("$id", item.Id.ToString());
        cmd.ExecuteNonQuery();
    }

    public void ExcluirPedagio(Guid id)
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "DELETE FROM pedagio_item WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    // ------------------------------------------------------------ markup (passo 4)

    /// <summary>Markup que vale enquanto ninguém definiu outro.</summary>
    public const double MarkupPadrao = 2.0;

    /// <summary>
    /// Lê o markup. <b>Nunca grava.</b> Sem linha ainda, devolve o padrão (2.0) só na
    /// memória, com <see cref="Guid.Empty"/> como id; a linha de verdade nasce em
    /// <see cref="SalvarMarkup"/>, quando a pessoa escolhe um valor.
    ///
    /// Antes, ler criava a linha (com id sorteado) na primeira vez. Abrir a tela com o
    /// espelho ainda vazio criava uma segunda linha para o escritório, e o servidor, que
    /// só aceita uma (precificacao_config_unica), recusava: foi o que travou a Ana. A
    /// regra geral está no CLAUDE.md: desenhar a tela nunca grava.
    /// </summary>
    public PrecificacaoConfig ObterPrecificacaoConfig()
    {
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT id, markup FROM precificacao_config LIMIT 1;";
        using var r = cmd.ExecuteReader();
        return r.Read()
            ? new PrecificacaoConfig { Id = Guid.Parse(r.GetString(0)), Markup = r.GetDouble(1) }
            : new PrecificacaoConfig { Id = Guid.Empty, Markup = MarkupPadrao };
    }

    /// <summary>Grava o markup: atualiza a linha do escritório, ou cria a primeira.</summary>
    public void SalvarMarkup(double markup)
    {
        var config = ObterPrecificacaoConfig();
        using var con = _banco.Abrir();
        using var cmd = con.CreateCommand();
        if (config.Id == Guid.Empty)
        {
            cmd.CommandText = "INSERT INTO precificacao_config (id, markup) VALUES ($id, $markup);";
            cmd.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
        }
        else
        {
            cmd.CommandText = "UPDATE precificacao_config SET markup = $markup WHERE id = $id;";
            cmd.Parameters.AddWithValue("$id", config.Id.ToString());
        }
        cmd.Parameters.AddWithValue("$markup", markup);
        cmd.ExecuteNonQuery();
    }

    // ------------------------------------------------------------- o cálculo

    /// <summary>
    /// Os quatro passos da Calculadora de Custo Fixo Inicial, de ponta a
    /// ponta. Nunca lido de uma coluna gravada — sempre recalculado a partir
    /// dos itens, para nunca existir um Piso de Venda desatualizado.
    /// </summary>
    public ResultadoCustoFixo CalcularCustoFixo()
    {
        var linhasProdutividade = ListarProdutividade();

        // O que cada pessoa custa por mês — pró-labore fixo ou horas × valor
        // — entra na mesma soma dos custos fixos soltos do Passo 1.
        var custoTotalMensal = ListarCustosFixos().Sum(c => c.ValorMensal)
                                + linhasProdutividade.Sum(l => l.CustoMensal);
        var horasProdutivasMes = linhasProdutividade.Sum(l => l.HorasProdutivasMes);
        var vht = horasProdutivasMes > 0 ? custoTotalMensal / horasProdutivasMes : 0;
        var horasPedagio = ListarPedagio().Sum(p => p.Horas);
        var custoSeco = horasPedagio * vht;
        var markup = ObterPrecificacaoConfig().Markup;
        var pisoDeVenda = custoSeco * markup;

        return new ResultadoCustoFixo(
            custoTotalMensal, horasProdutivasMes, vht, horasPedagio, custoSeco, markup, pisoDeVenda);
    }

    // ------------------------------------------------- preço por m² (recálculo)

    private const string ChavePisoDeVendaVigente = "precificacao.piso_de_venda_vigente";

    /// <summary>
    /// O Piso de Venda calculado da última vez que alguém acionou
    /// "recalcular preços" — guardado à parte (não é uma tabela admin-only)
    /// porque a estimativa do Briefing (<see cref="EstimadorPrecoBriefing"/>)
    /// precisa dele para qualquer membro, não só para administradores. Zero
    /// enquanto ninguém recalculou ainda.
    /// </summary>
    public double PisoDeVendaVigente() =>
        double.TryParse(LerConfig(ChavePisoDeVendaVigente, "0"),
            NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    /// <summary>
    /// Recalcula, a partir da Calculadora de Custo Fixo Inicial, o preço por
    /// m² de todo o catálogo de tipos de projeto (ativos e inativos) e o
    /// Piso de Venda vigente, gravando os dois. É a única forma de
    /// <see cref="TipoProjeto.PrecoPorM2"/> mudar — deixou de ser um campo
    /// digitado à mão para nunca mais divergir de VHT × Markup ÷ Fator
    /// m²/hora. Ação de administrador: quem chama decide se pode.
    /// </summary>
    public ResultadoCustoFixo RecalcularPrecosDosTipos()
    {
        var resultado = CalcularCustoFixo();

        foreach (var tipo in ListarTiposDeProjeto(incluirInativos: true))
        {
            tipo.PrecoPorM2 = resultado.ValorPorM2(tipo) ?? 0;
            SalvarTipoDeProjeto(tipo);
        }

        GravarConfig(ChavePisoDeVendaVigente, resultado.PisoDeVenda.ToString(CultureInfo.InvariantCulture));

        return resultado;
    }
}
