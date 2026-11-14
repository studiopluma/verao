using Verao.App.Tutoriais;
using Verao.App.ViewModels;
using Verao.Data;
using Verao.Data.Servidor;

/// <summary>
/// Prova dos tutoriais (1.0, seção 10): aparece na primeira vez, some depois do "entendi", volta
/// quando a versão sobe, fica quieto na dúvida, e TODA tela do menu tem tutorial.
/// Servidor simulado em memória; nada de rede.
/// </summary>
public static class TesteTutoriais
{
    private static int _falhas;

    private static void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok    " : "FALHOU")}  {nome}{(detalhe.Length > 0 ? "  -> " + detalhe : "")}");
        if (!ok) _falhas++;
    }

    /// <summary>Servidor de mentira: guarda o que foi marcado e pode falhar de propósito.</summary>
    private sealed class Falso
    {
        public List<TutorialVisto> Vistos = [];
        public bool FalharAoListar, FalharAoMarcar;
        public List<(string Tela, int Versao)> Gravacoes = [];

        public ServicoTutorial Servico() => new(
            _ => FalharAoListar
                ? throw new InvalidOperationException("sem tabela")
                : Task.FromResult<IReadOnlyList<TutorialVisto>>([.. Vistos]),
            (tela, versao, _) =>
            {
                if (FalharAoMarcar) throw new InvalidOperationException("sem rede");
                Gravacoes.Add((tela, versao));
                Vistos.RemoveAll(v => v.Tela == tela);
                Vistos.Add(new TutorialVisto(tela, versao));
                return Task.CompletedTask;
            });
    }

    private static Tutorial Um(string chave, int versao) => new(chave, versao, "T", "R", ["p"]);

    public static async Task<bool> RodarAsync()
    {
        _falhas = 0;

        // ------------------------------------------------------------ o serviço
        {
            var f = new Falso();
            var s = f.Servico();
            var t = Um("projetos", 1);
            Confere("1  antes de carregar, nada aparece sozinho", !s.DeveMostrar(t));
            await s.CarregarAsync();
            Confere("2  primeira vez: aparece", s.DeveMostrar(t));
            await s.MarcarVistoAsync(t);
            Confere("3  depois do 'entendi': não aparece", !s.DeveMostrar(t));
            Confere("3b e o servidor foi avisado, com a versão", f.Gravacoes is [("projetos", 1)]);

            var s2 = f.Servico();   // outro computador, mesma pessoa
            await s2.CarregarAsync();
            Confere("4  em outro computador também não aparece (vem do servidor)", !s2.DeveMostrar(t));
            Confere("5  versão nova do tutorial: aparece de novo", s2.DeveMostrar(Um("projetos", 2)));
            await s2.MarcarVistoAsync(Um("projetos", 2));
            Confere("5b e some de novo ao marcar a nova versão", !s2.DeveMostrar(Um("projetos", 2)));
            await s2.MarcarVistoAsync(Um("projetos", 1));
            Confere("5c marcar a versão 1 depois não 'desvê' a 2", !s2.DeveMostrar(Um("projetos", 2)));
        }
        {
            var f = new Falso();
            var s = f.Servico();
            await s.CarregarAsync();
            var t = Um("tempo", 1);
            s.Adiar(t);
            Confere("6  'agora não' esconde nesta execução", !s.DeveMostrar(t));
            Confere("6b e NÃO grava nada no servidor", f.Gravacoes.Count == 0);
            var outra = f.Servico();
            await outra.CarregarAsync();
            Confere("6c ao reabrir o aplicativo, volta", outra.DeveMostrar(t));
        }
        {
            var f = new Falso { FalharAoListar = true };
            var s = f.Servico();
            await s.CarregarAsync();
            Confere("7  não deu para saber o que viu (servidor/rede): FICA QUIETO",
                    !s.DeveMostrar(Um("x", 1)) && !s.Carregado);
            await s.MarcarVistoAsync(Um("x", 1));   // não pode estourar
            Confere("7b marcar sem saber o que o servidor tem não faz o resto aparecer", !s.DeveMostrar(Um("y", 1)));
        }
        {
            var f = new Falso { FalharAoMarcar = true };
            var s = f.Servico();
            await s.CarregarAsync();
            var t = Um("a", 1);
            await s.MarcarVistoAsync(t);   // o servidor não responde: não pode estourar
            Confere("8  servidor fora ao marcar: não estoura e some nesta execução", !s.DeveMostrar(t));
        }

        // ------------------------------------------------------------ o catálogo
        Confere("9  toda chave é única", Catalogo.Todos.Select(t => t.Chave).Distinct().Count() == Catalogo.Todos.Count());
        Confere("9b nenhum tutorial vazio", Catalogo.Todos.All(t => t.Titulo.Length > 0 && t.Resumo.Length > 0 && t.Passos.Count > 0));
        Confere("9c versões válidas (>= 1, como o servidor exige)", Catalogo.Todos.All(t => t.Versao >= 1));

        // --------------------------------------------- integração com a tela principal
        var banco = new Banco(Path.Combine(Path.GetTempPath(), $"gea-previa-{Guid.NewGuid():N}.db"));
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);
        var repo = new Repositorio(banco);

        {
            var f = new Falso();
            var m = new MainViewModel(repo);
            await m.UsarServicoDeTutorialAsync(f.Servico());

            var folhas = m.Sections.Where(s => !s.EhCabecalho).ToList();
            var semTutorial = folhas.Where(s => Catalogo.Da(s.Title) is null).Select(s => s.Title).ToList();
            Confere("10 TODA tela do menu tem tutorial", semTutorial.Count == 0, string.Join(", ", semTutorial));

            m.SelectedSection = m.Sections.First(s => s.Title == "Projetos");
            Confere("11 abrir a tela pela primeira vez abre o cartão", m.TutorialAberto && m.TutorialDaTela?.Chave == "projetos");

            m.SelectedSection = m.Sections.First(s => s.Title == "Tempo");
            Confere("12 trocar de tela mostra o cartão da nova (e não o da anterior)",
                    m.TutorialAberto && m.TutorialDaTela?.Chave == "tempo");

            await m.EntendiTutorialCommand.ExecuteAsync(null);
            Confere("13 'entendi' fecha", !m.TutorialAberto);
            m.SelectedSection = m.Sections.First(s => s.Title == "Projetos");
            m.SelectedSection = m.Sections.First(s => s.Title == "Tempo");
            Confere("13b voltar à tela vista não reabre", !m.TutorialAberto);
            Confere("13c mas o '?' continua disponível", m.TemTutorialNaTela);

            m.AbrirTutorialCommand.Execute(null);
            Confere("14 o '?' reabre quando a pessoa pede", m.TutorialAberto);
            m.AgoraNaoTutorialCommand.Execute(null);
            Confere("14b 'agora não' fecha", !m.TutorialAberto);

            m.SelectedSection = m.Sections.First(s => s.Title == "Contatos");
            Confere("15 tela nunca vista abre o seu cartão", m.TutorialAberto);
            m.AgoraNaoTutorialCommand.Execute(null);
            m.SelectedSection = m.Sections.First(s => s.Title == "Projetos");
            m.SelectedSection = m.Sections.First(s => s.Title == "Contatos");
            Confere("15b 'agora não' não reabre na mesma execução", !m.TutorialAberto);
        }

        {
            var f = new Falso { FalharAoListar = true };
            var m = new MainViewModel(repo);
            await m.UsarServicoDeTutorialAsync(f.Servico());
            m.SelectedSection = m.Sections.First(s => s.Title == "Projetos");
            Confere("16 sem saber o que viu, a tela abre limpa (sem cartão)", !m.TutorialAberto);
            Confere("16b mas o '?' funciona", m.TemTutorialNaTela);
        }

        Console.WriteLine(_falhas == 0 ? "TODOS OS CASOS PASSARAM" : $"{_falhas} CASO(S) FALHARAM");
        return _falhas == 0;
    }
}
