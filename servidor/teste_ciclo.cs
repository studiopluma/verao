using Verao.App;
using Verao.App.ViewModels;
using Verao.Data;
using Verao.Data.Servidor;

var falhas = new List<string>();
void Ok(string caso, bool cond, object? det = null)
{
    Console.WriteLine($"  {(cond ? "ok   " : "FALHA")} {caso}{(det is null ? "" : "  -> " + det)}");
    if (!cond) falhas.Add(caso);
}

var pasta = Path.Combine(Path.GetTempPath(), "gea-ciclo-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(pasta);
var marca = Guid.NewGuid().ToString("N")[..8];
string Email(string q) => $"teste.gea.{marca}.{q}@exemplo-teste.com";
const string senha = "SenhaDeTeste123!";

// Máquina do Mayckon, pelo caminho de verdade do aplicativo.
var a = new Abertura(TimeSpan.FromMinutes(5), Path.Combine(pasta, "a.db"));
await a.Sessao.CadastrarAsync(Email("a"), senha);
await a.Sessao.CriarEscritorioAsync("Escritório de Exemplo (teste)", "Mayckon");
await a.PrepararEscritorioAsync();

var m = new MainViewModel(a.Repositorio!, a.Sessao);
var projetos = (ProjetosViewModel)m.Sections.First(s => s.Title == "Projetos").Conteudo!;
var equipe   = (EquipeViewModel)m.Sections.First(s => s.Title == "Equipe").Conteudo!;
var tarefas  = (TarefasViewModel)m.Sections.First(s => s.Title == "Tarefas").Conteudo!;
var contatos = (ContatosViewModel)m.Sections.First(s => s.Title == "Contatos").Conteudo!;
var crono    = (CronogramaViewModel)m.Sections.First(s => s.Title == "Cronograma").Conteudo!;

// Máquina da Beatriz.
var codigo = await a.Sessao.CriarConviteAsync(Email("b"));
var sB = new Sessao(guarda: new GuardaSessao(Path.Combine(pasta, "b.dat")));
await sB.CadastrarAsync(Email("b"), senha);
await sB.AceitarConviteAsync(codigo, "Beatriz");

// A maquina da Beatriz roda o mesmo caminho: nada de empurrar o envio a mao,
// que era o que escondia o defeito.
var b = new Abertura(TimeSpan.FromMinutes(5), Path.Combine(pasta, "b.db"));
await b.Sessao.EntrarAsync(Email("b"), senha);
await b.PrepararEscritorioAsync();
var repoB = b.Repositorio!;
b.ComecarCiclo();

var avisos = new List<string>();


a.Sincronizou += (r, queixa) =>
{
    Console.WriteLine($"      [A sincronizou] {r}  queixa={queixa ?? "-"}");
    if (r.MudouAlgo && !m.AlguemEditando) m.RecarregarTudo();
};
b.Sincronizou += (r, queixa) =>
    Console.WriteLine($"      [B sincronizou] {r}  queixa={queixa ?? "-"}");
a.ComecarCiclo();
if (a.Escuta is { } escuta) escuta.Mudou += t => { lock (avisos) avisos.Add(t); };

async Task<bool> EsperarAte(Func<bool> cond, int segundos = 20)
{
    for (var i = 0; i < segundos * 10; i++)
    {
        if (cond()) return true;
        await Task.Delay(100);
    }
    return false;
}

Ok("a escuta subiu", await EsperarAte(() => a.Escuta?.Ligado == true));
await Task.Delay(2500);   // o servidor termina de registrar as inscrições

Console.WriteLine("\n=== Cada tela, uma de cada vez ===");

lock (avisos) avisos.Clear();
var proj = repoB.CriarProjeto("Residência Vila Nova", "RVN", "Família Duarte");
Ok("Projetos atualiza sozinho",
   await EsperarAte(() => projetos.Projetos.Any(p => p.Codigo == "RVN")),
   string.Join(",", avisos));

lock (avisos) avisos.Clear();
repoB.CriarContato("Família Duarte");
Ok("Contatos atualiza sozinho",
   await EsperarAte(() => contatos.Contatos.Any(c => c.Nome == "Família Duarte")),
   string.Join(",", avisos));

lock (avisos) avisos.Clear();
repoB.CriarMembro("Renata Alves", "RA");
Ok("Equipe atualiza sozinha",
   await EsperarAte(() => equipe.Membros.Any(x => x.Nome == "Renata Alves")),
   string.Join(",", avisos));

lock (avisos) avisos.Clear();
repoB.CriarTarefa("Levantamento", repoB.ListarColunas()[0].Id, proj);
Ok("Tarefas atualiza sozinha",
   await EsperarAte(() => tarefas.Colunas.SelectMany(c => c.Tarefas)
                                 .Any(t => t.Titulo == "Levantamento")),
   string.Join(",", avisos));

lock (avisos) avisos.Clear();
repoB.CriarColuna("Revisão");
Ok("uma coluna nova no quadro atualiza sozinha",
   await EsperarAte(() => tarefas.Colunas.Any(c => c.Nome == "Revisão")),
   string.Join(",", avisos));

Ok("Cronograma acompanha", crono.FiltroProjetos.Any(p => p.Codigo == "RVN"));

await a.DespedirAsync();
await b.DespedirAsync();
a.Dispose();
b.Dispose();
Directory.Delete(pasta, true);
Console.WriteLine();
Console.WriteLine(falhas.Count == 0 ? ">>> todos os casos passaram"
                                     : $">>> {falhas.Count} FALHAS: {string.Join(" | ", falhas)}");
