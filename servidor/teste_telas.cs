using Verao.App.ViewModels;
using Verao.Data;
using Verao.Data.Servidor;

var falhas = new List<string>();
void Ok(string caso, bool cond, object? det = null)
{
    Console.WriteLine($"  {(cond ? "ok   " : "FALHA")} {caso}{(det is null ? "" : "  -> " + det)}");
    if (!cond) falhas.Add(caso);
}

var pasta = Path.Combine(Path.GetTempPath(), "gea-telas-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(pasta);
var marca = Guid.NewGuid().ToString("N")[..8];
string Email(string q) => $"teste.gea.{marca}.{q}@exemplo-teste.com";
const string senha = "SenhaDeTeste123!";

var sA = new Sessao(guarda: new GuardaSessao(Path.Combine(pasta, "a.dat")));
await sA.CadastrarAsync(Email("a"), senha);
await sA.CriarEscritorioAsync("Escritório de Exemplo (teste)", "Mayckon");

var codigo = await sA.CriarConviteAsync(Email("b"));
var sB = new Sessao(guarda: new GuardaSessao(Path.Combine(pasta, "b.dat")));
await sB.CadastrarAsync(Email("b"), senha);
await sB.AceitarConviteAsync(codigo, "Beatriz");

(Repositorio, Espelho) Maquina(string nome, Sessao s)
{
    var b = new Banco(Path.Combine(pasta, nome + ".db"));
    using (var c = b.Abrir()) EsquemaEspelho.Criar(c);
    return (new Repositorio(b), new Espelho(b, s));
}

var (repoA, espA) = Maquina("a", sA);
var (repoB, espB) = Maquina("b", sB);
await espA.BaixarTudoAsync();
await espB.BaixarTudoAsync();

// A máquina do Mayckon, com todas as telas montadas como no aplicativo.
var m = new MainViewModel(repoA, sA);
var projetos  = (ProjetosViewModel)m.Sections.First(s => s.Title == "Projetos").Conteudo!;
var equipe    = (EquipeViewModel)m.Sections.First(s => s.Title == "Equipe").Conteudo!;
var tarefas   = (TarefasViewModel)m.Sections.First(s => s.Title == "Tarefas").Conteudo!;
var contatos  = (ContatosViewModel)m.Sections.First(s => s.Title == "Contatos").Conteudo!;
var crono     = (CronogramaViewModel)m.Sections.First(s => s.Title == "Cronograma").Conteudo!;

async Task ComoNoApp()
{
    var r = await espA.AtualizarAsync();
    if (r.MudouAlgo) m.RecarregarTudo();
}

Console.WriteLine("\n=== A Beatriz mexe em tudo ===");
var proj = repoB.CriarProjeto("Residência Vila Nova", "RVN", "Família Duarte");
var contato = repoB.CriarContato("Família Duarte");
var membro = repoB.CriarMembro("Renata Alves", "RA");
var tarefa = repoB.CriarTarefa("Levantamento", repoB.ListarColunas()[0].Id, proj);
var item = repoB.AdicionarItemChecklist(tarefa, "Medir o terreno");
await espB.EnviarPendentesAsync();

await ComoNoApp();

Console.WriteLine("\n=== O que chegou em cada tela ===");
Ok("Tarefas: a tarefa nova apareceu",
   tarefas.Colunas.SelectMany(c => c.Tarefas).Any(t => t.Titulo == "Levantamento"));
Ok("Projetos: o projeto novo apareceu",
   projetos.Projetos.Any(p => p.Codigo == "RVN"));
Ok("Contatos: o contato novo apareceu",
   contatos.Contatos.Any(c => c.Nome == "Família Duarte"));
Ok("Equipe: o integrante novo apareceu",
   equipe.Membros.Any(x => x.Nome == "Renata Alves"));
Ok("Cronograma: o projeto entrou no seletor",
   crono.FiltroProjetos.Any(p => p.Codigo == "RVN"));

Console.WriteLine("\n=== Agora ela altera o que já existe ===");
var p2 = repoB.ObterProjeto(proj)!;
p2.Nome = "Residência Vila Nova II";
repoB.SalvarProjeto(p2);

var c2 = repoB.ListarContatos().First(x => x.Id == contato);
c2.Nome = "Família Duarte e Filhos";
repoB.SalvarContato(c2);

var m2 = repoB.ObterMembro(membro)!;
m2.Nome = "Renata Alves Souza";
repoB.SalvarMembro(m2);

repoB.SalvarItemChecklist(item, "Medir o terreno inteiro", true);
await espB.EnviarPendentesAsync();

await ComoNoApp();

Ok("Projetos: o nome novo apareceu",
   projetos.Projetos.Any(p => p.Nome == "Residência Vila Nova II"),
   string.Join(" / ", projetos.Projetos.Select(p => p.Nome)));
Ok("Contatos: o nome novo apareceu",
   contatos.Contatos.Any(c => c.Nome == "Família Duarte e Filhos"),
   string.Join(" / ", contatos.Contatos.Select(c => c.Nome)));
Ok("Equipe: o nome novo apareceu",
   equipe.Membros.Any(x => x.Nome == "Renata Alves Souza"),
   string.Join(" / ", equipe.Membros.Select(x => x.Nome)));
Ok("Tarefas: o checklist marcado apareceu no cartão",
   tarefas.Colunas.SelectMany(c => c.Tarefas)
          .First(t => t.Titulo == "Levantamento").ChecklistFeitos == 1);

Console.WriteLine("\n=== E quando ela apaga ===");
repoB.ExcluirContato(contato);
await espB.EnviarPendentesAsync();
await ComoNoApp();
Ok("Contatos: o contato sumiu da lista",
   !contatos.Contatos.Any(c => c.Nome.StartsWith("Família Duarte")));

Directory.Delete(pasta, true);
Console.WriteLine();
Console.WriteLine(falhas.Count == 0 ? ">>> todos os casos passaram"
                                     : $">>> {falhas.Count} FALHAS: {string.Join(" | ", falhas)}");
