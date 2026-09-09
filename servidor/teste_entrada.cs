using Verao.App.ViewModels;
using Verao.Data.Servidor;

var falhas = new List<string>();
void Ok(string caso, bool cond, object? det = null)
{
    Console.WriteLine($"  {(cond ? "ok   " : "FALHA")} {caso}{(det is null ? "" : "  -> " + det)}");
    if (!cond) falhas.Add(caso);
}

var pasta = Path.Combine(Path.GetTempPath(), "gea-entrada-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(pasta);
var marca = Guid.NewGuid().ToString("N")[..8];
string Email(string q) => $"teste.gea.{marca}.{q}@exemplo-teste.com";
const string senha = "SenhaDeTeste123!";

EntradaViewModel Nova(Sessao s) => new(s);

Console.WriteLine("\n=== O formulário barra o que está errado antes de incomodar o servidor ===");
var s1 = new Sessao(guarda: new GuardaSessao(Path.Combine(pasta, "s1.dat")));
var vm = Nova(s1);

vm.Email = "nao-e-email"; vm.Senha = "x";
await vm.ConfirmarAsync();
Ok("recusa e-mail malformado", vm.Recado.Contains("e-mail"), vm.Recado);

vm.Email = Email("um"); vm.Senha = "";
await vm.ConfirmarAsync();
Ok("recusa senha vazia", vm.Recado.Contains("senha"), vm.Recado);

vm.Passo = PassoEntrada.Cadastrar;
vm.Email = Email("um"); vm.Senha = "curta"; vm.SenhaRepetida = "curta";
await vm.ConfirmarAsync();
Ok("recusa senha curta", vm.Recado.Contains("8 caracteres"), vm.Recado);

vm.Senha = senha; vm.SenhaRepetida = senha + "diferente";
await vm.ConfirmarAsync();
Ok("recusa senhas diferentes", vm.Recado.Contains("não são iguais"), vm.Recado);

Console.WriteLine("\n=== Cadastro leva ao passo do escritório ===");
var concluiu = 0;
vm.Concluiu += () => concluiu++;
vm.Senha = senha; vm.SenhaRepetida = senha;
await vm.ConfirmarAsync();
Ok("cadastrou sem recado de erro", vm.Recado == "", vm.Recado);
Ok("foi para o passo do escritório", vm.Passo == PassoEntrada.Escritorio);
Ok("ainda não avisou que terminou", concluiu == 0);
Ok("a senha não ficou no formulário", vm.Senha == "" && vm.SenhaRepetida == "");

Console.WriteLine("\n=== O escritório também é conferido ===");
await vm.ConfirmarAsync();
Ok("pede o nome de quem está entrando", vm.Recado.Contains("seu nome"), vm.Recado);
vm.NomeUsuario = "Mayckon Vares";
await vm.ConfirmarAsync();
Ok("pede o nome do escritório", vm.Recado.Contains("escritório"), vm.Recado);

vm.NomeEscritorio = "Escritório de Exemplo (teste)";
vm.Moeda = "BRL";
await vm.ConfirmarAsync();
Ok("criou o escritório", vm.Recado == "", vm.Recado);
Ok("avisou que terminou", concluiu == 1, concluiu);
Ok("a sessão sabe o escritório", s1.NomeEmpresa == "Escritório de Exemplo (teste)", s1.NomeEmpresa);
Ok("a sessão sabe quem é a pessoa", s1.NomeUsuario == "Mayckon Vares", s1.NomeUsuario);
Ok("quem cria é administrador", s1.EhAdministrador);

Console.WriteLine("\n=== Entrar de novo, digitando ===");
var s2 = new Sessao(guarda: new GuardaSessao(Path.Combine(pasta, "s2.dat")));
var vm2 = Nova(s2);
vm2.Email = Email("um"); vm2.Senha = "SenhaErrada999";
await vm2.ConfirmarAsync();
Ok("senha errada devolve recado, não exceção", vm2.Recado.Length > 0, vm2.Recado);

var terminou = false;
vm2.Concluiu += () => terminou = true;
vm2.Senha = senha;
await vm2.ConfirmarAsync();
Ok("entrou com a senha certa", vm2.Recado == "", vm2.Recado);
Ok("foi direto para o aplicativo", terminou);
Ok("não passou pelo escritório", vm2.Passo == PassoEntrada.Entrar);

Console.WriteLine("\n=== Abrir amanhã não pede senha ===");
var s3 = new Sessao(guarda: new GuardaSessao(Path.Combine(pasta, "s2.dat")));
var vm3 = Nova(s3);
Ok("retomou a sessão guardada", await vm3.TentarEntrarSozinhoAsync());
Ok("já sabe o escritório", s3.NomeEmpresa == "Escritório de Exemplo (teste)", s3.NomeEmpresa);

Console.WriteLine("\n=== Convite: a segunda pessoa do escritório ===");
var codigo = await s1.CriarConviteAsync(Email("dois"));
var s4 = new Sessao(guarda: new GuardaSessao(Path.Combine(pasta, "s4.dat")));
var vm4 = Nova(s4);
var entrou = false;
vm4.Concluiu += () => entrou = true;
vm4.Passo = PassoEntrada.Cadastrar;
vm4.Email = Email("dois"); vm4.Senha = senha; vm4.SenhaRepetida = senha;
await vm4.ConfirmarAsync();
Ok("colega cadastrou e caiu no escritório", vm4.Passo == PassoEntrada.Escritorio, vm4.Recado);

vm4.TemConvite = true;
vm4.NomeUsuario = "Beatriz Lima";
vm4.CodigoConvite = "codigo-que-nao-existe-nenhum";
await vm4.ConfirmarAsync();
Ok("código inventado é recusado", vm4.Recado.Length > 0 && !entrou, vm4.Recado);

vm4.CodigoConvite = codigo;
await vm4.ConfirmarAsync();
Ok("código de verdade entra", vm4.Recado == "", vm4.Recado);
Ok("colega chegou ao aplicativo", entrou);
Ok("mesmo escritório", s4.EmpresaId == s1.EmpresaId);
Ok("colega não é administrador", !s4.EhAdministrador);

Console.WriteLine("\n=== Sessão de quem saiu não volta sozinha ===");
s4.Sair();
var s5 = new Sessao(guarda: new GuardaSessao(Path.Combine(pasta, "s4.dat")));
Ok("depois de sair, pede login de novo", !await Nova(s5).TentarEntrarSozinhoAsync());

Directory.Delete(pasta, true);
Console.WriteLine();
Console.WriteLine(falhas.Count == 0 ? ">>> todos os casos passaram"
                                     : $">>> {falhas.Count} FALHAS: {string.Join(" | ", falhas)}");
