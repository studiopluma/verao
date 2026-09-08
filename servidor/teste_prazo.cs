using Verao.App.ViewModels;
using Verao.Data;
using Verao.Data.Servidor;

var falhas = new List<string>();
void Ok(string caso, bool cond, object? det = null)
{
    Console.WriteLine($"  {(cond ? "ok   " : "FALHA")} {caso}{(det is null ? "" : "  -> " + det)}");
    if (!cond) falhas.Add(caso);
}

var pasta = Path.Combine(Path.GetTempPath(), "gea-prazo-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(pasta);
var banco = new Banco(Path.Combine(pasta, "e.db"));
using (var c = banco.Abrir()) EsquemaEspelho.Criar(c);
var repo = new Repositorio(banco);
foreach (var nome in new[] { "A fazer", "Em andamento", "Concluído" }) repo.CriarColuna(nome);

var hoje = DateOnly.FromDateTime(DateTime.Today);
var col = repo.ListarColunas()[0].Id;
var proj = repo.CriarProjeto("Residência", "RVN", "");

// Duas tarefas encadeadas, a primeira começando bem no passado.
var t1 = repo.CriarTarefa("Levantamento", col, proj);
var t2 = repo.CriarTarefa("Estudo preliminar", col, proj);
repo.AtualizarPlano(t1, hoje.AddDays(-20), 5, 0);
repo.AtualizarPlano(t2, null, 10, 0);
var tarefa2 = repo.ObterTarefa(t2)!;
tarefa2.DependeDe = t1;
repo.SalvarTarefa(tarefa2);

var quadro = new TarefasViewModel(repo);
var crono = new CronogramaViewModel(repo);

DateOnly? PrazoNoQuadro(string titulo) =>
    quadro.Colunas.SelectMany(c => c.Tarefas).First(t => t.Titulo == titulo).Prazo;

bool AtrasadaNoQuadro(string titulo) =>
    quadro.Colunas.SelectMany(c => c.Tarefas).First(t => t.Titulo == titulo).Atrasada;

Console.WriteLine("\n=== As duas telas dizem o mesmo ===");
var barra1 = crono.Barras.First(b => b.Titulo == "Levantamento");
var barra2 = crono.Barras.First(b => b.Titulo == "Estudo preliminar");
Ok("prazo da primeira bate com a barra", PrazoNoQuadro("Levantamento") == barra1.Fim,
   $"quadro {PrazoNoQuadro("Levantamento")} / barra {barra1.Fim}");
Ok("prazo da segunda bate com a barra", PrazoNoQuadro("Estudo preliminar") == barra2.Fim,
   $"quadro {PrazoNoQuadro("Estudo preliminar")} / barra {barra2.Fim}");

Console.WriteLine("\n=== Tarefa que passou do fim e não foi concluída ===");
Ok("o quadro já a mostra atrasada", AtrasadaNoQuadro("Levantamento"));
Ok("e o cronograma também", barra1.Atrasada);
Ok("a corrente foi empurrada para depois de hoje",
   barra2.Fim > hoje, $"fim da seguinte: {barra2.Fim}");
Ok("e o cartão da seguinte mostra esse fim empurrado",
   PrazoNoQuadro("Estudo preliminar") == barra2.Fim);

Console.WriteLine("\n=== Desenhar as telas não grava nada ===");
// Nada foi feito por ninguém: a fila de envio tem de estar limpa.
var espelho = new Espelho(banco, new Sessao());
var antes = espelho.Pendentes();
quadro.Carregar();
crono.Carregar();
quadro.Carregar();
crono.Carregar();
Ok("nenhuma alteração nova entrou na fila", espelho.Pendentes() == antes,
   $"{antes} -> {espelho.Pendentes()}");

Console.WriteLine("\n=== Mexer no plano continua mudando o prazo ===");
var prazoAntes = PrazoNoQuadro("Estudo preliminar");
repo.AtualizarPlano(t2, null, 30, 0);
quadro.Carregar();
crono.Carregar();
Ok("alongar a tarefa empurrou o prazo",
   PrazoNoQuadro("Estudo preliminar") > prazoAntes,
   $"{prazoAntes} -> {PrazoNoQuadro("Estudo preliminar")}");
Ok("e as duas telas continuam de acordo",
   PrazoNoQuadro("Estudo preliminar")
   == crono.Barras.First(b => b.Titulo == "Estudo preliminar").Fim);

Console.WriteLine("\n=== Concluir antecipa a corrente ===");
// Concluir é mover para a coluna que encerra, como faz quem usa o quadro.
repo.MoverTarefa(t1, repo.ListarColunas()[2].Id, destinoConclui: true);
quadro.Carregar();
crono.Carregar();
Ok("a primeira deixou de estar atrasada", !AtrasadaNoQuadro("Levantamento"));
Ok("as duas telas seguem iguais",
   PrazoNoQuadro("Estudo preliminar")
   == crono.Barras.First(b => b.Titulo == "Estudo preliminar").Fim);

Console.WriteLine("\n=== O painel da tarefa mostra o mesmo prazo ===");
var cartao = quadro.Colunas.SelectMany(c => c.Tarefas).First(t2v => t2v.Titulo == "Estudo preliminar");
quadro.AbrirTarefa(cartao);
Ok("o painel concorda com o cartão",
   quadro.Edicao!.Prazo is { } p && DateOnly.FromDateTime(p) == PrazoNoQuadro("Estudo preliminar"),
   $"painel {quadro.Edicao!.Prazo:d} / cartão {PrazoNoQuadro("Estudo preliminar")}");
quadro.FecharPainel();

Directory.Delete(pasta, true);
Console.WriteLine();
Console.WriteLine(falhas.Count == 0 ? ">>> todos os casos passaram"
                                     : $">>> {falhas.Count} FALHAS: {string.Join(" | ", falhas)}");
