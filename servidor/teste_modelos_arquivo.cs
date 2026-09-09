using Verao.Data;
using Verao.Data.Servidor;

var falhas = new List<string>();
void Ok(string caso, bool cond, object? det = null)
{
    Console.WriteLine($"  {(cond ? "ok   " : "FALHA")} {caso}{(det is null ? "" : "  -> " + det)}");
    if (!cond) falhas.Add(caso);
}

var pasta = Path.Combine(Path.GetTempPath(), "gea-mod-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(pasta);
var banco = new Banco(Path.Combine(pasta, "e.db"));
using (var c = banco.Abrir()) EsquemaEspelho.Criar(c);
var repo = new Repositorio(banco);
foreach (var n in new[] { "A fazer", "Em andamento", "Concluído" }) repo.CriarColuna(n);

var origem = "/sessions/funny-quirky-pasteur/mnt/GEA";

Console.WriteLine("\n=== Os sete arquivos do escritório ===");
var esperado = new Dictionary<string, (int etapas, int tarefas, int itens)>
{
    ["checklist_complexo_industrial_galpoes.csv"] = (12, 30, 104),
    ["checklist_legalizacao_regularizacao_obra.csv"] = (7, 13, 48),
    ["checklist_loteamento.csv"] = (7, 15, 55),
    ["checklist_paisagismo.csv"] = (4, 5, 21),
    ["checklist_parque.csv"] = (6, 12, 38),
    ["checklist_projeto_arquitetonico_completo.csv"] = (7, 23, 158),
    ["checklist_projeto_interiores.csv"] = (7, 17, 65),
};

var idsImportados = new List<Guid>();
foreach (var (arquivo, e) in esperado)
{
    var r = ModelosEmArquivo.ImportarCsv(repo, Path.Combine(origem, arquivo));
    idsImportados.Add(r.ModeloId);
    var certo = r.Etapas == e.etapas && r.Tarefas == e.tarefas && r.Itens == e.itens;
    Ok($"{arquivo[10..^4]}", certo,
       $"{r.Etapas} etapas, {r.Tarefas} tarefas, {r.Itens} itens");
}

Console.WriteLine("\n=== O nome sai legível do nome do arquivo ===");
var nomes = repo.ListarModelos().Select(m => m.Nome).ToList();
Ok("nome sem 'checklist' nem sublinhado",
   nomes.Any(n => n == "Projeto interiores"), string.Join(" / ", nomes.Take(3)));

Console.WriteLine("\n=== Os acentos sobreviveram ===");
var arq = repo.ListarModelos().First(m => m.Nome.Contains("arquitetonico", StringComparison.OrdinalIgnoreCase)
                                       || m.Nome.Contains("arquitetônico", StringComparison.OrdinalIgnoreCase));
var tarefasArq = repo.ListarTarefasDoModelo(arq.Id);
var comAcento = tarefasArq.Concat<object>(
    tarefasArq.SelectMany(t => repo.ListarItensDoModelo(t.Id).Cast<object>()));
var textos = tarefasArq.Select(t => t.Etapa + t.Titulo)
    .Concat(tarefasArq.SelectMany(t => repo.ListarItensDoModelo(t.Id).Select(i => i.Texto)));
Ok("nenhum caractere estranho", !textos.Any(t => t.Contains('�') || t.Contains("Ã")),
   textos.FirstOrDefault(t => t.Contains('�') || t.Contains("Ã")) ?? "limpo");
Ok("e há acento de verdade no texto",
   textos.Any(t => t.Contains('ç') || t.Contains('ã') || t.Contains('é')));

Console.WriteLine("\n=== A ordem do arquivo virou a ordem do modelo ===");
Ok("as tarefas saem na ordem em que foram lidas",
   tarefasArq.Select(t => t.Ordem).SequenceEqual(Enumerable.Range(0, tarefasArq.Count)));
Ok("a etapa da primeira é a primeira do arquivo",
   tarefasArq[0].Etapa.Length > 0, tarefasArq[0].Etapa);

Console.WriteLine("\n=== Sem duração inventada nem corrente inventada ===");
Ok("todas com um dia", tarefasArq.All(t => t.DuracaoDias == 1));
Ok("nenhuma dependência", tarefasArq.All(t => t.DependeDe is null));

Console.WriteLine("\n=== Duplicar faz uma cópia independente ===");
var copiaId = repo.DuplicarModelo(arq.Id, "Cópia para editar");
var copia = repo.ListarTarefasDoModelo(copiaId);
Ok("mesma quantidade de tarefas", copia.Count == tarefasArq.Count);
Ok("mesma quantidade de itens",
   copia.Sum(t => repo.ListarItensDoModelo(t.Id).Count)
   == tarefasArq.Sum(t => repo.ListarItensDoModelo(t.Id).Count));
Ok("nenhuma tarefa em comum entre as duas",
   !copia.Select(t => t.Id).Intersect(tarefasArq.Select(t => t.Id)).Any());

repo.SalvarTarefaDoModelo(new Verao.Core.Modelos.ModeloTarefa
{
    Id = copia[0].Id, ModeloId = copiaId, Etapa = copia[0].Etapa,
    Titulo = "Alterado só na cópia", DuracaoDias = 9, Ordem = copia[0].Ordem
});
Ok("mexer na cópia não mexe no original",
   repo.ListarTarefasDoModelo(arq.Id)[0].Titulo == tarefasArq[0].Titulo,
   repo.ListarTarefasDoModelo(arq.Id)[0].Titulo);

Console.WriteLine("\n=== A corrente sobrevive à cópia ===");
var t0 = tarefasArq[0]; var t1 = tarefasArq[1];
repo.SalvarTarefaDoModelo(new Verao.Core.Modelos.ModeloTarefa
{
    Id = t1.Id, ModeloId = arq.Id, Etapa = t1.Etapa, Titulo = t1.Titulo,
    DuracaoDias = 5, DependeDe = t0.Id, Ordem = t1.Ordem
});
var copia2 = repo.ListarTarefasDoModelo(repo.DuplicarModelo(arq.Id, "Com corrente"));
Ok("a segunda continua dependendo da primeira, mas da cópia dela",
   copia2[1].DependeDe == copia2[0].Id, $"{copia2[1].DependeDe} / {copia2[0].Id}");

Console.WriteLine("\n=== Exportar e reimportar não perde nada ===");
var arquivoJson = Path.Combine(pasta, "modelo.json");
ModelosEmArquivo.ExportarJson(repo, arq.Id, arquivoJson);
var devolta = ModelosEmArquivo.ImportarJson(repo, arquivoJson, "Ida e volta");
Ok("mesmas tarefas", devolta.Tarefas == tarefasArq.Count, devolta.Tarefas);
Ok("mesmos itens", devolta.Itens == tarefasArq.Sum(t => repo.ListarItensDoModelo(t.Id).Count));

var voltou = repo.ListarTarefasDoModelo(devolta.ModeloId);
Ok("a corrente voltou apontando para a tarefa certa",
   voltou[1].DependeDe == voltou[0].Id);
Ok("a duração voltou", voltou[1].DuracaoDias == 5, voltou[1].DuracaoDias);
Ok("a etapa voltou", voltou[0].Etapa == tarefasArq[0].Etapa, voltou[0].Etapa);

Console.WriteLine("\n=== Arquivo que não é modelo do GEA ===");
try
{
    ModelosEmArquivo.ImportarJson(repo, Path.Combine(origem, "checklist_paisagismo.csv"));
    Ok("recusa com explicação", false);
}
catch (InvalidOperationException e)
{
    Ok("recusa com explicação", e.Message.Contains("CSV"), e.Message);
}

Console.WriteLine("\n=== Excluir o modelo leva tudo dele ===");
var antes = repo.ListarTarefasDoModelo(copiaId).Count;
repo.ExcluirModelo(copiaId);
Ok("as tarefas sumiram", repo.ListarTarefasDoModelo(copiaId).Count == 0, $"eram {antes}");
Ok("o modelo sumiu da lista", repo.ObterModelo(copiaId) is null);
Ok("e os outros continuam lá", repo.ListarModelos().Count >= 7);

Directory.Delete(pasta, true);
Console.WriteLine();
Console.WriteLine(falhas.Count == 0 ? ">>> todos os casos passaram"
                                     : $">>> {falhas.Count} FALHAS: {string.Join(" | ", falhas)}");
