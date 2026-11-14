using System.Collections;
using System.Reflection;
using Avalonia.Controls;
using Verao.App.Tema;
using Verao.Data;
using Verao.Data.Servidor;

/// <summary>
/// Prova da revoada: a ave é a PESSOA, e a tarefa é só o texto ao apontar o mouse.
/// Antes, quem trocava de tarefa ganhava uma segunda ave (a identidade era "nome · tarefa")
/// e a antiga só saía ao chegar na borda da tela.
///
/// Usa o controle de verdade, numa janela de verdade (sem tela física), e dá os passos do
/// relógio de desenho na mão. Os campos privados são lidos por reflexão: a revoada não tem
/// outra porta, e abrir uma só para o teste seria mudar o produto por causa dele.
/// </summary>
public static class TesteAndorinhas
{
    private static int _falhas;

    private static void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok    " : "FALHOU")}  {nome}{(detalhe.Length > 0 ? "  -> " + detalhe : "")}");
        if (!ok) _falhas++;
    }

    private static readonly MethodInfo Passo =
        typeof(Ceu).GetMethod("Passo", BindingFlags.NonPublic | BindingFlags.Instance)!;
    private static readonly FieldInfo Bando =
        typeof(Ceu).GetField("_bando", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static IList Aves(Ceu c) => (IList)Bando.GetValue(c)!;
    private static string Rotulo(object ave) => (string)ave.GetType().GetField("Rotulo")!.GetValue(ave)!;
    private static string Chave(object ave) => (string)ave.GetType().GetField("Chave")!.GetValue(ave)!;

    private static void Dar(Ceu c, int passos = 3)
    {
        for (var i = 0; i < passos; i++) Passo.Invoke(c, null);
    }

    /// <summary>Faz a ave sair pela borda no próximo passo.</summary>
    private static void MandarParaFora(object ave)
    {
        var t = ave.GetType();
        t.GetField("X")!.SetValue(ave, 100000.0);
        t.GetField("Direcao")!.SetValue(ave, 1);
    }

    public static bool Rodar()
    {
        _falhas = 0;

        var ceu = new Ceu { Faixa = 42 };
        var janela = new Window { Width = 800, Height = 200, Content = ceu };
        janela.Show();

        // 1. Uma pessoa trabalhando: uma ave.
        ceu.Pessoas = [new PessoaNoCeu("ana", "Ana · Render do loft")];
        Dar(ceu);
        Confere("1  uma pessoa trabalhando: uma ave", Aves(ceu).Count == 1);
        var primeira = Aves(ceu)[0]!;
        Confere("1b o texto ao apontar tem a tarefa", Rotulo(primeira) == "Ana · Render do loft");

        // 2. Trocou de tarefa: a MESMA ave, outro texto.
        ceu.Pessoas = [new PessoaNoCeu("ana", "Ana · Planta da cobertura")];
        Dar(ceu);
        Confere("2  trocou de tarefa: continua UMA ave", Aves(ceu).Count == 1, $"aves={Aves(ceu).Count}");
        Confere("2b é a mesma ave (não nasceu outra)", ReferenceEquals(primeira, Aves(ceu)[0]));
        Confere("2c o texto ao apontar já é o da tarefa nova", Rotulo(Aves(ceu)[0]!) == "Ana · Planta da cobertura");

        // 3. Troca em que o céu recebe a pessoa duas vezes (cronômetro velho ainda aberto): uma ave.
        ceu.Pessoas = [new PessoaNoCeu("ana", "Ana · Antiga"), new PessoaNoCeu("ana", "Ana · Nova")];
        Dar(ceu);
        Confere("3  a mesma pessoa duas vezes na lista: uma ave só", Aves(ceu).Count == 1);

        // 4. Duas pessoas com o mesmo nome, ids diferentes: duas aves.
        ceu.Pessoas = [new PessoaNoCeu("ana", "Ana · A"), new PessoaNoCeu("outra-ana", "Ana · B")];
        Dar(ceu);
        Confere("4  homônimas com ids diferentes: duas aves", Aves(ceu).Count == 2);

        // 5. Uma delas para de trabalhar: a ave dela fica até chegar na borda.
        ceu.Pessoas = [new PessoaNoCeu("ana", "Ana · A")];
        Dar(ceu);
        Confere("5  quem parou NÃO some no meio da tela", Aves(ceu).Count == 2);
        var saindo = Aves(ceu).Cast<object>().First(a => Chave(a) == "outra-ana");
        MandarParaFora(saindo);
        Dar(ceu, 1);
        Confere("5b ao chegar na borda, a ave de quem parou é removida",
                Aves(ceu).Count == 1 && Chave(Aves(ceu)[0]!) == "ana");

        // 6. Quem continua trabalhando renasce do outro lado, com o texto de agora.
        var viva = Aves(ceu)[0]!;
        ceu.Pessoas = [new PessoaNoCeu("ana", "Ana · Texto de agora")];
        MandarParaFora(viva);
        Dar(ceu, 1);
        Confere("6  na borda, quem continua renasce (uma só)", Aves(ceu).Count == 1);
        Confere("6b e renasce com o texto atual", Rotulo(Aves(ceu)[0]!) == "Ana · Texto de agora");

        // 7. O banco entrega o id da pessoa (é por ele que a ave se reconhece).
        var arquivo = Path.Combine(Path.GetTempPath(), $"gea-previa-{Guid.NewGuid():N}.db");
        var banco = new Banco(arquivo);
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);
        var repo = new Repositorio(banco);
        var tarefa = Guid.NewGuid();   // o espelho não cobra a tarefa existir para abrir o cronômetro
        var usuario = Guid.NewGuid();
        repo.IniciarTempo(tarefa, usuario);
        var trabalhando = repo.ListarTrabalhando();
        Confere("7  ListarTrabalhando devolve o id da pessoa",
                trabalhando.Count == 1 && trabalhando[0].UsuarioId.Equals(usuario.ToString(), StringComparison.OrdinalIgnoreCase),
                trabalhando.Count == 1 ? trabalhando[0].UsuarioId : $"{trabalhando.Count} linhas");

        janela.Close();
        Console.WriteLine(_falhas == 0 ? "TODOS OS CASOS PASSARAM" : $"{_falhas} CASO(S) FALHARAM");
        return _falhas == 0;
    }
}
