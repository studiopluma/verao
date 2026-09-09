using Microsoft.Data.Sqlite;
using Verao.Data;
using Verao.Data.Servidor;

var falhas = new List<string>();
void Ok(string caso, bool cond, object? det = null)
{
    Console.WriteLine($"  {(cond ? "ok   " : "FALHA")} {caso}{(det is null ? "" : "  -> " + det)}");
    if (!cond) falhas.Add(caso);
}

// ------------------------------------------------------------------------
// Monta um banco "de antes do login" como o do Mayckon: números inteiros,
// colunas próprias no quadro, tarefas encadeadas.
// ------------------------------------------------------------------------
var antigoCaminho = Banco.CaminhoAntigo();
Directory.CreateDirectory(Path.GetDirectoryName(antigoCaminho)!);
if (File.Exists(antigoCaminho)) File.Delete(antigoCaminho);

var antigo = new Banco(antigoCaminho);
Esquema.Garantir(antigo);

using (var c = antigo.Abrir())
{
    void Exec(string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    Exec("DELETE FROM checklist_item; DELETE FROM tarefa; DELETE FROM projeto; DELETE FROM contato; DELETE FROM membro; DELETE FROM coluna; DELETE FROM config; DELETE FROM dia_sem_trabalho;");

    Exec("""
        INSERT INTO contato (id, nome, tipo, papel, documento, email, telefone, cep,
                             logradouro, numero, complemento, bairro, cidade, uf,
                             observacoes, criado_em)
        VALUES (1, 'Família Duarte', 0, 1, '12345678909', 'duarte@exemplo.com',
                '(11) 99999-1111', '01310-100', 'Avenida Paulista', '900', '', 'Bela Vista',
                'São Paulo', 'SP', 'cliente antigo', '2025-03-01'),
               (2, 'Ótica Miraflores', 1, 1, '11222333000181', 'otica@exemplo.com',
                '(11) 98888-2222', '', '', '', '', '', 'Campinas', 'SP', '', '2025-04-10'),
               (3, 'Marcenaria Souza', 1, 2, '', '', '', '', '', '', '', '', '', '', '', '2025-05-02');
        """);

    Exec("""
        INSERT INTO membro (id, nome, iniciais, email, ativo, cargo, telefone, documento,
                            cep, logradouro, numero, complemento, bairro, cidade, uf,
                            observacoes, criado_em)
        VALUES (1, 'Mayckon Vares', 'MV', 'mayckon@exemplo.com', 1, 'Arquiteto titular',
                '', '', '', '', '', '', '', '', '', '', '2025-01-05'),
               (2, 'Renata Alves', 'RA', 'renata@exemplo.com', 0, 'Estagiária',
                '', '', '', '', '', '', '', '', '', 'desligada', '2025-02-01');
        """);

    Exec("""
        INSERT INTO coluna (id, nome, ordem, conclui)
        VALUES (1, 'A fazer', 0, 0), (2, 'Em andamento', 1, 0),
               (3, 'Revisão', 2, 0), (4, 'Concluído', 3, 1);
        """);

    Exec("""
        INSERT INTO projeto (id, nome, codigo, cliente, criado_em, situacao, inicio, entrega, contato_id)
        VALUES (1, 'Residência Vila Nova', 'RVN', 'Família Duarte', '2025-03-02', 0,
                '2025-03-10', '2025-12-20', 1),
               (2, 'Reforma Loja Centro', 'RLC', 'Ótica Miraflores', '2025-04-11', 1,
                '2025-05-02', '2025-09-30', 2);
        """);

    Exec("""
        INSERT INTO tarefa (id, titulo, descricao, projeto_id, membro_id, coluna_id,
                            prioridade, prazo, ordem, criada_em, concluida_em,
                            inicio, duracao_dias, depende_de, folga_dias)
        VALUES (1, 'Levantamento do terreno', 'medição in loco', 1, 1, 4, 1,
                '2025-03-20', 0, '2025-03-02', '2025-03-18', '2025-03-10', 5, NULL, 0),
               (2, 'Estudo preliminar', '', 1, 1, 2, 2,
                '2025-04-30', 0, '2025-03-19', NULL, '2025-03-19', 20, 1, 2),
               (3, 'Aprovação na prefeitura', '', 1, 2, 1, 2,
                NULL, 1, '2025-03-19', NULL, NULL, 30, 2, 0),
               (4, 'Layout comercial', '', 2, 1, 3, 1,
                '2025-06-15', 0, '2025-05-02', NULL, '2025-05-02', 12, NULL, 0);
        """);

    Exec("""
        INSERT INTO checklist_item (tarefa_id, texto, feito, ordem)
        VALUES (2, 'Definir recuos', 1, 0), (2, 'Estudo de insolação', 0, 1),
               (2, 'Fluxos internos', 0, 2),
               (4, 'Vitrine', 1, 0), (4, 'Balcão', 0, 1);
        """);

    Exec("INSERT INTO dia_sem_trabalho (data, motivo) VALUES ('2025-09-07', 'Independência'), ('2025-12-24', 'Véspera');");

    Exec("""
        INSERT INTO config (chave, valor)
        VALUES ('escritorio.nome', 'Escritório de Exemplo'), ('usuario.nome', 'Mayckon Vares'),
               ('cronograma.periodo', 'mes');
        """);
}
var tamanhoAntes = new FileInfo(antigoCaminho).Length;
var mexidoAntes = File.GetLastWriteTimeUtc(antigoCaminho);

// ------------------------------------------------------------------------
var pasta = Path.Combine(Path.GetTempPath(), "gea-imp-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(pasta);
var marca = Guid.NewGuid().ToString("N")[..8];
string Email(string q) => $"teste.gea.{marca}.{q}@exemplo-teste.com";
const string senha = "SenhaDeTeste123!";

var s1 = new Sessao(guarda: new GuardaSessao(Path.Combine(pasta, "s1.dat")));
await s1.CadastrarAsync(Email("um"), senha);
await s1.CriarEscritorioAsync("Escritório de Exemplo (teste)", "Mayckon Vares", "", "BRL");

var banco = new Banco(Path.Combine(pasta, "espelho.db"));
using (var c = banco.Abrir()) EsquemaEspelho.Criar(c);
var repo = new Repositorio(banco);
var esp = new Espelho(banco, s1);
await esp.BaixarTudoAsync();

Console.WriteLine("\n=== Antes de importar ===");
Ok("escritório novo está vazio", repo.ListarProjetos().Count == 0);
Ok("já tem as três colunas do servidor", repo.ListarColunas().Count == 3);
Ok("reconhece que há banco antigo para trazer", Importacao.PodeImportar(banco));

Console.WriteLine("\n=== Importação ===");
var r = Importacao.Importar(banco);
Ok("trouxe os contatos", r.Contatos == 3, r.Contatos);
Ok("trouxe os integrantes", r.Membros == 2, r.Membros);
Ok("trouxe os projetos", r.Projetos == 2, r.Projetos);
Ok("trouxe as tarefas", r.Tarefas == 4, r.Tarefas);
Ok("trouxe os itens de checklist", r.ItensDeChecklist == 5, r.ItensDeChecklist);
Ok("trouxe os dias sem trabalho", r.DiasSemTrabalho == 2, r.DiasSemTrabalho);

Console.WriteLine("\n=== O arquivo antigo não foi tocado ===");
Ok("mesmo tamanho", new FileInfo(antigoCaminho).Length == tamanhoAntes);
Ok("mesma data de alteração", File.GetLastWriteTimeUtc(antigoCaminho) == mexidoAntes);

Console.WriteLine("\n=== As ligações sobreviveram à tradução ===");
var colunas = repo.ListarColunas();
Ok("coluna com nome repetido aproveitou a que já existia",
   colunas.Count == 4, string.Join(", ", colunas.Select(c => c.Nome)));
Ok("a coluna que só existia no antigo foi criada",
   colunas.Any(c => c.Nome == "Revisão"));

var projetos = repo.ListarProjetos();
var casa = projetos.First(p => p.Codigo == "RVN");
var contatos = repo.ListarContatos();
Ok("projeto continua ligado ao contato certo",
   casa.ContatoId == contatos.First(c => c.Nome == "Família Duarte").Id);

var tarefas = repo.ListarTarefasDoQuadro()
                  .Select(t => repo.ObterTarefa(t.Tarefa.Id)!).ToList();
var estudo = tarefas.First(t => t.Titulo == "Estudo preliminar");
var levantamento = tarefas.First(t => t.Titulo == "Levantamento do terreno");
var aprovacao = tarefas.First(t => t.Titulo == "Aprovação na prefeitura");

Ok("tarefa continua no projeto certo", estudo.ProjetoId == casa.Id);
var equipe = repo.ListarMembros(incluirInativos: true);
Ok("não duplicou quem o servidor já tinha cadastrado", equipe.Count == 2,
   string.Join(", ", equipe.Select(m => m.Nome)));
var mayckon = equipe.Single(m => m.Nome == "Mayckon Vares");
Ok("o integrante aproveitado recebeu o cargo do cadastro antigo",
   mayckon.Cargo == "Arquiteto titular", mayckon.Cargo);
Ok("tarefa continua com o responsável certo", estudo.MembroId == mayckon.Id,
   $"{estudo.MembroId} vs {mayckon.Id}");
Ok("a cadeia de dependência sobreviveu", estudo.DependeDe == levantamento.Id);
Ok("e o elo seguinte também", aprovacao.DependeDe == estudo.Id);
Ok("a folga entre elas veio junto", estudo.FolgaDias == 2, estudo.FolgaDias);
Ok("duração preservada", estudo.DuracaoDias == 20, estudo.DuracaoDias);
Ok("data de conclusão preservada",
   levantamento.ConcluidaEm == new DateTime(2025, 3, 18), levantamento.ConcluidaEm);
Ok("checklist ficou na tarefa certa", repo.ListarChecklist(estudo.Id).Count == 3);
Ok("item marcado continua marcado",
   repo.ListarChecklist(estudo.Id).Count(i => i.Feito) == 1);
Ok("integrante desligado continua desligado",
   !repo.ListarMembros(incluirInativos: true).First(m => m.Nome == "Renata Alves").Ativo);
Ok("feriado veio", repo.ListarDiasSemTrabalho().Contains(new DateOnly(2025, 9, 7)));
Ok("preferência de tela veio", repo.LerConfig("cronograma.periodo") == "mes");
Ok("nome do escritório antigo NÃO veio — quem responde é o servidor",
   repo.LerConfig("escritorio.nome") == "");

Console.WriteLine("\n=== Tudo isso sobe para o servidor ===");
await esp.EnviarPendentesAsync();
Ok("servidor aceitou tudo", esp.Falhas.Count == 0, string.Join(" / ", esp.Falhas));
Ok("fila esvaziou", esp.Pendentes() == 0, esp.Pendentes());

Console.WriteLine("\n=== E chega em outra máquina ===");
var banco2 = new Banco(Path.Combine(pasta, "espelho2.db"));
using (var c = banco2.Abrir()) EsquemaEspelho.Criar(c);
var repo2 = new Repositorio(banco2);
await new Espelho(banco2, s1).BaixarTudoAsync();

Ok("os dois projetos chegaram", repo2.ListarProjetos().Count == 2);
Ok("as quatro tarefas chegaram", repo2.ListarTarefasDoQuadro().Count == 4);
Ok("os três contatos chegaram", repo2.ListarContatos().Count == 3);
var estudo2 = repo2.ListarTarefasDoQuadro()
                   .Select(t => repo2.ObterTarefa(t.Tarefa.Id)!)
                   .First(t => t.Titulo == "Estudo preliminar");
Ok("a dependência chegou intacta", estudo2.DependeDe == levantamento.Id);
Ok("o checklist chegou", repo2.ListarChecklist(estudo2.Id).Count == 3);

Console.WriteLine("\n=== Não importa duas vezes ===");
Ok("a segunda abertura não oferece importar de novo", !Importacao.PodeImportar(banco));
Ok("nem na outra máquina, que baixou a marca do servidor",
   !Importacao.PodeImportar(banco2));

File.Delete(antigoCaminho);
Directory.Delete(pasta, true);
Console.WriteLine();
Console.WriteLine(falhas.Count == 0 ? ">>> todos os casos passaram"
                                     : $">>> {falhas.Count} FALHAS: {string.Join(" | ", falhas)}");
