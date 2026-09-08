using System.Diagnostics;
using Verao.Data;
using Verao.Data.Servidor;

var falhas = new List<string>();
void Ok(string caso, bool cond, object? det = null)
{
    Console.WriteLine($"  {(cond ? "ok   " : "FALHA")} {caso}{(det is null ? "" : "  -> " + det)}");
    if (!cond) falhas.Add(caso);
}

var pasta = Path.Combine(Path.GetTempPath(), "gea-real-" + Guid.NewGuid().ToString("N")[..8]);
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

var bB = new Banco(Path.Combine(pasta, "b.db"));
using (var c = bB.Abrir()) EsquemaEspelho.Criar(c);
var repoB = new Repositorio(bB);
var espB = new Espelho(bB, sB);
await espB.BaixarTudoAsync();

Console.WriteLine("\n=== A escuta se conecta ===");
var avisos = new List<(string Tabela, long Ms)>();
var relogio = Stopwatch.StartNew();

using var real = new TempoReal(ConfigServidor.Carregar(), sA);
var conectou = new TaskCompletionSource<bool>();
real.Conexao += ligado => { if (ligado) conectou.TrySetResult(true); };
real.Mudou += t => { lock (avisos) avisos.Add((t, relogio.ElapsedMilliseconds)); };
real.Comecar();

var subiu = await Task.WhenAny(conectou.Task, Task.Delay(20000)) == conectou.Task;
Ok("conectou ao canal do escritório", subiu);
Ok("e diz que está ligada", real.Ligado);

async Task<(string Tabela, long Ms)?> EsperarAviso(string tabela, int segundos = 15)
{
    for (var i = 0; i < segundos * 10; i++)
    {
        lock (avisos)
            if (avisos.FirstOrDefault(a => a.Tabela == tabela) is { Tabela: not null } achado)
                return achado;
        await Task.Delay(100);
    }
    return null;
}

Console.WriteLine("\n=== O que a Beatriz cria avisa em segundos ===");
// Conectado não é o mesmo que escutando: o servidor ainda registra a inscrição
// de cada tabela depois de aceitar a entrada no canal.
await Task.Delay(2500);
lock (avisos) avisos.Clear();
relogio.Restart();
var proj = repoB.CriarProjeto("Residência Vila Nova", "RVN", "Família Duarte");
await espB.EnviarPendentesAsync();

var aviso = await EsperarAviso("projeto");
Ok("o aviso de projeto chegou", aviso is not null,
   aviso is { } a1 ? $"{a1.Ms} ms depois de gravar" : "não chegou");
Ok("chegou em menos de 5 segundos", aviso is { Ms: < 5000 });

Console.WriteLine("\n=== E de novo, já com a escuta assentada ===");
lock (avisos) avisos.Clear();
relogio.Restart();
var p2 = repoB.ObterProjeto(proj)!;
p2.Cliente = "Família Duarte e Filhos";
repoB.SalvarProjeto(p2);
await espB.EnviarPendentesAsync();
var aviso2 = await EsperarAviso("projeto");
Ok("alterar projeto avisa", aviso2 is not null,
   aviso2 is { } a4 ? $"{a4.Ms} ms" : "não chegou");

Console.WriteLine("\n=== Exclusão também avisa, pelo rastro ===");
var t = repoB.CriarTarefa("Levantamento", repoB.ListarColunas()[0].Id, proj);
await espB.EnviarPendentesAsync();
Ok("criar tarefa avisa", await EsperarAviso("tarefa") is not null);

lock (avisos) avisos.Clear();
relogio.Restart();
repoB.ExcluirTarefa(t);
await espB.EnviarPendentesAsync();
var apagou = await EsperarAviso("removido");
Ok("apagar avisa pela tabela de rastro", apagou is not null,
   apagou is { } a2 ? $"{a2.Ms} ms" : "não chegou");

Console.WriteLine("\n=== Bloqueio avisa na hora ===");
lock (avisos) avisos.Clear();
var t2 = repoB.CriarTarefa("Para travar", repoB.ListarColunas()[0].Id, proj);
await espB.EnviarPendentesAsync();
await Task.Delay(1500);

lock (avisos) avisos.Clear();
relogio.Restart();
var dono = await sB.RpcAsync<string>("travar", new { p_tabela = "tarefa", p_linha = t2 });
Ok("a Beatriz conseguiu a ficha", dono == "", dono);
var avisoBloqueio = await EsperarAviso("bloqueio");
Ok("o Mayckon foi avisado do bloqueio", avisoBloqueio is not null,
   avisoBloqueio is { } a3 ? $"{a3.Ms} ms" : "não chegou");

var quemEsta = await sA.RpcAsync<string>("travar", new { p_tabela = "tarefa", p_linha = t2 });
Ok("e ao tentar abrir, vê o nome dela", quemEsta == "Beatriz", quemEsta);

await sB.RpcAsync<object?>("soltar", new { p_tabela = "tarefa", p_linha = t2 });
await Task.Delay(1500);
var agoraLivre = await sA.RpcAsync<string>("travar", new { p_tabela = "tarefa", p_linha = t2 });
Ok("depois de solta, ele assume", agoraLivre == "", agoraLivre);

Console.WriteLine("\n=== Escritório de fora não faz barulho aqui ===");
var sC = new Sessao(guarda: new GuardaSessao(Path.Combine(pasta, "c.dat")));
await sC.CadastrarAsync(Email("c"), senha);
await sC.CriarEscritorioAsync("Escritório de fora (teste)", "Carlos");
var bC = new Banco(Path.Combine(pasta, "c.db"));
using (var c = bC.Abrir()) EsquemaEspelho.Criar(c);
var repoC = new Repositorio(bC);
var espC = new Espelho(bC, sC);
await espC.BaixarTudoAsync();

lock (avisos) avisos.Clear();
repoC.CriarProjeto("Projeto de fora", "PF", "");
await espC.EnviarPendentesAsync();
await Task.Delay(6000);

int alheios;
lock (avisos) alheios = avisos.Count;
Ok("nenhum aviso do escritório vizinho", alheios == 0, alheios);

real.Dispose();
Directory.Delete(pasta, true);
Console.WriteLine();
Console.WriteLine(falhas.Count == 0 ? ">>> todos os casos passaram"
                                     : $">>> {falhas.Count} FALHAS: {string.Join(" | ", falhas)}");
