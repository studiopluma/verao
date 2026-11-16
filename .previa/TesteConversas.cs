using Microsoft.Data.Sqlite;
using Verao.Core.Modelos;
using Verao.Data;
using Verao.Data.Servidor;

/// <summary>
/// Conversas (chat geral, comentário de projeto e de tarefa), do lado do aplicativo: as menções, escrever, editar,
/// apagar, "não lidas" e o marcador de leitura. Banco descartável em %TEMP% com o mesmo esquema do espelho. O SQL do
/// servidor é provado em servidor/teste_conversas.py; as telas, em TesteTelaConversa.
/// </summary>
public static class TesteConversas
{
    private static int _falhas;

    private static void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok    " : "FALHOU")}  {nome}{(detalhe.Length > 0 ? "  -> " + detalhe : "")}");
        if (!ok) _falhas++;
    }

    private static long Escalar(Banco banco, string sql)
    {
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    private static void Executar(Banco banco, string sql, params (string, object)[] ps)
    {
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (n, v) in ps) cmd.Parameters.AddWithValue(n, v);
        cmd.ExecuteNonQuery();
    }

    private static readonly Guid Ana = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    private static readonly Guid Caio = Guid.Parse("c0000000-0000-0000-0000-000000000002");
    private static readonly Guid AnaMaria = Guid.Parse("a0000000-0000-0000-0000-000000000003");
    private static readonly Guid Bia = Guid.Parse("b0000000-0000-0000-0000-000000000004");

    public static bool Rodar()
    {
        _falhas = 0;

        // ---------------------------------------------------------------- 1. as menções (regra pura)
        var equipe = new[]
        {
            new PessoaMencionavel(Ana, "Ana"),
            new PessoaMencionavel(Caio, "Caio Mendes"),
            new PessoaMencionavel(Bia, "Bia Souza"),
        };

        Confere("1a '@Caio' menciona o Caio pelo primeiro nome",
            Mencoes.Extrair("Oi @Caio, vê isso?", equipe).SequenceEqual([Caio]));
        Confere("1b o nome inteiro também vale", Mencoes.Extrair("@Bia Souza chegou", equipe).SequenceEqual([Bia]));
        Confere("1c maiúscula e minúscula tanto faz", Mencoes.Extrair("fala @caio", equipe).SequenceEqual([Caio]));
        Confere("1d duas pessoas, cada uma uma vez", Mencoes.Extrair("@Ana @Bia @Ana", equipe).SequenceEqual([Ana, Bia]));
        Confere("1e e-mail não é menção", Mencoes.Extrair("escreve para caio@x.com", equipe).Count == 0);
        Confere("1f '@Anabela' não menciona a Ana (não vale no meio de uma palavra)", Mencoes.Extrair("@Anabela", equipe).Count == 0);
        Confere("1g sem '@' não há menção", Mencoes.Extrair("Ana e Caio", equipe).Count == 0);
        Confere("1h pontuação depois do nome não atrapalha", Mencoes.Extrair("obrigada, @Ana!", equipe).SequenceEqual([Ana]));

        var duasAnas = new[]
        {
            new PessoaMencionavel(Ana, "Ana Lima"),
            new PessoaMencionavel(AnaMaria, "Ana Maria"),
            new PessoaMencionavel(Caio, "Caio"),
        };
        Confere("1i duas 'Ana': '@Ana' sozinho NÃO escolhe ninguém (adivinhar mencionaria a errada)",
            Mencoes.Extrair("@Ana vem aqui", duasAnas).Count == 0);
        Confere("1j mas o nome inteiro escolhe", Mencoes.Extrair("@Ana Maria vem aqui", duasAnas).SequenceEqual([AnaMaria]));
        Confere("1k e menciona só a Ana Maria, não também a Ana Lima", !Mencoes.Extrair("@Ana Maria", duasAnas).Contains(Ana));
        Confere("1l guardar e ler volta igual", Mencoes.Separar(Mencoes.Juntar([Ana, Caio])).SequenceEqual([Ana, Caio]));
        Confere("1m a chave da conversa é a mesma sempre",
            Conversa.DaTarefa(Ana).Chave == $"tarefa:{Ana:D}" && Conversa.Geral.Chave == "geral");

        // ---------------------------------------------------------------- 2. o banco local
        var pasta = Path.Combine(Path.GetTempPath(), $"verao-conversas-{Guid.NewGuid():N}");
        Directory.CreateDirectory(pasta);
        var banco = new Banco(Path.Combine(pasta, "espelho.db"));
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);
        var repo = new Repositorio(banco);

        Executar(banco, "INSERT INTO membro (id, usuario_id, nome, iniciais, cor) VALUES ($i, $u, 'Ana', 'AN', 2);", ("$i", Guid.NewGuid().ToString()), ("$u", Ana.ToString()));
        Executar(banco, "INSERT INTO membro (id, usuario_id, nome, iniciais, cor) VALUES ($i, $u, 'Caio Mendes', 'CM', 3);", ("$i", Guid.NewGuid().ToString()), ("$u", Caio.ToString()));
        var pessoas = repo.ListarPessoasMencionaveis();
        Confere("2a lista as pessoas que se pode mencionar", pessoas.Count == 2 && pessoas.Any(p => p.UsuarioId == Caio && p.Nome == "Caio Mendes"));

        var filas0 = Escalar(banco, "select count(*) from pendente where tabela = 'mensagem'");

        // ---------------------------------------------------------------- 3. escrever
        var m1 = repo.EnviarMensagem(Conversa.Geral, Ana, "  Bom dia, equipe  ");
        Confere("3a escrever devolve o id", m1 is not null);
        var lista = repo.ListarMensagens(Conversa.Geral);
        Confere("3b a mensagem aparece, sem os espaços das pontas, com o nome e a cor de quem escreveu",
            lista.Count == 1 && lista[0].Texto == "Bom dia, equipe" && lista[0].AutorNome == "Ana" && lista[0].AutorIniciais == "AN" && lista[0].AutorCor == 2);
        Confere("3c entrou na fila de envio (uma vez)", Escalar(banco, "select count(*) from pendente where tabela = 'mensagem'") == filas0 + 1);
        Confere("3d texto vazio não grava", repo.EnviarMensagem(Conversa.Geral, Ana, "   ") is null && repo.ListarMensagens(Conversa.Geral).Count == 1);
        Confere("3e passar de 4000 caracteres não grava", repo.EnviarMensagem(Conversa.Geral, Ana, new string('x', 4001)) is null);
        Confere("3f exatamente 4000 grava", repo.EnviarMensagem(Conversa.Geral, Ana, new string('x', 4000)) is not null);

        var projeto = repo.CriarProjeto("Casa Vila Nova");
        var coluna = repo.CriarColuna("A fazer");
        var tarefa = repo.CriarTarefa("Levantamento", coluna, projeto);
        repo.EnviarMensagem(Conversa.DoProjeto(projeto), Caio, "Cliente aprovou a planta");
        repo.EnviarMensagem(Conversa.DaTarefa(tarefa), Caio, "Medi tudo ontem");
        Confere("3g cada conversa mostra só as dela",
            repo.ListarMensagens(Conversa.DoProjeto(projeto)).Select(m => m.Texto).SequenceEqual(["Cliente aprovou a planta"])
            && repo.ListarMensagens(Conversa.DaTarefa(tarefa)).Select(m => m.Texto).SequenceEqual(["Medi tudo ontem"])
            && repo.ListarMensagens(Conversa.Geral).All(m => m.Texto != "Medi tudo ontem"));

        // ---------------------------------------------------------------- 4. editar e apagar: só a própria
        var texto0 = repo.ListarMensagens(Conversa.Geral)[0].Texto;
        Confere("4a o Caio não edita a mensagem da Ana", !repo.EditarMensagem(m1!.Value, Caio, "hackeado") && repo.ListarMensagens(Conversa.Geral)[0].Texto == texto0);
        Confere("4b a Ana edita a dela", repo.EditarMensagem(m1.Value, Ana, "Bom dia, pessoal"));
        var editada = repo.ListarMensagens(Conversa.Geral).First(m => m.Id == m1.Value);
        Confere("4c fica 'editada' e com o texto novo", editada.Editada && editada.Texto == "Bom dia, pessoal");
        Confere("4d editar com o mesmo texto não grava de novo (não conta como edição)", !repo.EditarMensagem(m1.Value, Ana, "Bom dia, pessoal"));
        Confere("4e editar para vazio não vale", !repo.EditarMensagem(m1.Value, Ana, "  "));
        Confere("4f o Caio não apaga a da Ana", !repo.ApagarMensagem(m1.Value, Caio));
        Confere("4g a Ana apaga a dela", repo.ApagarMensagem(m1.Value, Ana));
        var apagada = repo.ListarMensagens(Conversa.Geral).First(m => m.Id == m1.Value);
        Confere("4h apagada: a linha FICA, sem texto e sem menções", apagada.Apagada && apagada.Texto == "" && apagada.Mencoes.Count == 0 && !apagada.Editada);
        Confere("4i mensagem apagada não se edita nem se apaga de novo", !repo.EditarMensagem(m1.Value, Ana, "voltei") && !repo.ApagarMensagem(m1.Value, Ana));
        Confere("4j nunca houve DELETE local: toda gravação de mensagem na fila é 'gravar' (o servidor nem concede DELETE)",
            Escalar(banco, "select count(*) from pendente where tabela = 'mensagem'") > 0
            && Escalar(banco, "select count(*) from pendente where tabela = 'mensagem' and operacao <> 'gravar'") == 0);

        // ---------------------------------------------------------------- 5. não lidas
        var geral = Conversa.Geral;
        repo.EnviarMensagem(geral, Ana, "Alguém viu o contrato?", [Caio]);
        repo.EnviarMensagem(geral, Ana, "Reunião às 15h");
        var naoLidas = repo.ContarNaoLidas(Caio);
        Confere("5a o Caio vê as mensagens da Ana como não lidas (a apagada não conta)",
            naoLidas.GetValueOrDefault(geral.Chave).Total == 3, naoLidas.GetValueOrDefault(geral.Chave).ToString());
        Confere("5b e uma delas o menciona", naoLidas.GetValueOrDefault(geral.Chave).Mencoes == 1);
        Confere("5c mensagem escrita por mim não é 'não lida' para mim",
            repo.ContarNaoLidas(Ana).GetValueOrDefault(Conversa.DoProjeto(projeto).Chave).Total == 1
            && repo.ContarNaoLidas(Caio).GetValueOrDefault(Conversa.DoProjeto(projeto).Chave).Total == 0);

        var gravouAntes = Escalar(banco, "select count(*) from pendente where tabela = 'leitura_conversa'");
        Confere("5d marcar como lida grava o marcador", repo.MarcarConversaComoLida(geral, Caio));
        Confere("5e depois disso não há não lidas no chat", repo.ContarNaoLidas(Caio).GetValueOrDefault(geral.Chave).Total == 0);
        Confere("5f o marcador entrou na fila de envio", Escalar(banco, "select count(*) from pendente where tabela = 'leitura_conversa'") == gravouAntes + 1);
        Confere("5g marcar de novo, sem nada novo, NÃO grava (abrir a tela não escreve)", !repo.MarcarConversaComoLida(geral, Caio));
        Confere("5h o marcador tem sempre o mesmo id para a mesma pessoa e conversa",
            Repositorio.IdDaLeitura(Caio, geral.Chave) == Repositorio.IdDaLeitura(Caio, geral.Chave)
            && Repositorio.IdDaLeitura(Caio, geral.Chave) != Repositorio.IdDaLeitura(Ana, geral.Chave)
            && Escalar(banco, "select count(*) from leitura_conversa where usuario_id = '" + Caio + "'") == 1);

        repo.EnviarMensagem(geral, Ana, "Mais uma");
        Confere("5i uma mensagem nova depois do marcador volta a contar", repo.ContarNaoLidas(Caio).GetValueOrDefault(geral.Chave).Total == 1);
        Confere("5j o marcador da Ana é dela: o Caio ler não zera as da Ana",
            repo.ContarNaoLidas(Ana).GetValueOrDefault(Conversa.DoProjeto(projeto).Chave).Total == 1);

        // ---------------------------------------------------------------- 6. fusos: o mesmo instante escrito de dois jeitos
        Executar(banco, "DELETE FROM leitura_conversa;");
        var outra = Conversa.DoProjeto(projeto);
        // marcador às 12:00 UTC; uma mensagem às 09:00 de São Paulo (=12:00 UTC, o MESMO instante) e outra 1 s depois
        Executar(banco, "INSERT INTO leitura_conversa (id, usuario_id, conversa, lida_ate) VALUES ($i, $u, $c, '2026-11-16T12:00:00+00:00');",
            ("$i", Guid.NewGuid().ToString()), ("$u", Ana.ToString()), ("$c", outra.Chave));
        Executar(banco, "UPDATE mensagem SET criada_em = '2026-11-16T09:00:00-03:00' WHERE escopo = 'projeto';");
        Confere("6a mesmo instante em fusos diferentes: lida (como texto pareceria anterior ou posterior, e erraria)",
            repo.ContarNaoLidas(Ana).GetValueOrDefault(outra.Chave).Total == 0);
        Executar(banco, "UPDATE mensagem SET criada_em = '2026-11-16T09:00:01-03:00' WHERE escopo = 'projeto';");
        Confere("6b um segundo depois: não lida", repo.ContarNaoLidas(Ana).GetValueOrDefault(outra.Chave).Total == 1);

        Executar(banco, "UPDATE mensagem SET criada_em = '2026-11-16T15:00:00+00:00' WHERE texto = 'Alguém viu o contrato?';");
        Executar(banco, "UPDATE mensagem SET criada_em = '2026-11-16T10:00:00-03:00' WHERE texto = 'Reunião às 15h';");   // = 13:00 UTC, ANTES das 15:00 UTC
        var ordem = repo.ListarMensagens(geral).Where(m => m.Texto is "Alguém viu o contrato?" or "Reunião às 15h").Select(m => m.Texto).ToList();
        Confere("6c a ordem da conversa converte o fuso (13h UTC vem antes de 15h UTC, mesmo escrito '10:00-03:00' > '15:00+00:00' como texto)",
            ordem.SequenceEqual(["Reunião às 15h", "Alguém viu o contrato?"]), string.Join(" | ", ordem));

        // ---------------------------------------------------------------- 7. conversa de tarefa apagada não conta
        repo.EnviarMensagem(Conversa.DaTarefa(tarefa), Caio, "Outra do Caio");
        Confere("7a antes: a Ana vê 2 não lidas na tarefa", repo.ContarNaoLidas(Ana).GetValueOrDefault(Conversa.DaTarefa(tarefa).Chave).Total == 2);
        Executar(banco, "DELETE FROM tarefa WHERE id = $id;", ("$id", tarefa.ToString()));
        Confere("7b a tarefa apagada: as mensagens dela ficam até o servidor levar por cascata, mas NÃO contam",
            !repo.ContarNaoLidas(Ana).ContainsKey(Conversa.DaTarefa(tarefa).Chave));
        Confere("7c nem aparecem no chat geral", repo.ListarMensagens(geral).All(m => !m.Texto.StartsWith("Medi")));

        // ---------------------------------------------------------------- 8. os emojis (regras puras)
        var todos = Emojis.Todos.ToList();
        Confere("8a há emojis de verdade, em várias categorias", Emojis.Categorias.Count >= 6 && todos.Count is > 150 and < 400, $"{todos.Count} em {Emojis.Categorias.Count}");
        Confere("8b nenhum emoji se repete", todos.Select(e => e.Emoji).Distinct().Count() == todos.Count);
        Confere("8c todo emoji tem nome", todos.All(e => e.Nome.Length > 0 && e.Emoji.Length > 0));
        Confere("8d NÃO há bandeiras (o Windows não as desenha; sairia 'BR' em letras)",
            todos.All(e => !e.Emoji.EnumerateRunes().Any(r => r.Value is >= 0x1F1E6 and <= 0x1F1FF)));
        Confere("8e coração e sol saem coloridos: ganham o seletor de variação que faltava",
            Emojis.Normalizar("\u2764") == "\u2764\uFE0F" && Emojis.Normalizar("\u2600") == "\u2600\uFE0F");
        Confere("8f emoji que já é colorido, ou já tem o seletor, não muda",
            Emojis.Normalizar("😀") == "😀" && Emojis.Normalizar("\u2764\uFE0F") == "\u2764\uFE0F");
        Confere("8g o catálogo já está normalizado (nenhum símbolo sairia preto de texto)", todos.All(e => Emojis.Normalizar(e.Emoji) == e.Emoji));
        Confere("8h busca sem acento e com acento é a mesma", Emojis.Buscar("coracao").Select(e => e.Emoji).SequenceEqual(Emojis.Buscar("Coração").Select(e => e.Emoji)) && Emojis.Buscar("coracao").Count >= 7);
        Confere("8i 'obra' acha a obra primeiro (o nome vale mais que a palavra-chave)", Emojis.Buscar("obra").FirstOrDefault()?.Nome == "obra");
        Confere("8j duas palavras: 'coração verde' acha só o verde", Emojis.Buscar("coração verde").Select(e => e.Nome).SequenceEqual(["coração verde"]));
        Confere("8k 'prazo' acha o calendário e a ampulheta", Emojis.Buscar("prazo").Select(e => e.Nome).Intersect(["calendário", "ampulheta"]).Count() == 2);
        Confere("8l busca vazia ou sem resposta devolve nada", Emojis.Buscar("  ").Count == 0 && Emojis.Buscar("xyzxyz").Count == 0);
        var idEmoji = repo.EnviarMensagem(Conversa.Geral, Ana, "Obra liberada 🏗️✅ 👍🏽");
        Confere("8m emoji vai e volta do banco inteiro (a mensagem guarda o texto como escrito)",
            idEmoji is not null && repo.ListarMensagens(Conversa.Geral).First(m => m.Id == idEmoji).Texto == "Obra liberada 🏗️✅ 👍🏽");

        Console.WriteLine(_falhas == 0 ? "\nTODOS OS CASOS PASSARAM" : $"\n{_falhas} CASO(S) FALHARAM");
        return _falhas == 0;
    }
}
