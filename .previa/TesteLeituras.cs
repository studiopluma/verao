using Microsoft.Data.Sqlite;
using Verao.Data;
using Verao.Data.Servidor;

/// <summary>
/// Prova de "ler não grava" e "abrir a tela não apaga o que não devia" (1.0, Pacote B item 6).
/// Usa um banco descartável em %TEMP% com o esquema do espelho de verdade e conta a fila de envio
/// (tabela <c>pendente</c>): o que entra nela é o que subiria ao servidor.
/// </summary>
public static class TesteLeituras
{
    private static int _falhas;

    private static void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok    " : "FALHOU")}  {nome}{(detalhe.Length > 0 ? "  -> " + detalhe : "")}");
        if (!ok) _falhas++;
    }

    private static long Contar(Banco banco, string sql)
    {
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    private static void Exec(Banco banco, string sql)
    {
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static (Banco, Repositorio) Novo()
    {
        var banco = new Banco(Path.Combine(Path.GetTempPath(), $"gea-previa-{Guid.NewGuid():N}.db"));
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);
        return (banco, new Repositorio(banco));
    }

    public static bool Rodar()
    {
        _falhas = 0;

        // ---------------------------------------------------------------- markup
        {
            var (banco, repo) = Novo();
            var c = repo.ObterPrecificacaoConfig();
            Confere("1  sem linha, ler devolve o padrão 2.0", c.Markup == Repositorio.MarkupPadrao && c.Id == Guid.Empty);
            repo.ObterPrecificacaoConfig();
            repo.CalcularCustoFixo();   // também lê o markup
            Confere("1b ler (e calcular) NÃO criou linha no espelho", Contar(banco, "select count(*) from precificacao_config") == 0);
            Confere("1c ler NÃO pôs nada na fila de envio", Contar(banco, "select count(*) from pendente") == 0);

            repo.SalvarMarkup(2.5);
            Confere("2  salvar cria a linha", Contar(banco, "select count(*) from precificacao_config") == 1);
            Confere("2b e ela sobe (uma pendência)", Contar(banco, "select count(*) from pendente where tabela='precificacao_config'") == 1);
            Confere("2c o markup lido agora é o salvo", repo.ObterPrecificacaoConfig().Markup == 2.5);

            repo.SalvarMarkup(3.0);
            Confere("3  salvar de novo ATUALIZA, não cria outra", Contar(banco, "select count(*) from precificacao_config") == 1
                    && repo.ObterPrecificacaoConfig().Markup == 3.0);
        }

        // Linha antiga com id sorteado (de antes desta versão) continua sendo a usada.
        {
            var (banco, repo) = Novo();
            var antigo = Guid.NewGuid();
            Exec(banco, $"insert into precificacao_config (id, markup) values ('{antigo}', 1.7)");
            Exec(banco, "delete from pendente");
            Confere("4  linha existente é lida como está", repo.ObterPrecificacaoConfig().Id == antigo
                    && repo.ObterPrecificacaoConfig().Markup == 1.7);
            repo.SalvarMarkup(1.9);
            Confere("4b salvar mexe na MESMA linha", Contar(banco, "select count(*) from precificacao_config") == 1
                    && repo.ObterPrecificacaoConfig().Id == antigo);
        }

        // ------------------------------------------------- produtividade x equipe
        {
            var (banco, repo) = Novo();
            var membro = repo.CriarMembro("Duda", "D");
            repo.SincronizarProdutividadeComEquipe();
            Confere("5  membro ganha a linha de produtividade", Contar(banco, "select count(*) from linha_produtividade") == 1);
            var idLinha = Repositorio.IdDaLinhaDoMembro(membro);
            Confere("5b com o id fixo da pessoa", Contar(banco, $"select count(*) from linha_produtividade where id = '{idLinha}'") == 1);

            // Espelho sem equipe (ainda não baixou): NÃO pode apagar as linhas.
            Exec(banco, "delete from membro");
            Exec(banco, "delete from pendente");
            repo.SincronizarProdutividadeComEquipe();
            Confere("6  equipe vazia (espelho não baixou): nenhuma linha apagada",
                    Contar(banco, "select count(*) from linha_produtividade") == 1);
            Confere("6b e nada de apagar subindo ao servidor", Contar(banco, "select count(*) from pendente where operacao = 'apagar'") == 0);
        }

        // ----------------------------------------------------------------- leads
        {
            var (banco, repo) = Novo();
            var resposta = Guid.NewGuid().ToString();
            Exec(banco, $"insert into briefing_resposta (id, nome) values ('{resposta}', 'Cliente')");
            Exec(banco, "delete from pendente");
            repo.SincronizarLeadsComBriefing();
            var esperado = Repositorio.IdDoLeadDaResposta(resposta);
            Confere("7  resposta sem lead ganha um lead", Contar(banco, "select count(*) from lead_crm") == 1);
            Confere("7b com o id fixo da resposta", Contar(banco, $"select count(*) from lead_crm where id = '{esperado}'") == 1);
            Confere("7c o mesmo id em maiúsculas dá o mesmo lead",
                    Repositorio.IdDoLeadDaResposta(resposta.ToUpperInvariant()) == esperado);
            repo.SincronizarLeadsComBriefing();
            Confere("7d chamar de novo não duplica", Contar(banco, "select count(*) from lead_crm") == 1);
        }

        Console.WriteLine(_falhas == 0 ? "TODOS OS CASOS PASSARAM" : $"{_falhas} CASO(S) FALHARAM");
        return _falhas == 0;
    }
}
