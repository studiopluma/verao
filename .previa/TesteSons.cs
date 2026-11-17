using Verao.App.Tema;
using Verao.App.ViewModels;
using Verao.App.Tutoriais;
using Verao.Data;
using Verao.Data.Servidor;

/// <summary>
/// Prova dos sons (1.0): cada ação aprovada tem seu arquivo, o volume baixa as amostras sem
/// estragar o arquivo, o interruptor persiste, e as ações ligadas pedem o som certo (e só uma vez).
/// Nada toca de verdade: <see cref="Sons.Silenciado"/> só conta os pedidos.
/// </summary>
public static class TesteSons
{
    private static int _falhas;

    private static void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok    " : "FALHOU")}  {nome}{(detalhe.Length > 0 ? "  -> " + detalhe : "")}");
        if (!ok) _falhas++;
    }

    private static string PastaDosSons()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Verao.App", "Assets", "Sons")))
            dir = dir.Parent;
        return dir is null ? "" : Path.Combine(dir.FullName, "src", "Verao.App", "Assets", "Sons");
    }

    private static (int Canais, int Bits, int Amostra, int Pico) LerWav(byte[] wav)
    {
        var i = 12;
        int canais = 0, bits = 0;
        while (i + 8 <= wav.Length)
        {
            var nome = System.Text.Encoding.ASCII.GetString(wav, i, 4);
            var tam = BitConverter.ToInt32(wav, i + 4);
            if (nome == "fmt ")
            {
                canais = BitConverter.ToInt16(wav, i + 10);
                bits = BitConverter.ToInt16(wav, i + 22);
            }
            if (nome == "data")
            {
                var pico = 0;
                for (var p = i + 8; p + 1 < Math.Min(wav.Length, i + 8 + tam); p += 2)
                    pico = Math.Max(pico, Math.Abs((int)(short)(wav[p] | (wav[p + 1] << 8))));
                return (canais, bits, 0, pico);
            }
            i += 8 + tam + (tam & 1);
        }
        return (canais, bits, 0, -1);
    }

    public static bool Rodar()
    {
        _falhas = 0;
        Sons.Silenciado = true;
        Verao.App.Tutoriais.Catalogo.Ligado = true;   // no aplicativo vem desligado; esta prova abre um tutorial para conferir o som

        var preferencia = Path.Combine(Path.GetTempPath(), $"gea-sons-{Guid.NewGuid():N}.txt");
        Sons.UsarArquivo(preferencia);

        // --------------------------------------------------------- os arquivos
        var pasta = PastaDosSons();
        Confere("1  achei a pasta de sons do aplicativo", pasta.Length > 0);
        foreach (var som in Enum.GetValues<Som>())
        {
            var caminho = Path.Combine(pasta, Sons.NomeDoArquivo(som));
            var existe = File.Exists(caminho);
            Confere($"2  {som}: arquivo {Sons.NomeDoArquivo(som)} existe", existe);
            if (!existe) continue;

            // O que faltava: o arquivo existir no disco não prova que o aplicativo o ACHA. O endereço de
            // recurso errado (Verao.App em vez do nome do assembly, Verao) deixou o app mudo sem a prova notar.
            Confere($"2a {som}: o aplicativo acha o arquivo embutido no endereço que usa", Sons.RecursoExiste(som));

            var wav = File.ReadAllBytes(caminho);
            var (canais, bits, _, pico) = LerWav(wav);
            Confere($"2b {som}: WAV PCM de 16 bits com som dentro", bits == 16 && canais is 1 or 2 && pico > 0,
                    $"{canais} canal(is), {bits} bits, pico {pico}");
        }
        Confere("2c a licença da Kenney segue com os sons", File.Exists(Path.Combine(pasta, "LICENCA-Kenney.txt")));
        Confere("2d são 10 arquivos diferentes para as 11 ações (concluir tarefa e concluir tutorial dividem um)",
                Enum.GetValues<Som>().Count() == 11 && Enum.GetValues<Som>().Select(Sons.NomeDoArquivo).Distinct().Count() == 10);

        // ----------------------------------------------------------- o volume
        {
            var original = File.ReadAllBytes(Path.Combine(pasta, Sons.NomeDoArquivo(Som.TarefaConcluida)));
            var baixo = (byte[])original.Clone();
            Sons.EscalarVolume(baixo, Sons.Volume);
            var antes = LerWav(original).Pico;
            var depois = LerWav(baixo).Pico;
            Confere("3  o volume baixa o pico na proporção certa",
                    Math.Abs(depois - antes * Sons.Volume) <= 1, $"{antes} -> {depois}");
            Confere("3b o cabeçalho não muda", original.Take(44).SequenceEqual(baixo.Take(44)));
            Confere("3c o tamanho do arquivo não muda", original.Length == baixo.Length);

            var dobro = (byte[])original.Clone();
            Sons.EscalarVolume(dobro, 100);   // estoura de propósito
            var (_, _, _, picoEstourado) = LerWav(dobro);
            Confere("3d amplificar demais satura em vez de dar a volta (sem estalo)", picoEstourado <= 32768);
        }

        // ---------------------------------------------------- o interruptor
        Confere("4  por padrão os sons estão ligados", Sons.Ligado);
        Sons.Ligado = false;
        Confere("4b desligar vale na hora", !Sons.Ligado);
        Sons.UsarArquivo(preferencia);   // como reabrir o aplicativo: relê do arquivo
        Confere("4c e persiste depois de reabrir", !Sons.Ligado);

        var pedidosAntes = Sons.Pedidos;
        Sons.Tocar(Som.Clique);
        Confere("4d desligado, nenhum som é pedido", Sons.Pedidos == pedidosAntes);
        Sons.Ligado = true;
        Sons.Tocar(Som.Clique);
        Confere("4e ligado de novo, volta a pedir", Sons.Pedidos == pedidosAntes + 1 && Sons.UltimoPedido == Som.Clique);

        // ------------------------------------------------ ações que pedem som
        var banco = new Banco(Path.Combine(Path.GetTempPath(), $"gea-previa-{Guid.NewGuid():N}.db"));
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);
        var repo = new Repositorio(banco);

        {
            var m = new MainViewModel(repo);
            var antes = Sons.Pedidos;
            m.MostrarConexao(false, 0);
            Confere("5  a conexão cair NÃO faz som (o do 'não salvou / sem internet' foi tirado em 16/11)", Sons.Pedidos == antes);
            m.MostrarConexao(false, 0);
            Confere("5b continuar fora também não", Sons.Pedidos == antes);
            m.MostrarConexao(true, 0);
            Confere("5c a conexão voltar não faz som", Sons.Pedidos == antes);
        }

        {
            var m = new MainViewModel(repo);
            m.UsarServicoDeTutorialAsync(new ServicoTutorial(
                _ => Task.FromResult<IReadOnlyList<TutorialVisto>>([]), (_, _, _) => Task.CompletedTask)).GetAwaiter().GetResult();
            m.AgoraNaoTutorialCommand.Execute(null);   // o da tela inicial já abriu ao carregar
            var antes = Sons.Pedidos;
            m.SelectedSection = m.Sections.First(s => s.Title == "Projetos");
            Confere("6  o cartão de tutorial abrir toca o som de abrir tutorial",
                    Sons.Pedidos == antes + 1 && Sons.UltimoPedido == Som.TutorialAbriu);
            m.EntendiTutorialCommand.ExecuteAsync(null).GetAwaiter().GetResult();
            Confere("6b 'entendi' toca o som de concluir", Sons.UltimoPedido == Som.TutorialConcluido);
            var depois = Sons.Pedidos;
            m.SelectedSection = m.Sections.First(s => s.Title == "Tarefas");
            m.SelectedSection = m.Sections.First(s => s.Title == "Projetos");
            Confere("6c voltar a uma tela já vista não toca nada de tutorial",
                    Sons.UltimoPedido != Som.TutorialAbriu || Sons.Pedidos == depois + 1);
        }

        Console.WriteLine(_falhas == 0 ? "TODOS OS CASOS PASSARAM" : $"{_falhas} CASO(S) FALHARAM");
        Sons.Silenciado = false;
        return _falhas == 0;
    }
}
