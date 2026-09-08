using Verao.App.ViewModels;
using Verao.Data;
using Verao.Data.Servidor;

var falhas = new List<string>();
void Ok(string caso, bool cond, object? det = null)
{
    Console.WriteLine($"  {(cond ? "ok   " : "FALHA")} {caso}{(det is null ? "" : "  -> " + det)}");
    if (!cond) falhas.Add(caso);
}

var pasta = Path.Combine(Path.GetTempPath(), "gea-apl-" + Guid.NewGuid().ToString("N")[..8]);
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

var origem = "/sessions/funny-quirky-pasteur/mnt/GEA";

Console.WriteLine("\n=== O modelo importado sobe e chega na outra máquina ===");
var r = ModelosEmArquivo.ImportarCsv(repoA,
    Path.Combine(origem, "checklist_projeto_arquitetonico_completo.csv"));
Ok("importou aqui", r.Tarefas == 23 && r.Itens == 158, $"{r.Tarefas} tarefas, {r.Itens} itens");

await espA.EnviarPendentesAsync();
Ok("servidor aceitou tudo", espA.Falhas.Count == 0, string.Join(" / ", espA.Falhas));

await espB.AtualizarAsync();
var doOutroLado = repoB.ListarModelos().FirstOrDefault(m => m.Id == r.ModeloId);
Ok("o modelo chegou na máquina da Beatriz", doOutroLado is not null);
Ok("com todas as tarefas", repoB.ListarTarefasDoModelo(r.ModeloId).Count == 23,
   repoB.ListarTarefasDoModelo(r.ModeloId).Count);
Ok("e com todos os itens",
   repoB.ListarTarefasDoModelo(r.ModeloId).Sum(t => repoB.ListarItensDoModelo(t.Id).Count) == 158);
Ok("a etapa veio junto",
   repoB.ListarTarefasDoModelo(r.ModeloId)[0].Etapa.Length > 0,
   repoB.ListarTarefasDoModelo(r.ModeloId)[0].Etapa);

Console.WriteLine("\n=== Aplicar a um projeto ===");
var projeto = repoA.CriarProjeto("Residência Vila Nova", "RVN", "Família Duarte");
var inicio = new DateOnly(2026, 9, 1);

// Encadeia em fila antes, como se fez na tela.
var doModelo = repoA.ListarTarefasDoModelo(r.ModeloId);
for (var i = 0; i < doModelo.Count; i++)
{
    doModelo[i].DependeDe = i == 0 ? null : doModelo[i - 1].Id;
    doModelo[i].DuracaoDias = 2;
    repoA.SalvarTarefaDoModelo(doModelo[i]);
}

var aplicado = repoA.AplicarModelo(r.ModeloId, projeto, inicio);
Ok("criou as 23 tarefas", aplicado.Tarefas == 23, aplicado.Tarefas);
Ok("criou os 158 itens", aplicado.Itens == 158, aplicado.Itens);

var noProjeto = repoA.ListarTarefasDoQuadro()
    .Select(x => x.Tarefa).Where(t => t.ProjetoId == projeto).ToList();
Ok("todas ficaram no projeto certo", noProjeto.Count == 23);
Ok("a etapa foi para a tarefa", noProjeto.All(t => t.Etapa.Length > 0));
Ok("todas na primeira coluna",
   noProjeto.Select(t => t.ColunaId).Distinct().Count() == 1);

var completas = noProjeto.Select(t => repoA.ObterTarefa(t.Id)!).OrderBy(t => t.Ordem).ToList();
Ok("a primeira começa na data escolhida", completas[0].Inicio == inicio, completas[0].Inicio);
Ok("a primeira não depende de ninguém", completas[0].DependeDe is null);
Ok("as seguintes dependem da anterior",
   completas.Skip(1).All(t => t.DependeDe is not null));
Ok("e nenhuma delas tem data própria",
   completas.Skip(1).All(t => t.Inicio is null));
Ok("a duração veio do modelo", completas.All(t => t.DuracaoDias == 2));

Console.WriteLine("\n=== O cronograma do projeto se monta sozinho ===");
var quadro = new TarefasViewModel(repoA);
var crono = new CronogramaViewModel(repoA);
crono.ProjetoFiltrado = crono.FiltroProjetos.First(p => p.Id == projeto);
Ok("o cronograma tem as 23 barras", crono.Barras.Count == 23, crono.Barras.Count);
Ok("a corrente vai muito além do primeiro dia",
   crono.Barras.Last().Fim > inicio.AddDays(30), crono.Barras.Last().Fim);
Ok("o quadro concorda com o cronograma",
   quadro.Colunas.SelectMany(c => c.Tarefas)
         .First(t => t.Titulo == completas[0].Titulo).Prazo
   == crono.Barras.First(b => b.Titulo == completas[0].Titulo).Fim);

Console.WriteLine("\n=== Aplicar de novo soma, não substitui ===");
var segunda = repoA.AplicarModelo(r.ModeloId, projeto, inicio);
Ok("acrescentou outras 23", segunda.Tarefas == 23);
Ok("o projeto tem 46 agora",
   repoA.ListarTarefasDoQuadro().Count(x => x.Tarefa.ProjetoId == projeto) == 46);

Console.WriteLine("\n=== Tudo isso chega na outra máquina ===");
await espA.EnviarPendentesAsync();
Ok("subiu sem recusa", espA.Falhas.Count == 0, string.Join(" / ", espA.Falhas));
await espB.AtualizarAsync();
Ok("as 46 tarefas chegaram",
   repoB.ListarTarefasDoQuadro().Count(x => x.Tarefa.ProjetoId == projeto) == 46);
Ok("com a etapa preservada",
   repoB.ListarTarefasDoQuadro().Where(x => x.Tarefa.ProjetoId == projeto)
        .All(x => x.Tarefa.Etapa.Length > 0));

Console.WriteLine("\n=== Excluir o modelo não mexe no projeto ===");
repoA.ExcluirModelo(r.ModeloId);
Ok("o modelo sumiu", repoA.ObterModelo(r.ModeloId) is null);
Ok("as tarefas do projeto continuam lá",
   repoA.ListarTarefasDoQuadro().Count(x => x.Tarefa.ProjetoId == projeto) == 46);

await espA.EnviarPendentesAsync();
await espB.AtualizarAsync();
Ok("e do outro lado também", repoB.ObterModelo(r.ModeloId) is null
   && repoB.ListarTarefasDoQuadro().Count(x => x.Tarefa.ProjetoId == projeto) == 46);

Directory.Delete(pasta, true);
Console.WriteLine();
Console.WriteLine(falhas.Count == 0 ? ">>> todos os casos passaram"
                                     : $">>> {falhas.Count} FALHAS: {string.Join(" | ", falhas)}");
