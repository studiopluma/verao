using Verao.App.ViewModels;
using Verao.Data;
using Verao.Data.Servidor;

var falhas = new List<string>();
void Ok(string caso, bool cond, object? det = null)
{
    Console.WriteLine($"  {(cond ? "ok   " : "FALHA")} {caso}{(det is null ? "" : "  -> " + det)}");
    if (!cond) falhas.Add(caso);
}

var pasta = Path.Combine(Path.GetTempPath(), "gea-cfg-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(pasta);
var marca = Guid.NewGuid().ToString("N")[..8];
string Email(string q) => $"teste.gea.{marca}.{q}@exemplo-teste.com";
const string senha = "SenhaDeTeste123!";

// --- administrador com escritório ---
var sAdm = new Sessao(guarda: new GuardaSessao(Path.Combine(pasta, "adm.dat")));
await sAdm.CadastrarAsync(Email("adm"), senha);
await sAdm.CriarEscritorioAsync("Escritório de Exemplo (teste)", "Mayckon Vares", "11222333000181", "BRL");

Console.WriteLine("\n=== A tela chega preenchida com o que já existe ===");
var cfg = new ConfiguracoesViewModel(sAdm);
await cfg.CarregarAsync();
Ok("nome do escritório", cfg.Nome == "Escritório de Exemplo (teste)", cfg.Nome);
Ok("CNPJ informado no cadastro", cfg.Cnpj == "11222333000181", cfg.Cnpj);
Ok("moeda escolhida no cadastro", cfg.Moeda == "BRL", cfg.Moeda);
Ok("nome de quem está usando", cfg.NomeUsuario == "Mayckon Vares", cfg.NomeUsuario);
Ok("e-mail de acesso", cfg.EmailUsuario == Email("adm"), cfg.EmailUsuario);
Ok("administrador pode editar o escritório", cfg.PodeEditarEscritorio);

Console.WriteLine("\n=== Gravar e reler ===");
cfg.Nome = "";
await cfg.SalvarAsync();
Ok("recusa escritório sem nome", cfg.Recado.Contains("nome"), cfg.Recado);

cfg.Nome = "Escritório de Exemplo e Urbanismo (teste)";
cfg.Telefone = "(11) 3333-4444";
cfg.Cep = "01310-100";
cfg.Logradouro = "Avenida Paulista";
cfg.Numero = "1000";
cfg.Cidade = "São Paulo";
cfg.Uf = "sp";
cfg.Moeda = "USD";
await cfg.SalvarAsync();
Ok("gravou sem erro", cfg.Recado == "Salvo.", cfg.Recado);

var relido = new ConfiguracoesViewModel(sAdm);
await relido.CarregarAsync();
Ok("nome novo voltou do servidor", relido.Nome == "Escritório de Exemplo e Urbanismo (teste)", relido.Nome);
Ok("endereço voltou do servidor", relido.Logradouro == "Avenida Paulista", relido.Logradouro);
Ok("UF gravada em maiúsculas", relido.Uf == "SP", relido.Uf);
Ok("moeda trocada", relido.Moeda == "USD", relido.Moeda);

Console.WriteLine("\n=== Convite pela tela de Equipe ===");
var banco = new Banco(Path.Combine(pasta, "espelho.db"));
using (var c = banco.Abrir()) EsquemaEspelho.Criar(c);
var repo = new Repositorio(banco);
await new Espelho(banco, sAdm).BaixarTudoAsync();

var equipe = new EquipeViewModel(repo, null, sAdm);
Ok("administrador vê o botão de convidar", equipe.PodeConvidar);

equipe.EmailConvite = "isto-nao-e-email";
await equipe.GerarConviteAsync();
Ok("recusa e-mail malformado sem chamar o servidor",
   equipe.RecadoConvite.Contains("e-mail") && !equipe.TemCodigo, equipe.RecadoConvite);

equipe.EmailConvite = Email("colega");
await equipe.GerarConviteAsync();
Ok("gerou o código", equipe.TemCodigo && equipe.RecadoConvite == "", equipe.RecadoConvite);
Ok("código longo o bastante para não se adivinhar", equipe.CodigoConvite.Length >= 48,
   equipe.CodigoConvite.Length);

Console.WriteLine("\n=== O convidado entra e vira colega, não administrador ===");
var sCol = new Sessao(guarda: new GuardaSessao(Path.Combine(pasta, "col.dat")));
await sCol.CadastrarAsync(Email("colega"), senha);
await sCol.AceitarConviteAsync(equipe.CodigoConvite, "Beatriz Lima");
Ok("entrou no mesmo escritório", sCol.EmpresaId == sAdm.EmpresaId);
Ok("não é administrador", !sCol.EhAdministrador);

Console.WriteLine("\n=== Quem não administra vê tudo, mas não muda o escritório ===");
var cfgCol = new ConfiguracoesViewModel(sCol);
await cfgCol.CarregarAsync();
Ok("enxerga os dados do escritório", cfgCol.Nome == "Escritório de Exemplo e Urbanismo (teste)", cfgCol.Nome);
Ok("a tela não oferece edição", !cfgCol.PodeEditarEscritorio);

cfgCol.Nome = "Escritório sequestrado";
cfgCol.NomeUsuario = "Beatriz Lima Souza";
await cfgCol.SalvarAsync();
Ok("gravar não dá erro — só o próprio nome vai", cfgCol.Recado == "Salvo.", cfgCol.Recado);

var conferindo = new ConfiguracoesViewModel(sAdm);
await conferindo.CarregarAsync();
Ok("o escritório continua com o nome do administrador",
   conferindo.Nome == "Escritório de Exemplo e Urbanismo (teste)", conferindo.Nome);

var colRelido = new ConfiguracoesViewModel(sCol);
await colRelido.CarregarAsync();
Ok("mas o próprio nome mudou", colRelido.NomeUsuario == "Beatriz Lima Souza", colRelido.NomeUsuario);

Console.WriteLine("\n=== E também não consegue convidar ===");
var bancoCol = new Banco(Path.Combine(pasta, "espelho-col.db"));
using (var c = bancoCol.Abrir()) EsquemaEspelho.Criar(c);
var equipeCol = new EquipeViewModel(new Repositorio(bancoCol), null, sCol);
Ok("a tela não mostra o botão de convidar", !equipeCol.PodeConvidar);

equipeCol.EmailConvite = Email("intruso");
await equipeCol.GerarConviteAsync();
Ok("e o servidor recusa mesmo assim",
   !equipeCol.TemCodigo && equipeCol.RecadoConvite.Length > 0, equipeCol.RecadoConvite);

Console.WriteLine("\n=== Sair limpa a sessão ===");
cfg.Sair();
Ok("a sessão deixou de estar autenticada", !sAdm.Autenticado);
var voltando = new Sessao(guarda: new GuardaSessao(Path.Combine(pasta, "adm.dat")));
Ok("e não volta sozinha", !await voltando.TentarRetomarAsync());

Directory.Delete(pasta, true);
Console.WriteLine();
Console.WriteLine(falhas.Count == 0 ? ">>> todos os casos passaram"
                                     : $">>> {falhas.Count} FALHAS: {string.Join(" | ", falhas)}");
