using Verao.App.ViewModels;
using Verao.Data;
using Verao.Data.Servidor;

// Conferência do cronômetro pelo caminho de verdade: iniciar, parar, olhar.
public static class Teste
{
    public static void Cronometro()
    {
        var caminho = Path.Combine(Path.GetTempPath(), $"gea-teste-tempo-{Guid.NewGuid():N}.db");
        var banco = new Banco(caminho);
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);

        var repo = new Repositorio(banco);
        repo.SemearSePrimeiraVez();

        var tarefa = repo.ListarTarefasDoQuadro()[0].Tarefa.Id;
        var usuario = Guid.Empty;

        var id = repo.IniciarTempo(tarefa, usuario);
        Console.WriteLine($"iniciado: {id}");

        var aberto = repo.ObterTempoAberto(usuario);
        Console.WriteLine($"aberto antes de parar: {aberto?.Registro.Id.ToString() ?? "nenhum"}");
        Console.WriteLine($"  inicio gravado: {aberto?.Registro.Inicio:o}");

        repo.PararTempo(id);

        var depois = repo.ObterTempoAberto(usuario);
        Console.WriteLine($"aberto depois de parar: {depois?.Registro.Id.ToString() ?? "nenhum"}");

        using (var con = banco.Abrir())
        using (var cmd = con.CreateCommand())
        {
            cmd.CommandText = "SELECT id, inicio, fim FROM registro_tempo;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
                Console.WriteLine($"  linha: {r.GetString(0)} | {r.GetString(1)} | {(r.IsDBNull(2) ? "NULL" : r.GetString(2))}");
        }

        // Uma linha como o servidor a devolve: o Postgres guarda instante e
        // responde em UTC, com "+00:00" no lugar do "-03:00" daqui.
        var comecou = DateTime.Now.AddHours(-2);
        var idBaixado = Guid.NewGuid();
        using (var con = banco.Abrir())
        using (var cmd = con.CreateCommand())
        {
            cmd.CommandText = """
                insert into registro_tempo (id, tarefa_id, usuario_id, inicio, fim, descricao, criado_em)
                values ($id, $t, $u, $inicio, NULL, '', $inicio);
                """;
            cmd.Parameters.AddWithValue("$id", idBaixado.ToString().ToUpperInvariant());
            cmd.Parameters.AddWithValue("$t", tarefa.ToString().ToUpperInvariant());
            cmd.Parameters.AddWithValue("$u", usuario.ToString().ToUpperInvariant());
            cmd.Parameters.AddWithValue("$inicio",
                comecou.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.ffffff+00:00"));
            cmd.ExecuteNonQuery();
        }

        repo.PararTempo(idBaixado);
        var aindaAberto = repo.ObterTempoAberto(usuario);
        Console.WriteLine($"linha vinda do servidor parou? {(aindaAberto is null ? "sim" : "NÃO")}");

        // Agora pelo caminho da tela: os mesmos comandos que os botões chamam.
        var vm = new TempoViewModel(repo);
        vm.TarefaEscolhida = vm.Tarefas.First();
        vm.IniciarCommand.Execute(null);
        Console.WriteLine($"tela rodando depois de iniciar: {vm.Rodando}");

        vm.PararCommand.Execute(null);
        Console.WriteLine($"tela rodando depois de parar:   {vm.Rodando}");
        Console.WriteLine($"lançamentos na lista: {vm.Registros.Count}, total {vm.TotalTexto}");
    }
}
