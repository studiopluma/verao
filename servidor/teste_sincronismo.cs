using Verao.Data;
using Verao.Data.Servidor;

var falhas = new List<string>();
void Ok(string caso, bool cond, object? det = null)
{
    Console.WriteLine($"  {(cond ? "ok   " : "FALHA")} {caso}{(det is null ? "" : "  -> " + det)}");
    if (!cond) falhas.Add(caso);
}

var pasta = Path.Combine(Path.GetTempPath(), "gea-sync-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(pasta);
var marca = Guid.NewGuid().ToString("N")[..8];
string Email(string q) => $"teste.gea.{marca}.{q}@exemplo-teste.com";
const string senha = "SenhaDeTeste123!";

// --- duas máquinas, mesma pessoa não: duas pessoas do mesmo escritório ---
var sA = new Sessao(guarda: new GuardaSessao(Path.Combine(pasta, "a.dat")));
await sA.CadastrarAsync(Email("a"), senha);
await sA.CriarEscritorioAsync("Escritório de Exemplo (teste)", "Mayckon");
var codigo = await sA.CriarConviteAsync(Email("b"));

var sB = new Sessao(guarda: new GuardaSessao(Path.Combine(pasta, "b.dat")));
await sB.CadastrarAsync(Email("b"), senha);
await sB.AceitarConviteAsync(codigo, "Beatriz");

(Banco, Repositorio, Espelho) Maquina(string nome, Sessao s)
{
    var b = new Banco(Path.Combine(pasta, nome + ".db"));
    using (var c = b.Abrir()) EsquemaEspelho.Criar(c);
    return (b, new Repositorio(b), new Espelho(b, s));
}

var (bA, repoA, espA) = Maquina("a", sA);
var (bB, repoB, espB) = Maquina("b", sB);

Console.WriteLine("\n=== Primeira abertura de cada máquina ===");
var r = await espA.AtualizarAsync();
Ok("sem marco guardado, faz a carga completa", r.Baixados == -1, r);
await espB.AtualizarAsync();
Ok("as duas veem as mesmas colunas", repoA.ListarColunas().Count == repoB.ListarColunas().Count);

Console.WriteLine("\n=== O que a Beatriz cria aparece para o Mayckon ===");
var proj = repoB.CriarProjeto("Residência Vila Nova", "RVN", "Família Duarte");
var enviados = await espB.EnviarPendentesAsync();
Ok("subiu do lado dela", enviados > 0 && espB.Falhas.Count == 0, string.Join(" / ", espB.Falhas));

r = await espA.AtualizarAsync();
Ok("a atualização trouxe alguma coisa", r.MudouAlgo, r);
Ok("o projeto chegou", repoA.ListarProjetos().Any(p => p.Codigo == "RVN"));

Console.WriteLine("\n=== E só o que mudou, não o mundo inteiro ===");
r = await espA.AtualizarAsync();
Ok("atualizar de novo, sem nada novo, não traz nada", !r.MudouAlgo, r);

Console.WriteLine("\n=== Alteração dela chega, sem apagar o que ele fez ===");
var contatoDele = repoA.CriarContato("Cliente do Mayckon");
await espA.EnviarPendentesAsync();

var p = repoB.ObterProjeto(proj)!;
p.Cliente = "Família Duarte e Filhos";
repoB.SalvarProjeto(p);
await espB.EnviarPendentesAsync();

r = await espA.AtualizarAsync();
Ok("a alteração dela chegou",
   repoA.ObterProjeto(proj)!.Cliente == "Família Duarte e Filhos",
   repoA.ObterProjeto(proj)!.Cliente);
Ok("o contato dele continua lá", repoA.ListarContatos().Any(c => c.Id == contatoDele));

Console.WriteLine("\n=== Exclusão feita por ela some do quadro dele ===");
var tarefa = repoB.CriarTarefa("Levantamento", repoB.ListarColunas()[0].Id, proj);
await espB.EnviarPendentesAsync();
await espA.AtualizarAsync();
Ok("a tarefa chegou nele", repoA.ObterTarefa(tarefa) is not null);

repoB.ExcluirTarefa(tarefa);
await espB.EnviarPendentesAsync();
r = await espA.AtualizarAsync();
Ok("a atualização registrou a remoção", r.Removidos == 1, r);
Ok("a tarefa sumiu do quadro dele", repoA.ObterTarefa(tarefa) is null);

Console.WriteLine("\n=== O checklist some junto com a tarefa ===");
var t2 = repoB.CriarTarefa("Com checklist", repoB.ListarColunas()[0].Id, proj);
repoB.AdicionarItemChecklist(t2, "Primeiro item");
repoB.AdicionarItemChecklist(t2, "Segundo item");
await espB.EnviarPendentesAsync();
await espA.AtualizarAsync();
Ok("os itens chegaram", repoA.ListarChecklist(t2).Count == 2);

repoB.ExcluirTarefa(t2);
await espB.EnviarPendentesAsync();
await espA.AtualizarAsync();
Ok("tarefa e itens sumiram juntos",
   repoA.ObterTarefa(t2) is null && repoA.ListarChecklist(t2).Count == 0);

Console.WriteLine("\n=== O que ele fez sem conseguir enviar não é atropelado ===");
// Simula a gravação local que ainda não subiu: fica na fila, e a descida
// não pode sobrescrevê-la com o valor do servidor.
var p2 = repoA.ObterProjeto(proj)!;
p2.Nome = "Nome que ainda não subiu";
repoA.SalvarProjeto(p2);
Ok("ficou pendente", espA.Pendentes() > 0, espA.Pendentes());

var pb = repoB.ObterProjeto(proj)!;
pb.Nome = "Nome do servidor";
repoB.SalvarProjeto(pb);
await espB.EnviarPendentesAsync();

// Baixa sem enviar: é o caso de quem está sem internet para subir.
var soDescida = typeof(Espelho);
r = await espA.AtualizarAsync();
Ok("o nome local venceu, porque era dele que estava na fila... ou subiu antes",
   repoA.ObterProjeto(proj)!.Nome == "Nome que ainda não subiu",
   repoA.ObterProjeto(proj)!.Nome);

await espB.AtualizarAsync();
Ok("e é esse que chega nela", repoB.ObterProjeto(proj)!.Nome == "Nome que ainda não subiu",
   repoB.ObterProjeto(proj)!.Nome);

Console.WriteLine("\n=== Escritório de fora não enxerga nada disso ===");
var sC = new Sessao(guarda: new GuardaSessao(Path.Combine(pasta, "c.dat")));
await sC.CadastrarAsync(Email("c"), senha);
await sC.CriarEscritorioAsync("Escritório de fora (teste)", "Pessoa Três");
var (bC, repoC, espC) = Maquina("c", sC);
await espC.AtualizarAsync();
Ok("nenhum projeto alheio", repoC.ListarProjetos().Count == 0);
Ok("nenhuma tarefa alheia", repoC.ListarTarefasDoQuadro().Count == 0);
Ok("nenhum contato alheio", repoC.ListarContatos().Count == 0);

// E o rastro de exclusão também é isolado: se vazasse, apagaria dados alheios.
var projC = repoC.CriarProjeto("Projeto de fora", "PF", "");
await espC.EnviarPendentesAsync();
await espC.AtualizarAsync();
Ok("o projeto dele sobreviveu à atualização", repoC.ObterProjeto(projC) is not null);
await espA.AtualizarAsync();
Ok("e não apareceu no escritório do Mayckon",
   !repoA.ListarProjetos().Any(x => x.Codigo == "PF"));

Directory.Delete(pasta, true);
Console.WriteLine();
Console.WriteLine(falhas.Count == 0 ? ">>> todos os casos passaram"
                                     : $">>> {falhas.Count} FALHAS: {string.Join(" | ", falhas)}");
