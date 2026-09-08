using Verao.Data.Servidor;

var falhas = new List<string>();
void Ok(string caso, bool cond, object? detalhe = null)
{
    Console.WriteLine($"  {(cond ? "ok   " : "FALHA")} {caso}" +
                      (detalhe is null ? "" : $"  -> {detalhe.ToString()?[..Math.Min(100, detalhe.ToString()!.Length)]}"));
    if (!cond) falhas.Add(caso);
}

async Task<string?> Recusa(Func<Task> acao)
{
    try { await acao(); return null; }
    catch (ErroServidor e) { return e.Message; }
}

var marca = Guid.NewGuid().ToString("N")[..6];
string Email(string s) => $"teste.gea.{s}.{marca}@exemplo-teste.com";
var senha = "SenhaDeTeste!" + marca;

// guarda em pasta temporária, para não mexer na sessão real da máquina
var pastaTemp = Path.Combine(Path.GetTempPath(), "gea-teste-" + marca);
Directory.CreateDirectory(pastaTemp);
GuardaSessao Guarda(string nome) => new(Path.Combine(pastaTemp, nome + ".dat"));

Console.WriteLine("=== Cadastro e criação de escritório ===");
var dono = new Sessao(guarda: Guarda("dono"));
await dono.CadastrarAsync(Email("dono"), senha);
Ok("cadastrou e autenticou", dono.Autenticado, dono.Usuario?.Email);
Ok("ainda não pertence a escritório nenhum", dono.PrecisaEscolherEscritorio);

var emp = await dono.CriarEscritorioAsync("Escritório de teste (teste)", "Dono Teste", "11222333000181");
Ok("escritório criado", dono.EmpresaId == emp);
Ok("nome do escritório veio junto", dono.NomeEmpresa == "Escritório de teste (teste)", dono.NomeEmpresa);
Ok("quem cria é administrador", dono.EhAdministrador);

Console.WriteLine("\n=== Gravar e ler ===");
await dono.EnviarAsync<object>(HttpMethod.Post, "/contato",
    new { empresa_id = emp, nome = "Cliente de teste", documento = "11144477735" });

var contatos = await dono.ObterAsync<List<Dictionary<string, object>>>("/contato?select=nome");
Ok("gravou e leu de volta", contatos is { Count: 1 }, contatos?.Count);

Console.WriteLine("\n=== Sessão guardada entre aberturas ===");
var retomada = new Sessao(guarda: Guarda("dono"));
var voltou = await retomada.TentarRetomarAsync();
Ok("retomou a sessão sem pedir senha", voltou && retomada.Autenticado);
Ok("retomou já sabendo o escritório", retomada.EmpresaId == emp, retomada.NomeEmpresa);

Console.WriteLine("\n=== Sair apaga a credencial guardada ===");
retomada.Sair();
var depoisDeSair = new Sessao(guarda: Guarda("dono"));
Ok("depois de sair não retoma mais", !await depoisDeSair.TentarRetomarAsync());

Console.WriteLine("\n=== Erros traduzidos ===");
var semSessao = new Sessao(guarda: Guarda("vazio"));
var e1 = await Recusa(() => semSessao.ObterAsync<object>("/contato"));
Ok("sem login avisa em português", e1 is not null && e1.Contains("entrar"), e1);

var errado = new Sessao(guarda: Guarda("errado"));
var e2 = await Recusa(() => errado.EntrarAsync(Email("dono"), "senha-errada"));
Ok("senha errada avisa em português", e2 == "E-mail ou senha incorretos.", e2);

var repetido = new Sessao(guarda: Guarda("repetido"));
var e3 = await Recusa(() => repetido.CadastrarAsync(Email("dono"), senha));
Ok("e-mail já usado avisa em português", e3 is not null && e3.Contains("Já existe"), e3);

Console.WriteLine("\n=== Convite ponta a ponta ===");
var dono2 = new Sessao(guarda: Guarda("dono2"));
await dono2.EntrarAsync(Email("dono"), senha);
var codigo = await dono2.CriarConviteAsync(Email("convidado"));
Ok("convite gerado", codigo.Length == 64, codigo.Length);

var convidado = new Sessao(guarda: Guarda("convidado"));
await convidado.CadastrarAsync(Email("convidado"), senha);
var empDoConvidado = await convidado.AceitarConviteAsync(codigo, "Convidado Teste");
Ok("convidado entrou no escritório certo", empDoConvidado == emp);
Ok("convidado não é administrador", !convidado.EhAdministrador);

var vistos = await convidado.ObterAsync<List<Dictionary<string, object>>>("/contato?select=nome");
Ok("convidado enxerga os dados do escritório", vistos is { Count: 1 });

Console.WriteLine("\n=== Isolamento entre escritórios, pelo código do app ===");
var rival = new Sessao(guarda: Guarda("rival"));
await rival.CadastrarAsync(Email("rival"), senha);
await rival.CriarEscritorioAsync("Escritório rival (teste)", "Rival");

var vistosRival = await rival.ObterAsync<List<Dictionary<string, object>>>("/contato?select=nome");
Ok("rival não enxerga contato alheio", vistosRival is { Count: 0 }, vistosRival?.Count);

var e4 = await Recusa(() => rival.EnviarAsync<object>(HttpMethod.Post, "/contato",
    new { empresa_id = emp, nome = "plantado" }));
Ok("rival não planta dado no escritório alheio", e4 is not null, e4);

Directory.Delete(pastaTemp, true);
Console.WriteLine();
Console.WriteLine(falhas.Count == 0 ? ">>> todos os casos passaram" : $">>> {falhas.Count} FALHAS: {string.Join(", ", falhas)}");
