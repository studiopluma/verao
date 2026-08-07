using GEA.App.ViewModels;

var falhas = new List<string>();
void Ok(string caso, bool cond, object? det = null)
{
    Console.WriteLine($"  {(cond ? "ok   " : "FALHA")} {caso}{(det is null ? "" : "  -> " + det)}");
    if (!cond) falhas.Add(caso);
}

// A tela é o que importa aqui: o que a pessoa vê quando a internet cai.
var m = new MainViewModel();

Console.WriteLine("\n=== Começa sem faixa nenhuma ===");
Ok("nada aparece enquanto está tudo bem", !m.SemConexao);

Console.WriteLine("\n=== Caiu, sem nada pendente ===");
m.MostrarConexao(false, 0);
Ok("a faixa aparece", m.SemConexao);
Ok("diz que pode continuar trabalhando",
   m.RecadoConexao.Contains("continuar trabalhando"), m.RecadoConexao);
Ok("e que nada se perdeu", m.RecadoConexao.Contains("Nada foi perdido"));

Console.WriteLine("\n=== Continua caída enquanto o trabalho se acumula ===");
m.MostrarConexao(false, 1);
Ok("uma alteração, no singular", m.RecadoConexao.StartsWith("1 alteração está"), m.RecadoConexao);
Ok("a faixa não sumiu", m.SemConexao);

m.MostrarConexao(false, 7);
Ok("sete alterações, no plural", m.RecadoConexao.StartsWith("7 alterações estão"), m.RecadoConexao);
Ok("continua na tela", m.SemConexao);

Console.WriteLine("\n=== Só some quando a conexão volta ===");
m.MostrarConexao(true, 0);
Ok("a faixa sumiu", !m.SemConexao);

Console.WriteLine("\n=== E volta a aparecer se cair de novo ===");
m.MostrarConexao(false, 2);
Ok("apareceu outra vez", m.SemConexao);
Ok("com a contagem certa", m.RecadoConexao.StartsWith("2 alterações"), m.RecadoConexao);

Console.WriteLine();
Console.WriteLine(falhas.Count == 0 ? ">>> todos os casos passaram"
                                     : $">>> {falhas.Count} FALHAS: {string.Join(" | ", falhas)}");
