using GEA.App;
using GEA.App.ViewModels;
using GEA.Data;
using GEA.Data.Servidor;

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

// Máquina do Mayckon, pelo caminho de verdade da abertura do aplicativo.
var a = new Abertura(TimeSpan.FromMinutes(5));
await a.Sessao.CadastrarAsync(Email("a"), senha);
await a.Sessao.CriarEscritorioAsync("Escritório de Exemplo (teste)", "Mayckon");
await a.PrepararEscritorioAsync();

var modelo = new MainViewModel(a.Repositorio!, a.Sessao);
Ok("o aplicativo abriu com o escritório carregado", a.Repositorio is not null);

// Máquina da Beatriz, direto no espelho.
var codigo = await a.Sessao.CriarConviteAsync(Email("b"));
var sB = new Sessao(guarda: new GuardaSessao(Path.Combine(pasta, "b.dat")));
await sB.CadastrarAsync(Email("b"), senha);
await sB.AceitarConviteAsync(codigo, "Beatriz");

var bancoB = new Banco(Path.Combine(pasta, "b.db"));
using (var c = bancoB.Abrir()) EsquemaEspelho.Criar(c);
var repoB = new Repositorio(bancoB);
var espB = new Espelho(bancoB, sB);
await espB.BaixarTudoAsync();

// O ciclo avisa; aqui reproduzimos o que a App faz ao ser avisada.
var voltas = 0;
string? ultimaQueixa = null;
a.Sincronizou += (r, queixa) =>
{
    voltas++;
    ultimaQueixa = queixa;
    if (r.MudouAlgo && !modelo.AlguemEditando) modelo.RecarregarTudo();
};
a.ComecarCiclo();

async Task<bool> EsperarAte(Func<bool> condicao, int segundos = 25)
{
    for (var i = 0; i < segundos * 4; i++)
    {
        if (condicao()) return true;
        await Task.Delay(250);
    }
    return false;
}

Console.WriteLine("\n=== A escuta sobe ===");
Ok("conectou ao servidor",
   await EsperarAte(() => a.Escuta?.Ligado == true, 20));

Console.WriteLine("\n=== O quadro se atualiza em segundos, sem timer ===");
var relogio = System.Diagnostics.Stopwatch.StartNew();
var proj = repoB.CriarProjeto("Residência Vila Nova", "RVN", "Família Duarte");
await espB.EnviarPendentesAsync();

var apareceu = await EsperarAte(() =>
    modelo.Sections.First(s => s.Title == "Projetos").Conteudo is ProjetosViewModel p
    && p.Projetos.Any(x => x.Codigo == "RVN"));
Ok("o projeto criado por ela apareceu sem ninguém apertar nada", apareceu);
Ok("e apareceu em menos de 5 segundos, não no próximo ciclo",
   relogio.ElapsedMilliseconds < 5000, $"{relogio.ElapsedMilliseconds} ms");
Ok("sem queixa nenhuma", ultimaQueixa is null, ultimaQueixa);

Console.WriteLine("\n=== A tarefa dela chega no quadro dele ===");
var col = repoB.ListarColunas()[0];
var tarefa = repoB.CriarTarefa("Levantamento do terreno", col.Id, proj);
await espB.EnviarPendentesAsync();

var tarefas = modelo.Sections.First(s => s.Title == "Tarefas").Conteudo as TarefasViewModel;
Ok("a tarefa apareceu sozinha",
   await EsperarAte(() => tarefas!.Colunas.SelectMany(c => c.Tarefas)
                                  .Any(t => t.Titulo == "Levantamento do terreno")));

Console.WriteLine("\n=== Enquanto ele edita, a tela não é puxada debaixo dele ===");
var cartao = tarefas!.Colunas.SelectMany(c => c.Tarefas)
                     .First(t => t.Titulo == "Levantamento do terreno");
tarefas.AbrirTarefa(cartao);
Ok("o painel está aberto", modelo.AlguemEditando);

var p2 = repoB.ObterProjeto(proj)!;
p2.Nome = "Nome trocado enquanto ele digitava";
repoB.SalvarProjeto(p2);
await espB.EnviarPendentesAsync();

// Espera passar pelo menos duas voltas do ciclo.
await Task.Delay(4000);
Ok("o painel continua aberto", modelo.AlguemEditando);
var projetos = modelo.Sections.First(s => s.Title == "Projetos").Conteudo as ProjetosViewModel;
Ok("a lista ainda mostra o nome antigo, e nada sumiu da frente dele",
   projetos!.Projetos.Any(x => x.Nome == "Residência Vila Nova"));

Console.WriteLine("\n=== Fechado o painel, a novidade entra ===");
tarefas.FecharPainel();
Ok("não há mais ninguém editando", !modelo.AlguemEditando);
// O aviso ja passou enquanto o painel estava aberto. Uma alteracao nova
// dispara o proximo, e com ela vem tambem o que ficou represado.
repoB.SalvarProjeto(repoB.ObterProjeto(proj)!);
await espB.EnviarPendentesAsync();
Ok("e o nome novo aparece assim que o proximo aviso chega",
   await EsperarAte(() => projetos.Projetos.Any(x => x.Nome == "Nome trocado enquanto ele digitava")));

Console.WriteLine("\n=== Exclusão feita por ela some da tela dele ===");
repoB.ExcluirTarefa(tarefa);
await espB.EnviarPendentesAsync();
Ok("a tarefa sumiu do quadro dele sozinha",
   await EsperarAte(() => !tarefas.Colunas.SelectMany(c => c.Tarefas)
                                  .Any(t => t.Titulo == "Levantamento do terreno")));

Console.WriteLine("\n=== Fechar o aplicativo encerra tudo ===");
await a.DespedirAsync();
Ok("a escuta caiu", a.Escuta?.Ligado != true);

var depoisDeFechar = voltas;
repoB.CriarProjeto("Depois de fechado", "DF", "");
await espB.EnviarPendentesAsync();
await Task.Delay(6000);
Ok("nenhuma volta nova depois de despedir", voltas == depoisDeFechar, $"{depoisDeFechar} -> {voltas}");

a.Dispose();
Directory.Delete(pasta, true);
Console.WriteLine();
Console.WriteLine(falhas.Count == 0 ? ">>> todos os casos passaram"
                                     : $">>> {falhas.Count} FALHAS: {string.Join(" | ", falhas)}");
