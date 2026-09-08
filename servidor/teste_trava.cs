using Verao.App.ViewModels;
using Verao.Data;
using Verao.Data.Servidor;

var falhas = new List<string>();
void Ok(string caso, bool cond, object? det = null)
{
    Console.WriteLine($"  {(cond ? "ok   " : "FALHA")} {caso}{(det is null ? "" : "  -> " + det)}");
    if (!cond) falhas.Add(caso);
}

var pasta = Path.Combine(Path.GetTempPath(), "gea-trava-" + Guid.NewGuid().ToString("N")[..8]);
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

var proj = repoA.CriarProjeto("Residência Vila Nova", "RVN", "Família Duarte");
var tarefa = repoA.CriarTarefa("Levantamento", repoA.ListarColunas()[0].Id, proj);
var contato = repoA.CriarContato("Família Duarte");
await espA.EnviarPendentesAsync();
await espB.AtualizarAsync();

Console.WriteLine("\n=== Quem abre primeiro fica com a ficha ===");
var travaA = new TravaDeFicha("tarefa", sA);
var travaB = new TravaDeFicha("tarefa", sB);

await travaA.AbrirAsync(tarefa);
Ok("o Mayckon abriu e não está travado", travaA.Liberada, travaA.Dono);

await travaB.AbrirAsync(tarefa);
Ok("a Beatriz vê que está ocupada", travaB.Travada);
Ok("e vê o nome dele", travaB.Dono == "Mayckon", travaB.Dono);
Ok("o aviso diz o que fazer", travaB.Aviso.Contains("Mayckon") && travaB.Aviso.Contains("bloqueados"),
   travaB.Aviso);

Console.WriteLine("\n=== Fechar libera ===");
await travaA.FecharAsync();
await travaB.AbrirAsync(tarefa);
Ok("agora ela consegue", travaB.Liberada, travaB.Dono);
await travaB.FecharAsync();

Console.WriteLine("\n=== Cada tela tem a sua trava, e não atropela a outra ===");
var travaTarefaA = new TravaDeFicha("tarefa", sA);
var travaProjetoA = new TravaDeFicha("projeto", sA);
await travaTarefaA.AbrirAsync(tarefa);
await travaProjetoA.AbrirAsync(proj);

var outroNaTarefa = new TravaDeFicha("tarefa", sB);
await outroNaTarefa.AbrirAsync(tarefa);
Ok("abrir o projeto não devolveu a tarefa", outroNaTarefa.Travada, outroNaTarefa.Dono);

var outroNoProjeto = new TravaDeFicha("projeto", sB);
await outroNoProjeto.AbrirAsync(proj);
Ok("e o projeto também continua com ele", outroNoProjeto.Travada, outroNoProjeto.Dono);

await travaTarefaA.FecharAsync();
await travaProjetoA.FecharAsync();

Console.WriteLine("\n=== Fichas diferentes não se estorvam ===");
var contatoA = new TravaDeFicha("contato", sA);
var contatoB = new TravaDeFicha("contato", sB);
await contatoA.AbrirAsync(contato);
var tarefaB2 = new TravaDeFicha("tarefa", sB);
await tarefaB2.AbrirAsync(tarefa);
Ok("ele no contato e ela na tarefa, os dois livres",
   contatoA.Liberada && tarefaB2.Liberada);
await contatoA.FecharAsync();
await tarefaB2.FecharAsync();

Console.WriteLine("\n=== O mesmo id em tabelas diferentes não se confunde ===");
// Improvável, mas se a trava fosse só pelo id, um projeto travaria uma tarefa.
var t1 = new TravaDeFicha("tarefa", sA);
await t1.AbrirAsync(proj);          // id de projeto, mas na tabela tarefa
var p1 = new TravaDeFicha("projeto", sB);
await p1.AbrirAsync(proj);
Ok("a tabela faz parte da chave", p1.Liberada, p1.Dono);
await t1.FecharAsync();
await p1.FecharAsync();

Console.WriteLine("\n=== A trava esquecida vence ===");
var esquecida = new Tranca(sA);
Ok("pegou a ficha", await esquecida.PegarAsync("tarefa", tarefa) is null);
Ok("a colega vê ocupada",
   await new Tranca(sB).PegarAsync("tarefa", tarefa) == "Mayckon");

// Vencer de verdade levaria 90 segundos. O prazo já foi provado no servidor;
// aqui basta conferir que largar o objeto devolve a ficha.
esquecida.Dispose();
await Task.Delay(500);
var depois = new Tranca(sB);
Ok("fechar o aplicativo devolve a ficha na hora",
   await depois.PegarAsync("tarefa", tarefa) is null);
await depois.SoltarAsync();

Console.WriteLine("\n=== Quem está com o quê, para a lista ===");
var minha = new Tranca(sA);
await minha.PegarAsync("contato", contato);
var vistaDela = await new Tranca(sB).LerTodasAsync();
Ok("ela vê o contato ocupado", vistaDela.TryGetValue(("contato", contato), out var quem) && quem == "Mayckon",
   quem);
var vistaDele = await minha.LerTodasAsync();
Ok("ele não vê a própria ficha como bloqueio", !vistaDele.ContainsKey(("contato", contato)));
minha.Dispose();

Console.WriteLine("\n=== Escritório de fora não trava nada aqui ===");
var sC = new Sessao(guarda: new GuardaSessao(Path.Combine(pasta, "c.dat")));
await sC.CadastrarAsync(Email("c"), senha);
await sC.CriarEscritorioAsync("Escritório de fora (teste)", "Carlos");

var intruso = new Tranca(sC);
await intruso.PegarAsync("tarefa", tarefa);
var conferindo = new TravaDeFicha("tarefa", sA);
await conferindo.AbrirAsync(tarefa);
Ok("a trava dele não alcança a tarefa do outro escritório", conferindo.Liberada, conferindo.Dono);
Ok("e ele não enxerga bloqueio nenhum daqui", (await intruso.LerTodasAsync()).Count == 0);
await conferindo.FecharAsync();
intruso.Dispose();

Directory.Delete(pasta, true);
Console.WriteLine();
Console.WriteLine(falhas.Count == 0 ? ">>> todos os casos passaram"
                                     : $">>> {falhas.Count} FALHAS: {string.Join(" | ", falhas)}");
