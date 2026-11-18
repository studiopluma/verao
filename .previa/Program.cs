using System.IO.Compression;
using System.Text.RegularExpressions;
using Verao.Core.Geracao;
using Verao.Core.Importacao;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Verao.App.ViewModels;
using Verao.App.Views;
using Verao.Core;
using Verao.Core.Modelos;
using Verao.App;
using Verao.Data;
using Verao.Data.Servidor;

if (args.Contains("recusa"))
{
    // Pacote B: o servidor recusa de vez, o app desfaz, avisa e segue (ver TesteRecusa.cs).
    Environment.ExitCode = await TesteRecusa.RodarAsync() ? 0 : 1;
    return;
}

if (args.Contains("teste"))
{
    Teste.Cronometro();
    return;
}


// Banco descartável, com o mesmo formato do espelho — nunca o do escritório.
var caminho = Path.Combine(Path.GetTempPath(), $"gea-previa-{Guid.NewGuid():N}.db");
var banco = new Banco(caminho);
using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);

var repo = new Repositorio(banco);
repo.SemearSePrimeiraVez();

AppBuilder.Configure<Verao.App.App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();

// As capturas ficam ao lado do programa, não dentro de "bin": é lá que quem
// for olhar vai procurar, e o que fica em "bin" some no primeiro "dotnet
// clean" — junto com a prova de que a tela foi conferida.
var raiz = AppContext.BaseDirectory;
while (raiz is not null && !File.Exists(Path.Combine(raiz, "Previa.csproj")))
    raiz = Path.GetDirectoryName(raiz.TrimEnd(Path.DirectorySeparatorChar));

var pasta = Path.Combine(raiz ?? AppContext.BaseDirectory, "capturas");
Directory.CreateDirectory(pasta);

if (args.Contains("template"))
{
    Template();
    TarefaAnteriorComboAbre();
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("cronograma"))
{
    Cronograma(args.Contains("depois") ? "depois" : "antes");
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("equipe"))
{
    Equipe();
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("salario"))
{
    Salario();
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("hora-extra-teste"))
{
    var membroId = repo.CriarMembro("Testa Hora Extra", "TH");
    var usuarioId = Guid.NewGuid();
    using (var con = banco.Abrir())
    using (var cmd = con.CreateCommand())
    {
        cmd.CommandText = "update membro set usuario_id = $u where id = $id;";
        cmd.Parameters.AddWithValue("$u", usuarioId.ToString());
        cmd.Parameters.AddWithValue("$id", membroId.ToString());
        cmd.ExecuteNonQuery();
    }

    var linhaId = repo.AdicionarLinhaProdutividade("Testa Hora Extra", membroId);
    var linha = repo.ListarProdutividade().First(l => l.Id == linhaId);
    linha.RemuneracaoPorHora = true;
    linha.JornadaHorasDia = 4;
    linha.ValorHoraPresencial = 10;
    linha.ValorHoraRemoto = 5;
    linha.MultiplicadorHoraExtra = 2;
    repo.SalvarLinhaProdutividade(linha);

    var tarefaId = repo.ListarTarefasDoQuadro()[0].Tarefa.Id;

    // Dia 1: 3h presencial (fica devendo 1h pro dia seguinte). Esperado: 30.
    // Datas fixas (segunda, terça e quarta): hora extra agora depende do dia da semana.
    var dia1 = new DateTime(2026, 9, 7);
    repo.LancarTempo(tarefaId, usuarioId, dia1.AddHours(9), dia1.AddHours(12), presencial: true);

    // Dia 2: 6h presencial (jornada 4h + 1h de dívida = 5h normal, 1h extra). Esperado: 5*10 + 1*10*2 = 70.
    var dia2 = new DateTime(2026, 9, 8);
    repo.LancarTempo(tarefaId, usuarioId, dia2.AddHours(9), dia2.AddHours(15), presencial: true);

    // Dia 3: 2h remoto (sem dívida, dentro da jornada). Esperado: 2*5 = 10.
    var dia3 = new DateTime(2026, 9, 9);
    repo.LancarTempo(tarefaId, usuarioId, dia3.AddHours(9), dia3.AddHours(11), presencial: false);

    var total = repo.CalcularAReceberDesde(membroId, null);
    Console.WriteLine($"Total calculado: {total} (esperado: 110)");

    // Dia misto: 3h presencial + 3h remoto no mesmo dia, jornada 4h sem dívida.
    // 3h presencial entram como normal (30); sobra 1h de jornada; a próxima
    // 1h de remoto é normal (5); as 2h restantes de remoto são extra (2*5*2=20).
    // Esperado deste dia: 30 + 5 + 20 = 55.
    var membroId2 = repo.CriarMembro("Dia Misto", "DM");
    var usuarioId2 = Guid.NewGuid();
    using (var con = banco.Abrir())
    using (var cmd = con.CreateCommand())
    {
        cmd.CommandText = "update membro set usuario_id = $u where id = $id;";
        cmd.Parameters.AddWithValue("$u", usuarioId2.ToString());
        cmd.Parameters.AddWithValue("$id", membroId2.ToString());
        cmd.ExecuteNonQuery();
    }
    var linhaId2 = repo.AdicionarLinhaProdutividade("Dia Misto", membroId2);
    var linha2 = repo.ListarProdutividade().First(l => l.Id == linhaId2);
    linha2.RemuneracaoPorHora = true;
    linha2.JornadaHorasDia = 4;
    linha2.ValorHoraPresencial = 10;
    linha2.ValorHoraRemoto = 5;
    linha2.MultiplicadorHoraExtra = 2;
    repo.SalvarLinhaProdutividade(linha2);

    var diaM = new DateTime(2026, 9, 7);
    repo.LancarTempo(tarefaId, usuarioId2, diaM.AddHours(8), diaM.AddHours(11), presencial: true);   // 3h presencial
    repo.LancarTempo(tarefaId, usuarioId2, diaM.AddHours(13), diaM.AddHours(16), presencial: false); // 3h remoto

    var total2 = repo.CalcularAReceberDesde(membroId2, null);
    Console.WriteLine($"Total dia misto: {total2} (esperado: 55)");
    return;
}

if (args.Contains("membro-removido"))
{
    var membroId = repo.CriarMembro("Sai da Equipe", "SE", "sai@escritorio.com");
    var linhaId = repo.AdicionarLinhaProdutividade("Sai da Equipe", membroId);

    Console.WriteLine($"Antes de remover: {repo.ListarProdutividade().Count(l => l.Id == linhaId)} linha (esperado: 1)");

    repo.ExcluirMembro(membroId);
    repo.SincronizarProdutividadeComEquipe();

    Console.WriteLine($"Depois de remover + sincronizar: {repo.ListarProdutividade().Count(l => l.Id == linhaId)} linha (esperado: 0)");

    // O caso que faltava: desligar (não excluir) e nunca clicar "voltar" —
    // é o "botão Desligado" dentro da ficha, sem passar pelo Voltar().
    var outroId = repo.CriarMembro("Desligado Sem Voltar", "DV", "dv@escritorio.com");
    repo.AdicionarLinhaProdutividade("Desligado Sem Voltar", outroId);
    repo.SincronizarProdutividadeComEquipe();
    Console.WriteLine($"Ativo, antes de desligar: {repo.ListarProdutividade().Count(l => l.MembroId == outroId)} linha (esperado: 1)");

    var avisos = 0;
    var membroVm = new MembroViewModel(repo.ObterMembro(outroId)!, repo, sessao: null, aoAtivoMudar: () => avisos++);
    membroVm.Ativo = false;   // simula clicar "Desligado" e sair sem clicar "voltar"
    repo.SincronizarProdutividadeComEquipe();

    Console.WriteLine($"Avisos disparados ao desligar: {avisos} (esperado: 1)");
    Console.WriteLine($"Depois de desligar + sincronizar, sem clicar voltar: {repo.ListarProdutividade().Count(l => l.MembroId == outroId)} linha (esperado: 0)");
    return;
}

if (args.Contains("pix-teste"))
{
    // Confere o CRC16 contra um exemplo publicado (não gerado por este
    // código), e imprime o payload para cada formato comum de chave — é o
    // jeito de olhar o BR Code campo a campo sem precisar escanear.
    var metodo = typeof(Verao.App.Pix).GetMethod("Crc16",
        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
    var exemplo = "00020126580014br.gov.bcb.pix0136123e4567-e12b-12d1-a456-4266554400005204000053039865802BR5913Fulano de Tal6008BRASILIA62070503***6304";
    Console.WriteLine($"CRC do exemplo de referência: {metodo.Invoke(null, [exemplo])} (esperado 1D3D)");
    Console.WriteLine();

    Console.WriteLine("E-mail             : " + Verao.App.Pix.GerarPayload("ana@escritorio.com", "E-mail", "Ana Beatriz Souza", "Sao Paulo", 1080));
    Console.WriteLine("CPF                : " + Verao.App.Pix.GerarPayload("123.456.789-00", "CPF/CNPJ", "Ana Beatriz Souza", "Sao Paulo", 1080));
    Console.WriteLine("Celular c/ +55     : " + Verao.App.Pix.GerarPayload("+55 (11) 91234-5678", "Celular", "Ana Beatriz Souza", "Sao Paulo", 1080));
    Console.WriteLine("Celular sem +55    : " + Verao.App.Pix.GerarPayload("(11) 91234-5678", "Celular", "Ana Beatriz Souza", "Sao Paulo", 1080));
    Console.WriteLine("Celular só dígitos : " + Verao.App.Pix.GerarPayload("11912345678", "Celular", "Ana Beatriz Souza", "Sao Paulo", 1080));
    Console.WriteLine("Aleatória          : " + Verao.App.Pix.GerarPayload("123e4567-e12b-12d1-a456-426655440000", "Aleatória", "Ana Beatriz Souza", "Sao Paulo", 1080));
    return;
}

if (args.Contains("arquivos"))
{
    // Troca a pasta de configuração por uma dentro do %TEMP% desta prévia —
    // nunca a de verdade (%APPDATA%\Verao), que é a escolha de quem estiver
    // usando o aplicativo nesta máquina.
    var pastaConfigPrevia = Path.Combine(Path.GetTempPath(), $"gea-previa-config-{Guid.NewGuid():N}");
    Directory.CreateDirectory(pastaConfigPrevia);
    typeof(ArquivosViewModel).GetField("PastaConfiguracao", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
        .SetValue(null, pastaConfigPrevia);

    Capturar("arquivos-sem-pasta", new ArquivosView { DataContext = new ArquivosViewModel(repo) });

    // Pastas de verdade em disco, dentro do %TEMP% — o caminho de verdade
    // (ler diretório, abrir arquivo), não uma lista fingida: é assim que se
    // pega o defeito que um teste fingido esconderia.
    var raizPrevia = Path.Combine(Path.GetTempPath(), $"gea-previa-arquivos-{Guid.NewGuid():N}");
    Directory.CreateDirectory(Path.Combine(raizPrevia, "Casa Beira-Mar"));
    Directory.CreateDirectory(Path.Combine(raizPrevia, "Reforma Loja Centro"));
    File.WriteAllText(Path.Combine(raizPrevia, "Contrato modelo.docx"), "");

    var navegando = new ArquivosViewModel(repo);
    navegando.DefinirRaizLocal(raizPrevia);
    Capturar("arquivos-navegando", new ArquivosView { DataContext = navegando });

    navegando.AbrirPasta(Path.Combine(raizPrevia, "Casa Beira-Mar"));
    Capturar("arquivos-pasta-vazia", new ArquivosView { DataContext = navegando });

    Console.WriteLine($"Raiz lida de volta por outra instância: {ArquivosViewModel.LerRaizLocal(Guid.Empty) == raizPrevia} (esperado: True)");

    // Criar a pasta do projeto — o caminho de verdade que EdicaoProjetoViewModel usa.
    var idProjetoTeste = repo.CriarProjeto("Ateliê Novo Horizonte");
    var edicao = new EdicaoProjetoViewModel(repo.ObterProjeto(idProjetoTeste)!, repo, () => { });
    edicao.CriarPastaDoProjeto();
    Console.WriteLine($"Pasta do projeto criada: {Directory.Exists(Path.Combine(raizPrevia, "Ateliê Novo Horizonte"))} (esperado: True)");
    Console.WriteLine($"Recado (esperado vazio): \"{edicao.RecadoDrive}\"");

    // Duas contas diferentes na mesma máquina não podem herdar a pasta uma
    // da outra — era exatamente o defeito relatado: logar num escritório
    // diferente reaproveitava a pasta de quem usou o Verão ali antes.
    var propriedadeEmpresaId = typeof(Sessao).GetProperty(nameof(Sessao.EmpresaId),
        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
    var sessaoEscritorioA = new Sessao();
    propriedadeEmpresaId.SetValue(sessaoEscritorioA, Guid.NewGuid());
    var sessaoEscritorioB = new Sessao();
    propriedadeEmpresaId.SetValue(sessaoEscritorioB, Guid.NewGuid());

    var raizA = Path.Combine(Path.GetTempPath(), $"gea-previa-empresa-a-{Guid.NewGuid():N}");
    var raizB = Path.Combine(Path.GetTempPath(), $"gea-previa-empresa-b-{Guid.NewGuid():N}");
    Directory.CreateDirectory(raizA);
    Directory.CreateDirectory(raizB);

    new ArquivosViewModel(repo, sessaoEscritorioA).DefinirRaizLocal(raizA);
    new ArquivosViewModel(repo, sessaoEscritorioB).DefinirRaizLocal(raizB);

    var raizLidaDeA = new ArquivosViewModel(repo, sessaoEscritorioA).RaizLocal;
    var raizLidaDeB = new ArquivosViewModel(repo, sessaoEscritorioB).RaizLocal;
    Console.WriteLine($"Escritório A manteve a própria pasta: {raizLidaDeA == raizA} (esperado: True)");
    Console.WriteLine($"Escritório B manteve a própria pasta: {raizLidaDeB == raizB} (esperado: True)");
    Console.WriteLine($"As duas pastas são diferentes: {raizLidaDeA != raizLidaDeB} (esperado: True)");

    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("templates-projeto"))
{
    var projetoId = repo.CriarProjeto("Casa Beira-Mar");

    var modeloAId = repo.CriarModelo("Residencial padrão");
    repo.CriarTarefaDoModelo(modeloAId, "Levantamento do terreno");
    repo.CriarTarefaDoModelo(modeloAId, "Estudo preliminar");

    var modeloBId = repo.CriarModelo("Projeto de interiores");
    repo.CriarTarefaDoModelo(modeloBId, "Moodboard");
    repo.CriarTarefaDoModelo(modeloBId, "Especificação de mobiliário");

    var projetos = new ProjetosViewModel(repo);
    projetos.Abrir(projetos.Projetos.First(p => p.Id == projetoId));

    Capturar("templates-projeto-nenhum-aplicado", new ProjetosView { DataContext = projetos });

    // Marca os dois: as tarefas dos dois devem aparecer no quadro.
    projetos.Edicao!.Modelos.First(m => m.Id == modeloAId).Aplicado = true;
    projetos.Edicao!.Modelos.First(m => m.Id == modeloBId).Aplicado = true;
    Capturar("templates-projeto-dois-aplicados", new ProjetosView { DataContext = projetos });

    var tarefasDoProjeto = repo.ListarTarefasParaCronograma().Where(t => t.ProjetoId == projetoId).ToList();
    Console.WriteLine($"Tarefas no projeto depois de aplicar os dois: {tarefasDoProjeto.Count} (esperado: 4)");

    // Desmarca o A sem ninguém ter mexido no tempo: deve sumir sem aviso de recusa.
    projetos.Edicao!.Modelos.First(m => m.Id == modeloAId).Aplicado = false;
    var depoisDeDesligarA = repo.ListarTarefasParaCronograma().Where(t => t.ProjetoId == projetoId).ToList();
    Console.WriteLine($"Depois de desligar A (sem tempo registrado): {depoisDeDesligarA.Count} tarefas (esperado: 2), recado: {projetos.Edicao!.RecadoModelo}");

    // Registra tempo numa tarefa do B, e tenta desligar o B: tem que recusar.
    var tarefaB = depoisDeDesligarA.First();
    repo.LancarTempo(tarefaB.Id, Guid.Empty, DateTime.Now.AddHours(-1), DateTime.Now, "");
    var modeloBItem = projetos.Edicao!.Modelos.First(m => m.Id == modeloBId);
    modeloBItem.Aplicado = false;
    Console.WriteLine($"Depois de tentar desligar B (com tempo registrado): caixa continua marcada = {modeloBItem.Aplicado} (esperado: True)");
    Console.WriteLine($"Recado: {projetos.Edicao!.RecadoModelo}");
    Capturar("templates-projeto-recusa-com-tempo", new ProjetosView { DataContext = projetos });

    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("custofixo"))
{
    var ana = repo.CriarMembro("Ana Ligada", "AL");
    var linhaAnaId = repo.AdicionarLinhaProdutividade("Ana Ligada", ana);
    var linhaAna = repo.ListarProdutividade().First(l => l.Id == linhaAnaId);
    linhaAna.RemuneracaoPorHora = true;
    linhaAna.ValorHoraPresencial = 45;
    linhaAna.ValorHoraRemoto = 35;
    linhaAna.MultiplicadorHoraExtra = 1.5;
    repo.SalvarLinhaProdutividade(linhaAna);

    var soltaId = repo.AdicionarLinhaProdutividade("Ex-Funcionário Sem Vínculo", membroId: null);

    repo.SincronizarProdutividadeComEquipe();

    Capturar("custofixo-produtividade",
        new CustoFixoView { DataContext = new CustoFixoViewModel(repo) });
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("nav"))
{
    // A barra lateral: grupos como forma única, com uma folha selecionada.
    var m = new MainViewModel(repo);
    var j = new MainWindow { DataContext = m, Width = 1280, Height = 1000 };
    j.Show();
    m.SelectedSection = m.Sections.First(s => s.Title == "Tarefas");
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    j.CaptureRenderedFrame()?.Save(Path.Combine(pasta, "nav.png"), new PngBitmapEncoderOptions());

    // A última folha de cada grupo e o item solto encostam nos cantos do
    // cartão: o destaque deles precisa acompanhar a curva.
    m.SelectedSection = m.Sections.First(s => s.Title == "Tempo");
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    j.CaptureRenderedFrame()?.Save(Path.Combine(pasta, "nav-ultima-folha.png"), new PngBitmapEncoderOptions());

    // Cabe sem rolagem? O conteúdo da lista contra a área visível dela.
    var rolagem = j.GetVisualDescendants().OfType<ListBox>().First(l => l.Classes.Contains("nav"))
        .GetVisualDescendants().OfType<ScrollViewer>().First();
    Console.WriteLine($"lista: conteúdo {rolagem.Extent.Height:0} px, área visível {rolagem.Viewport.Height:0} px " +
                      $"=> {(rolagem.Extent.Height <= rolagem.Viewport.Height + 0.5 ? "cabe, sem rolagem" : "ROLA")}");

    // Clicar num cabeçalho não pode mudar de tela.
    var antes = m.SelectedSection;
    m.SelectedSection = m.Sections.First(s => s.EhCabecalho);
    Console.WriteLine($"cabeçalho clicado: tela continua '{m.SelectedSection?.Title}' (era '{antes?.Title}')");
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("foco"))
{
    // O que o sincronismo faz no meio da digitação, pelo caminho de verdade:
    // a janela principal, o foco dentro de um campo, e a recarga geral.
    repo.CriarLancamento(new Lancamento
    {
        Tipo = TipoLancamento.Entrada, Valor = 100, Descricao = "Linha A",
        NomeContraparte = "Cliente A", BancoOrigem = "Itaú", DataTransacao = DateTime.Today
    });
    repo.CriarLancamento(new Lancamento
    {
        Tipo = TipoLancamento.Saida, Valor = 50, Descricao = "Linha B",
        NomeContraparte = "Fornecedor B", BancoOrigem = "Nubank", DataTransacao = DateTime.Today
    });

    var modelo = new MainViewModel(repo);
    var janela = new MainWindow { DataContext = modelo, Width = 1280, Height = 820 };
    janela.Show();
    modelo.SelectedSection = modelo.Sections.First(s => s.Title == "Entradas/Saídas");
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    janela.CaptureRenderedFrame();

    TextBox? Campo() => janela.GetVisualDescendants().OfType<TextBox>()
        .FirstOrDefault(t => t.Text == "Linha A");

    void Foca(TextBox c)
    {
        janela.Activate();
        c.Focus();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    var campo = Campo();
    if (campo is null) { Console.WriteLine("Não achei o campo 'Linha A' na tela."); return; }

    Foca(campo);
    Console.WriteLine($"cursor no campo? {(janela.FocusManager?.GetFocusedElement() == campo ? "sim" : "NÃO")}");
    Console.WriteLine($"janela enxerga cursor em campo de texto? {janela.CampoDeTextoTemCursor()}");

    // 1) Como era: sem a proteção, a recarga apaga e recria o campo.
    var protecao = modelo.CampoDeTextoComCursor;
    modelo.CampoDeTextoComCursor = null;
    modelo.RecarregarTudo();
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    Console.WriteLine($"[sem proteção] mesmo campo continua na tela? {(ReferenceEquals(Campo(), campo) ? "sim" : "NÃO (foi recriado)")}");

    // 2) Como ficou: a recarga espera enquanto há cursor no campo.
    modelo.CampoDeTextoComCursor = protecao;
    campo = Campo()!;
    Foca(campo);
    modelo.RecarregarTudo();
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    Console.WriteLine($"[com proteção] mesmo campo continua na tela? {(ReferenceEquals(Campo(), campo) ? "sim" : "NÃO")}");
    Console.WriteLine($"[com proteção] cursor ainda nele? {(janela.FocusManager?.GetFocusedElement() == campo ? "sim" : "NÃO")}");

    // 3) Ao sair do campo, a atualização que esperou é aplicada.
    var botao = janela.GetVisualDescendants().OfType<Button>()
        .First(b => b.Focusable && b.IsEffectivelyVisible && b.IsEnabled);
    botao.Focus();
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    Avalonia.Threading.Dispatcher.UIThread.RunJobs(Avalonia.Threading.DispatcherPriority.Background);
    Console.WriteLine($"cursor depois de sair: {janela.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nenhum"}");
    Console.WriteLine($"[ao sair] atualização aplicada (campo novo)? {(ReferenceEquals(Campo(), campo) ? "NÃO" : "sim")}");

    // 4) Dois minutos depois da última tecla: grava como Enter e solta o cursor.
    var agora = DateTime.UtcNow;
    janela.Relogio = () => agora;

    campo = Campo()!;
    Foca(campo);
    janela.KeyTextInput("!");   // digitar pelo caminho de verdade
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    Console.WriteLine($"digitou? texto agora: '{campo.Text}'");

    agora += TimeSpan.FromSeconds(90);
    janela.VerificarCampoParado();
    Console.WriteLine($"[1min30 parado] cursor continua no campo? {(janela.FocusManager?.GetFocusedElement() == campo ? "sim" : "NÃO")}");

    janela.KeyTextInput("?");   // voltou a digitar: o prazo recomeça
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    agora += TimeSpan.FromSeconds(90);
    janela.VerificarCampoParado();
    Console.WriteLine($"[3min no total, 1min30 desde a última tecla] cursor continua? {(janela.FocusManager?.GetFocusedElement() == campo ? "sim" : "NÃO")}");

    var digitado = campo.Text;
    agora += TimeSpan.FromSeconds(31);
    janela.VerificarCampoParado();
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    Avalonia.Threading.Dispatcher.UIThread.RunJobs(Avalonia.Threading.DispatcherPriority.Background);
    Console.WriteLine($"[2min01 desde a última tecla] cursor saiu? {(janela.FocusManager?.GetFocusedElement() is TextBox ? "NÃO" : "sim")}");
    Console.WriteLine($"gravou no banco o que estava no campo ('{digitado}')? {repo.ListarLancamentos().Any(l => l.Descricao == digitado)}");
    return;
}

if (args.Contains("entradas"))
{
    // Um mês de movimento, para os gráficos terem o que mostrar. Datas fixas em
    // setembro de 2026: sem nada no mês de hoje, a tela abre no mês do
    // lançamento mais recente — o mesmo que acontece com o histórico importado.
    var casa = repo.CriarCategoriaDeLancamento("Casa");
    var equipe = repo.CriarCategoriaDeLancamento("Equipe");
    var material = repo.CriarCategoriaDeLancamento("Material");
    var marcenaria = repo.CriarCategoriaDeLancamento("Marcenaria");

    var sorte = new Random(42);
    (string Nome, string Descricao, Guid? Categoria)[] gastos =
    [
        ("Marisete Mattede", "Babá", casa), ("Thayene Martins", "Faxina", casa),
        ("Vital Gás", "Gás", casa), ("Mercado Livre", "Material", material),
        ("iFood", "Almoço", null), ("Thiago Barbosa", "Horas de setembro", equipe),
        ("Arte Nobre", "Marcenaria", marcenaria)
    ];

    for (var dia = 1; dia <= 30; dia++)
    {
        var data = new DateTime(2026, 9, dia);

        if (sorte.NextDouble() < 0.7)
        {
            var g = gastos[sorte.Next(gastos.Length)];
            repo.CriarLancamento(new Lancamento
            {
                Tipo = TipoLancamento.Saida, Valor = Math.Round(40 + sorte.NextDouble() * 1400, 2),
                Descricao = g.Descricao, NomeContraparte = g.Nome, BancoOrigem = "Itaú",
                DataTransacao = data, CategoriaId = g.Categoria
            });
        }

        if (sorte.NextDouble() < 0.22)
            repo.CriarLancamento(new Lancamento
            {
                Tipo = TipoLancamento.Entrada, Valor = Math.Round(1000 + sorte.NextDouble() * 5500, 2),
                Descricao = "Parcela do projeto", NomeContraparte = "Cliente " + dia, BancoOrigem = "Sicoob", DataTransacao = data
            });
    }

    // Lançamento vindo do WhatsApp: origem "whatsapp" só existe por download
    // do servidor, então entra direto no banco — nunca por CriarLancamento,
    // que é só para o que se digita nesta tela.
    using (var con = banco.Abrir())
    using (var cmd = con.CreateCommand())
    {
        cmd.CommandText = """
            insert into entradas_saidas
                (id, tipo, valor, descricao, nome_contraparte, banco_origem, data_transacao, origem, texto_ocr, criado_em)
            values
                ($id, 'entrada', 1000, 'Comprovante de Pix', 'Quezia Vieira Serpa Vares', 'Mercado Pago', $data, 'whatsapp', 'texto bruto do comprovante', $criado);
            """;
        cmd.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
        cmd.Parameters.AddWithValue("$data", new DateTime(2026, 9, 14).ToString("o"));
        cmd.Parameters.AddWithValue("$criado", DateTime.Now.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    var modeloES = new EntradasSaidasViewModel(repo);
    var telaES = new EntradasSaidasView { DataContext = modeloES };
    var janelaES = new Window { Width = 1280, Height = 900, Background = Avalonia.Media.Brushes.WhiteSmoke, Content = telaES };
    janelaES.Show();

    void Foto(string nome)
    {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        janelaES.CaptureRenderedFrame()?.Save(Path.Combine(pasta, nome + ".png"), new PngBitmapEncoderOptions());
    }

    Foto("entradas-saidas");
    Console.WriteLine($"período: {modeloES.PeriodoTexto} | {modeloES.ContagemTexto} | entradas {modeloES.TotalEntradasTexto} saídas {modeloES.TotalSaidasTexto} saldo {modeloES.SaldoTexto}");

    // Os gráficos e os totais falam do mesmo período: têm de fechar entre si.
    var somaEntradas = modeloES.Lancamentos.Where(l => !l.EhSaida).Sum(l => l.ValorAtual);
    var somaSaidas = modeloES.Lancamentos.Where(l => l.EhSaida).Sum(l => l.ValorAtual);
    Console.WriteLine($"barras fecham com os totais? entradas {(Math.Abs(modeloES.Dias.Sum(d => d.Entradas) - somaEntradas) < 0.005 ? "sim" : "NÃO")}, " +
                      $"saídas {(Math.Abs(modeloES.Dias.Sum(d => d.Saidas) - somaSaidas) < 0.005 ? "sim" : "NÃO")}, " +
                      $"saldo final {(Math.Abs(modeloES.Dias[^1].SaldoAcumulado - (modeloES.SaldoAnterior + somaEntradas - somaSaidas)) < 0.005 ? "sim" : "NÃO")}");
    Console.WriteLine($"pizza fecha com as saídas? {(Math.Abs(modeloES.Fatias.Sum(f => f.Valor) - somaSaidas) < 0.005 ? "sim" : "NÃO")} | " +
                      string.Join(", ", modeloES.Fatias.Select(f => $"{f.Nome} {f.Percentual:P0}")));

    // O ponteiro sobre um dia do gráfico: o rótulo com os números.
    var grafico = telaES.GetVisualDescendants().OfType<GraficoFluxo>().First();
    var origem = grafico.TranslatePoint(new Avalonia.Point(grafico.Bounds.Width * 0.45, grafico.Bounds.Height * 0.5), janelaES)!.Value;
    janelaES.MouseMove(origem);
    Foto("entradas-saidas-hover");

    // E sobre uma fatia da pizza.
    var pizza = telaES.GetVisualDescendants().OfType<GraficoPizza>().First();
    var centroPizza = pizza.TranslatePoint(new Avalonia.Point(pizza.Bounds.Width / 2 + pizza.Bounds.Height * 0.3, pizza.Bounds.Height / 2 - pizza.Bounds.Height * 0.1), janelaES)!.Value;
    janelaES.MouseMove(centroPizza);
    Foto("entradas-saidas-pizza-hover");
    janelaES.MouseMove(new Avalonia.Point(5, 5));

    // Busca: a lista filtra e o gráfico NÃO muda — só esmaece o que não combina.
    var diasAntes = modeloES.Dias;
    var totaisAntes = (modeloES.TotalEntradasTexto, modeloES.TotalSaidasTexto, modeloES.SaldoTexto);
    modeloES.Busca = "marisete";
    Foto("entradas-saidas-busca");
    Console.WriteLine($"busca 'marisete': {modeloES.ContagemTexto}");
    Console.WriteLine($"gráfico estático na busca? mesmos dias {(modeloES.Dias.Count == diasAntes.Count ? "sim" : "NÃO")}, " +
                      $"mesmos totais das barras {(Math.Abs(modeloES.Dias.Sum(d => d.Saidas) - diasAntes.Sum(d => d.Saidas)) < 0.005 ? "sim" : "NÃO")}, " +
                      $"cabeçalho igual {(totaisAntes == (modeloES.TotalEntradasTexto, modeloES.TotalSaidasTexto, modeloES.SaldoTexto) ? "sim" : "NÃO")}, " +
                      $"destaque menor que o total {(modeloES.Dias.Sum(d => d.SaidasDestaque) < modeloES.Dias.Sum(d => d.Saidas) ? "sim" : "NÃO")}");
    modeloES.Busca = "";

    // Semana, ano e o intervalo livre.
    modeloES.Referencia = new DateTime(2026, 9, 16);
    modeloES.DefinirModoCommand.Execute("semana");
    Foto("entradas-saidas-semana");
    Console.WriteLine($"semana: {modeloES.PeriodoTexto} | {modeloES.Dias.Count} dias | {modeloES.ContagemTexto}");

    repo.CriarLancamento(new Lancamento
    {
        Tipo = TipoLancamento.Entrada, Valor = 3300, Descricao = "2ª parcela projeto",
        NomeContraparte = "Caroliny Pedroni", BancoOrigem = "Itaú", DataTransacao = new DateTime(2026, 8, 25)
    });
    repo.CriarLancamento(new Lancamento
    {
        Tipo = TipoLancamento.Saida, Valor = 370, Descricao = "Babá 3 dias",
        NomeContraparte = "Marisete Mattede", BancoOrigem = "Sicoob", DataTransacao = new DateTime(2026, 10, 2)
    });
    // Recarregar (o que o sincronismo faz) não pode apagar categoria nenhuma:
    // os seletores das linhas antigas perdem o item escolhido ao refazer a lista.
    int ComCategoriaNoBanco()
    {
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "select count(*) from entradas_saidas where categoria_id is not null;";
        return (int)(long)cmd.ExecuteScalar()!;
    }

    var comCategoriaAntes = ComCategoriaNoBanco();
    modeloES.Carregar();
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    Console.WriteLine($"recarregar preserva as categorias? antes {comCategoriaAntes}, depois {ComCategoriaNoBanco()} " +
                      $"=> {(comCategoriaAntes == ComCategoriaNoBanco() ? "sim" : "NÃO — PERDEU")}");

    // Apagar uma categoria solta os lançamentos dela, e só deles.
    var apagada = modeloES.Categorias.First(c => c.Nome == "Equipe");
    var daEquipe = modeloES.Lancamentos.Count(l => l.Categoria == apagada);
    var outrosAntes = ComCategoriaNoBanco() - daEquipe;
    apagada.ExcluirCommand.Execute(null);
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    Console.WriteLine($"apagar 'Equipe' ({daEquipe} no mês): sobraram com categoria {ComCategoriaNoBanco()} " +
                      $"(esperado {outrosAntes} só se o mês for tudo) | categorias agora: {string.Join(", ", modeloES.Categorias.Select(c => c.Nome))}");

    modeloES.Carregar();

    // O saldo de um mês é o ponto de partida do seguinte: agosto -> setembro -> outubro.
    modeloES.DefinirModoCommand.Execute("mes");
    modeloES.Referencia = new DateTime(2026, 8, 20);
    var fimAgosto = modeloES.Dias[^1].SaldoAcumulado;
    var anteriorAgosto = modeloES.SaldoAnterior;
    modeloES.Referencia = new DateTime(2026, 9, 20);
    var anteriorSetembro = modeloES.SaldoAnterior;
    var fimSetembro = modeloES.Dias[^1].SaldoAcumulado;
    var primeiroDiaSetembro = modeloES.Dias[0];
    modeloES.Referencia = new DateTime(2026, 10, 20);
    var anteriorOutubro = modeloES.SaldoAnterior;
    Console.WriteLine($"saldo anterior de agosto {anteriorAgosto:N2} (nada antes) | fim de agosto {fimAgosto:N2} -> começo de setembro {anteriorSetembro:N2} " +
                      $"=> {(Math.Abs(fimAgosto - anteriorSetembro) < 0.005 ? "bate" : "NÃO BATE")}");
    Console.WriteLine($"fim de setembro {fimSetembro:N2} -> começo de outubro {anteriorOutubro:N2} " +
                      $"=> {(Math.Abs(fimSetembro - anteriorOutubro) < 0.005 ? "bate" : "NÃO BATE")} | " +
                      $"1º dia de setembro parte de {anteriorSetembro:N2}: {primeiroDiaSetembro.SaldoAcumulado - primeiroDiaSetembro.Entradas + primeiroDiaSetembro.Saidas:N2}");
    modeloES.Referencia = new DateTime(2026, 9, 16);
    Foto("entradas-saidas-saldo-anterior");

    // Previsões: parcelas de cliente e contas fixas dos meses que vêm.
    (DateTime Data, TipoLancamento Tipo, double Valor, string Descricao, string Nome)[] previstas =
    [
        (new DateTime(2026, 9, 30), TipoLancamento.Saida, 400, "Contador (venceu e não foi paga)", "Contabilidade Silva"),
        (new DateTime(2026, 10, 5), TipoLancamento.Entrada, 3500, "Parcela 3/6", "Cliente Loteamento"),
        (new DateTime(2026, 10, 12), TipoLancamento.Saida, 1200, "Aluguel do escritório", "Imobiliária Dias"),
        (new DateTime(2026, 10, 20), TipoLancamento.Entrada, 3500, "Parcela 4/6", "Cliente Loteamento"),
        (new DateTime(2026, 11, 5), TipoLancamento.Entrada, 3500, "Parcela 5/6", "Cliente Loteamento"),
        (new DateTime(2026, 11, 12), TipoLancamento.Saida, 1200, "Aluguel do escritório", "Imobiliária Dias"),
    ];
    foreach (var p in previstas)
        repo.CriarLancamento(new Lancamento
        {
            Tipo = p.Tipo, Valor = p.Valor, Descricao = p.Descricao, NomeContraparte = p.Nome,
            BancoOrigem = "Sicoob", DataTransacao = p.Data, Previsto = true
        });
    modeloES.Carregar();

    modeloES.DefinirModoCommand.Execute("mes");
    modeloES.Referencia = new DateTime(2026, 10, 15);
    Foto("entradas-saidas-previsto");

    double Real(bool saida) => modeloES.Lancamentos.Where(l => !l.Previsto && l.EhSaida == saida).Sum(l => l.ValorAtual);
    double Prev(bool saida) => modeloES.Lancamentos.Where(l => l.Previsto && l.EhSaida == saida).Sum(l => l.ValorAtual);
    var ultimo = modeloES.Dias[^1];
    Console.WriteLine($"outubro: realizado entradas {Real(false):N2} saídas {Real(true):N2} | previsto entradas {Prev(false):N2} saídas {Prev(true):N2} | {modeloES.ContagemTexto}");
    Console.WriteLine($"cabeçalho: {modeloES.TotalEntradasTexto} / {modeloES.TotalSaidasTexto} / {modeloES.SaldoTexto} | {modeloES.PrevistoEntradasTexto} | {modeloES.PrevistoSaidasTexto} | {modeloES.SaldoProjetadoTexto}");
    Console.WriteLine($"o previsto NÃO entra no saldo de hoje? {(Math.Abs(ultimo.SaldoAcumulado - (modeloES.SaldoAnterior + Real(false) - Real(true))) < 0.005 ? "sim" : "NÃO")} | " +
                      $"projetado fecha? {(Math.Abs(ultimo.SaldoProjetado - (modeloES.SaldoAnteriorProjetado + Real(false) - Real(true) + Prev(false) - Prev(true))) < 0.005 ? "sim" : "NÃO")} | " +
                      $"a conta atrasada de setembro pesa só no projetado: {modeloES.SaldoAnteriorProjetado - modeloES.SaldoAnterior:N2} (esperado -400,00)");
    Console.WriteLine($"pizza só do realizado? total {modeloES.Fatias.Sum(f => f.Valor):N2} = saídas realizadas {Real(true):N2} => {(Math.Abs(modeloES.Fatias.Sum(f => f.Valor) - Real(true)) < 0.005 ? "sim" : "NÃO")}");

    // O botão de tipo: as quatro opções, e marcar uma prevista como realizada.
    var linhaPrevista = modeloES.Lancamentos.First(l => l.Previsto && !l.EhSaida);
    Console.WriteLine($"botão da linha prevista mostra '{linhaPrevista.TipoTexto}'");
    var botaoTipo = telaES.GetVisualDescendants().OfType<Button>().First(b => b.DataContext == linhaPrevista && b.Classes.Contains("tipoLanc"));
    botaoTipo.Flyout?.ShowAt(botaoTipo);
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    Foto("entradas-saidas-tipo-menu");
    var itens = ((MenuFlyout)botaoTipo.Flyout!).Items.OfType<MenuItem>().Select(i => i.Header?.ToString()).ToList();
    Console.WriteLine($"opções do menu: {string.Join(" | ", itens)}");
    botaoTipo.Flyout!.Hide();

    linhaPrevista.DefinirTipoCommand.Execute("entrada");
    Console.WriteLine($"marcada como realizada: '{linhaPrevista.TipoTexto}' | entradas do mês agora {modeloES.TotalEntradasTexto} | {modeloES.PrevistoEntradasTexto}");
    linhaPrevista.DefinirTipoCommand.Execute("entrada_prevista");
    modeloES.Referencia = new DateTime(2026, 9, 16);

    modeloES.DefinirModoCommand.Execute("ano");
    Foto("entradas-saidas-ano");
    Console.WriteLine($"ano: {modeloES.PeriodoTexto} | {modeloES.Dias.Count} dias | {modeloES.ContagemTexto}");

    modeloES.De = new DateTime(2026, 9, 10);
    modeloES.Ate = new DateTime(2026, 9, 20);
    modeloES.DefinirModoCommand.Execute("livre");
    modeloES.De = new DateTime(2026, 9, 10);
    modeloES.Ate = new DateTime(2026, 9, 20);
    Foto("entradas-saidas-periodo");
    Console.WriteLine($"período livre: {modeloES.PeriodoTexto} | {modeloES.Dias.Count} dias | {modeloES.ContagemTexto}");

    // Entrada não tem categoria: o seletor nem aparece nas linhas de entrada.
    modeloES.DefinirModoCommand.Execute("mes");
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    var combos = telaES.GetVisualDescendants().OfType<ComboBox>()
        .Where(c => c.DataContext is LancamentoLinhaViewModel).ToList();
    Console.WriteLine($"seletor de categoria: {combos.Count(c => c.IsEffectivelyVisible && ((LancamentoLinhaViewModel)c.DataContext!).EhSaida)} em saídas visíveis, " +
                      $"{combos.Count(c => c.IsEffectivelyVisible && !((LancamentoLinhaViewModel)c.DataContext!).EhSaida)} em entradas (esperado 0)");

    // Mudar a cor de uma categoria: grava, e a pizza e a legenda acompanham.
    var casaItem = modeloES.Categorias.First(c => c.Nome == "Casa");
    var corAntes = casaItem.Cor;
    casaItem.EscolhendoCor = true;
    casaItem.DefinirCorCommand.Execute(5);
    string CorNoBanco()
    {
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "select cor from categoria_lancamento where nome = 'Casa';";
        return cmd.ExecuteScalar()!.ToString()!;
    }
    Console.WriteLine($"cor da 'Casa': {corAntes} -> {casaItem.Cor} (banco: {CorNoBanco()}) | legenda: {string.Join(", ", modeloES.Legenda.Where(l => l.Nome == "Casa").Select(l => l.Cor))}");
    casaItem.EscolhendoCor = true;

    // O painel de categorias aberto, com a faixa de cores da primeira.
    var botaoCategorias = telaES.GetVisualDescendants().OfType<Button>().First(b => (b.Content as string) == "Categorias");
    botaoCategorias.Flyout?.ShowAt(botaoCategorias);
    Foto("entradas-saidas-categorias");

    janelaES.Close();
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("documento-no-projeto"))
{
    Environment.Exit(TesteDocumentoNoProjeto.Rodar(pasta) ? 0 : 1);
}

if (args.Contains("meta-pessoal-tela"))
{
    // A caixa "Horas da semana" com a meta pessoal, só para ver o desenho (a conta é provada em meta-pessoal).
    var membroM = repo.CriarMembro("Pessoa da Meta", "PM");
    var usuarioM = Guid.NewGuid();
    using (var con = banco.Abrir())
    using (var cmd = con.CreateCommand())
    {
        cmd.CommandText = "update membro set usuario_id = $u where id = $id;";
        cmd.Parameters.AddWithValue("$u", usuarioM.ToString());
        cmd.Parameters.AddWithValue("$id", membroM.ToString());
        cmd.ExecuteNonQuery();
    }
    var linhaIdM = repo.AdicionarLinhaProdutividade("Pessoa da Meta", membroM);
    var linhaM = repo.ListarProdutividade().First(l => l.Id == linhaIdM);
    linhaM.RemuneracaoPorHora = true; linhaM.JornadaHorasDia = 8; linhaM.DiasSemana = 5;
    linhaM.ValorHoraPresencial = 50; linhaM.ValorHoraRemoto = 50; linhaM.MultiplicadorHoraExtra = 1.5;
    repo.SalvarLinhaProdutividade(linhaM);

    var tarefaM = repo.ListarTarefasDoQuadro()[0].Tarefa.Id;
    var hojeM = DateTime.Today;
    var segundaM = hojeM.AddDays(-(((int)hojeM.DayOfWeek + 6) % 7));
    for (var d = segundaM; d <= hojeM && d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday); d = d.AddDays(1))
        repo.LancarTempo(tarefaM, usuarioM, d.AddHours(9), d.AddHours(15), presencial: true);

    Capturar("tempo-meta-pessoal", new TempoView { DataContext = new TempoViewModel(repo, usuario: usuarioM) });

    repo.DefinirMetaDaSemana(usuarioM, 36, DateOnly.FromDateTime(hojeM));
    var vmM = new TempoViewModel(repo, usuario: usuarioM);
    vmM.SemanaMetaEdicao = "99";
    vmM.ConfirmarMetaCommand.Execute(null);
    Capturar("tempo-meta-pessoal-recusada", new TempoView { DataContext = vmM });
    Console.WriteLine($"meta depois de recusar 99: {vmM.SemanaMetaEdicao} | recado: {vmM.SemanaMetaRecado} | personalizada: {vmM.SemanaMetaPersonalizada}");
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("meta-pessoal"))
{
    Environment.Exit(TesteMetaPessoal.Rodar());
}

if (args.Contains("entrada-real"))
{
    PreviaCarregamento.RodarReal(pasta);
    return;
}

if (args.Contains("carregamento-opcoes"))
{
    // As duas opções da tela de carregamento ao abrir o Verão, para o dono escolher (ver PreviaCarregamento.cs).
    PreviaCarregamento.Rodar(pasta);
    return;
}

if (args.Contains("editor-documentos"))
{
    // O editor de documentos dentro do Verão: tela, ponte de mentira, servidor local, geração (ver TesteEditorDeDocumentos.cs).
    Directory.CreateDirectory(pasta);
    Environment.ExitCode = await TesteEditorDeDocumentos.RodarAsync(pasta) ? 0 : 1;
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("campos-por-pessoa"))
{
    // {{equipe.NOME.campo}} e {{contatos.NOME.campo}}, e o realce do campo (ver TesteCamposPorPessoa.cs).
    Environment.ExitCode = TesteCamposPorPessoa.Rodar() ? 0 : 1;
    return;
}

if (args.Contains("documentos-reais"))
{
    // Os modelos Word reais do escritório, convertidos, passando pelo motor de verdade (ver TesteDocumentosReais.cs).
    Environment.ExitCode = TesteDocumentosReais.Rodar(Path.Combine(pasta, "documentos-reais")) ? 0 : 1;
    return;
}

if (args.Contains("emoji-vista"))
{
    // O Avalonia desenha emoji colorido aqui? (ver PreviaEmoji.cs)
    PreviaEmoji.Rodar(pasta);
    return;
}

if (args.Contains("conversa-tela"))
{
    // A tela da conversa da equipe, o selo de não lidas e o som (ver TesteTelaConversa.cs).
    Directory.CreateDirectory(pasta);
    Environment.ExitCode = await TesteTelaConversa.RodarAsync(pasta) ? 0 : 1;
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("listas-suspensas"))
{
    // Listas suspensas abertas, de noite e de manhã, com os três jeitos de escrever o item (texto cru, DataTemplate comum,
    // e a classe itemFiltro): o popup tem de ser legível nos dois momentos (ver Luz.Aplicar).
    var antesLuz = Verao.App.Tema.Luz.Escolha;
    foreach (var momento in new[] { Verao.App.Tema.Momento.Noite, Verao.App.Tema.Momento.Manha })
    {
        Verao.App.Tema.Luz.Escolha = momento;
        string[] itens = ["Sem fase", "Fase 1 — Estudo preliminar", "Fase 2 — Anteprojeto"];

        ComboBox Lista(string classes, string? modelo)
        {
            var c = new ComboBox { Width = 260, ItemsSource = itens, SelectedIndex = 1 };
            foreach (var k in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries)) c.Classes.Add(k);
            if (modelo == "comum")
                c.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((s, _) => new TextBlock { Text = s });
            else if (modelo == "filtro")
                c.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((s, _) =>
                {
                    var t = new TextBlock { Text = s };
                    t.Classes.Add("itemFiltro");
                    return t;
                });
            return c;
        }

        var cru = Lista("campo", null);
        var comum = Lista("campo", "comum");
        var filtro = Lista("filtro", "filtro");
        var painel = new StackPanel { Margin = new Avalonia.Thickness(24), Spacing = 130, Orientation = Avalonia.Layout.Orientation.Horizontal };
        foreach (var c in new[] { cru, comum, filtro }) painel.Children.Add(c);

        var janelaL = new Window { Width = 960, Height = 260, Content = painel };
        janelaL.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        foreach (var c in new[] { cru, comum, filtro }) c.IsDropDownOpen = true;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        janelaL.CaptureRenderedFrame()?.Save(Path.Combine(pasta, $"listas-suspensas-{momento}.png".ToLowerInvariant()), new PngBitmapEncoderOptions());
        janelaL.Close();
    }
    Verao.App.Tema.Luz.Escolha = antesLuz;
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("aviso-real"))
{
    // Mostra UM aviso do Windows de verdade, pelo mesmo código do Verão, e desfaz o que ele gravou no registro.
    // Com "instalado" usa a identidade do Verão instalado (o atalho dele existe no menu Iniciar); sem, o aviso sai com o
    // nome deste executável. "manter" não desfaz o registro no fim. Quem confirma que o aviso chegou é o registro de eventos
    // do Windows (Microsoft-Windows-PushNotification-Platform/Operational: "Toast ... is delivered to <identidade>").
    // Com a identidade que o Velopack dá ao Verão instalado (o atalho dele existe no menu Iniciar desta máquina).
    if (args.Contains("instalado")) SetCurrentProcessExplicitAppUserModelID("velopack.StudioPluma.Verao");
    var clicou = new TaskCompletionSource<string>();
    Verao.App.Tema.MostradorDeAvisosDoWindows.AoClicar = c => clicou.TrySetResult(c);
    Verao.App.Tema.MostradorDeAvisosDoWindows.Inscrever();
    new Verao.App.Tema.MostradorDeAvisosDoWindows().Mostrar(new Verao.Core.Modelos.AvisoDeConversa(
        "geral", "Caio Mendes mencionou você", "Ana, pode ver a planta nova quando der? (aviso de teste)", "Conversa da equipe", true, 1));
    Console.WriteLine("falha ao mostrar: " + (Verao.App.Tema.MostradorDeAvisosDoWindows.UltimaFalha?.ToString() ?? "nenhuma"));
    Console.WriteLine("aviso enviado; esperando 20 s por um clique");
    Task.WaitAny(clicou.Task, Task.Delay(20000));   // bloqueia de propósito: o contexto de tela do Avalonia não roda aqui
    Console.WriteLine(clicou.Task.IsCompleted ? "clique recebido: " + clicou.Task.Result : "sem clique");
    if (!args.Contains("manter")) Verao.App.Tema.MostradorDeAvisosDoWindows.Desinstalar();
    return;
}

if (args.Contains("salario-mes"))
{
    // O Salário por mês: total, já pago e a pagar de cada pessoa, e os botões de mês (ver TesteSalarioMes.cs).
    Environment.ExitCode = TesteSalarioMes.Rodar(pasta) ? 0 : 1;
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("janela-mensagens"))
{
    // A janela de 90 dias das mensagens: o que desce, o que fica no servidor, buscar sob demanda e podar (ver TesteJanelaMensagens.cs).
    Environment.ExitCode = await TesteJanelaMensagens.RodarAsync() ? 0 : 1;
    return;
}

if (args.Contains("conversas"))
{
    // Chat da equipe e comentários: menções, escrever, editar, apagar, não lidas e marcador (ver TesteConversas.cs).
    Environment.ExitCode = TesteConversas.Rodar() ? 0 : 1;
    return;
}

if (args.Contains("multi-escritorio"))
{
    // Uma conta em mais de um escritório: escolha, aviso em todo pedido, trocar, criar outro (ver TesteMultiEscritorio.cs).
    Directory.CreateDirectory(pasta);
    Environment.ExitCode = await TesteMultiEscritorio.RodarAsync(pasta) ? 0 : 1;
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("fases"))
{
    // Grupos de templates (fases), fases contratadas e a regra do M4 (ver TesteFases.cs).
    Directory.CreateDirectory(pasta);
    Environment.ExitCode = TesteFases.Rodar(pasta) ? 0 : 1;
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("acompanhamento-projeto"))
{
    // Reuniões numeradas, propostas de layout e e-mail mensal (ver TesteAcompanhamento.cs).
    Directory.CreateDirectory(pasta);
    Environment.ExitCode = TesteAcompanhamento.Rodar(pasta) ? 0 : 1;
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("projeto-tela"))
{
    // A tela do projeto grande, com abas na vertical, e vincular pasta existente (ver TesteProjetoTela.cs).
    Directory.CreateDirectory(pasta);
    Environment.ExitCode = TesteProjetoTela.Rodar(pasta) ? 0 : 1;
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("sons"))
{
    // Os 12 sons aprovados: arquivos, volume, interruptor e quando tocam (ver TesteSons.cs).
    Environment.ExitCode = TesteSons.Rodar() ? 0 : 1;
    return;
}

if (args.Contains("tutoriais"))
{
    // Quando o cartão de tutorial aparece, some e volta (ver TesteTutoriais.cs).
    Verao.App.Tutoriais.Catalogo.Ligado = true;   // no aplicativo vem desligado
    Environment.ExitCode = await TesteTutoriais.RodarAsync(pasta) ? 0 : 1;
    return;
}

if (args.Contains("tutorial-cartao"))
{
    // O cartão de tutorial na tela principal, em três telas, para conferir por imagem.
    Verao.App.Tutoriais.Catalogo.Ligado = true;
    var bancoT = new Banco(Path.Combine(Path.GetTempPath(), $"gea-previa-{Guid.NewGuid():N}.db"));
    using (var conT = bancoT.Abrir()) EsquemaEspelho.Criar(conT);
    var repoT = new Repositorio(bancoT);
    var pastaT = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "capturas");
    Directory.CreateDirectory(pastaT);

    foreach (var titulo in new[] { "Acompanhamento", "Tarefas", "Documentos" })
    {
        var m = new MainViewModel(repoT);
        await m.UsarServicoDeTutorialAsync(new Verao.App.Tutoriais.ServicoTutorial(
            _ => Task.FromResult<IReadOnlyList<Verao.Data.Servidor.TutorialVisto>>([]),
            (_, _, _) => Task.CompletedTask));
        var j = new MainWindow { DataContext = m, Width = 1180, Height = 760 };
        j.Show();
        m.SelectedSection = m.Sections.First(s => s.Title == titulo);
        j.CaptureRenderedFrame()?.Save(Path.Combine(pastaT, $"tutorial-{titulo.Replace(' ', '-')}.png"),
            new PngBitmapEncoderOptions());
        j.Close();
    }
    Console.WriteLine("Capturas em " + Path.GetFullPath(pastaT));
    return;
}

if (args.Contains("leituras"))
{
    // Ler não grava; abrir a tela não apaga o que não devia (ver TesteLeituras.cs).
    Environment.ExitCode = TesteLeituras.Rodar() ? 0 : 1;
    return;
}

if (args.Contains("andorinhas"))
{
    // A ave é a pessoa; trocar de tarefa não pode criar outra (ver TesteAndorinhas.cs).
    Environment.ExitCode = TesteAndorinhas.Rodar() ? 0 : 1;
    return;
}

if (args.Contains("sobras-dialogo"))
{
    // A pergunta das alterações de antes: o texto precisa caber e os três botões se ler.
    foreach (var n in new[] { 1, 3 })
    {
        var d = new SobrasDialog();
        d.Configurar(n);
        d.Show();
        d.CaptureRenderedFrame()?.Save(Path.Combine(pasta, $"sobras-dialogo-{n}.png"), new PngBitmapEncoderOptions());
        d.Close();
    }
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("plano"))
{
    // A decisão de que tabelas buscar no ciclo. Toda dúvida tem de virar
    // "buscar tudo": o pior resultado aceitável é gastar pedido, nunca perder
    // alteração.
    var tabs = EsquemaEspelho.Tabelas.ToList();
    var falhas = 0;
    void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok    " : "FALHOU")}  {nome} {detalhe}");
        if (!ok) falhas++;
    }
    Dictionary<string, bool> Resp(bool padrao, params (string t, bool v)[] excecoes)
    {
        var d = tabs.ToDictionary(t => t, _ => padrao);
        d["removido"] = padrao;
        foreach (var (t, v) in excecoes) d[t] = v;
        return d;
    }

    var p1 = PlanoDeBusca.Decidir(tabs, null, passadaCompleta: false);
    Confere("sem resposta (função ausente/erro) busca tudo",
            p1.Tabelas.Count == tabs.Count && p1.Removidos && p1.Completa);

    var p2 = PlanoDeBusca.Decidir(tabs, new Dictionary<string, bool>(), passadaCompleta: false);
    Confere("resposta VAZIA busca tudo (nunca vale como 'nada mudou')",
            p2.Tabelas.Count == tabs.Count && p2.Removidos);

    var p3 = PlanoDeBusca.Decidir(tabs, Resp(false), passadaCompleta: false);
    Confere("nada mudou: não busca nada, nem remoções",
            p3.Tabelas.Count == 0 && !p3.Removidos && !p3.Completa);

    var p4 = PlanoDeBusca.Decidir(tabs, Resp(false, ("tarefa", true)), passadaCompleta: false);
    Confere("só tarefa mudou: busca só tarefa",
            p4.Tabelas.Count == 1 && p4.Tabelas.Contains("tarefa") && !p4.Removidos);

    var p5 = PlanoDeBusca.Decidir(tabs, Resp(false, ("removido", true)), passadaCompleta: false);
    Confere("só houve remoção: nenhuma tabela, mas lê as remoções",
            p5.Tabelas.Count == 0 && p5.Removidos);

    var semUma = Resp(false);
    semUma.Remove("entradas_saidas");
    var p6 = PlanoDeBusca.Decidir(tabs, semUma, passadaCompleta: false);
    Confere("tabela que a função não conhece é sempre buscada",
            p6.Tabelas.Count == 1 && p6.Tabelas.Contains("entradas_saidas"));

    var semRemocao = Resp(false);
    semRemocao.Remove("removido");
    var p7 = PlanoDeBusca.Decidir(tabs, semRemocao, passadaCompleta: false);
    Confere("função sem a linha das remoções: lê as remoções", p7.Removidos);

    var p8 = PlanoDeBusca.Decidir(tabs, Resp(false), passadaCompleta: true);
    Confere("seguro da hora: busca tudo mesmo com 'nada mudou'",
            p8.Tabelas.Count == tabs.Count && p8.Removidos && p8.Completa);

    var p9 = PlanoDeBusca.Decidir(tabs, Resp(true), passadaCompleta: false);
    Confere("tudo mudou: busca tudo", p9.Tabelas.Count == tabs.Count && p9.Removidos);

    Confere("o seguro é de 1 hora", PlanoDeBusca.PassadaCompletaACada == TimeSpan.FromHours(1));

    // A lista do SQL tem de bater com a do aplicativo, para a economia não
    // deixar nenhuma tabela de fora (e para a tabela de fora não ser sempre
    // buscada à toa).
    // A função é recriada por cada migração que acrescenta uma tabela: vale a
    // definição do ÚLTIMO arquivo que a escreve.
    var pastaSql = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "servidor"));
    var caminhoSql = Directory.Exists(pastaSql)
        ? Directory.GetFiles(pastaSql, "*.sql").OrderBy(f => f, StringComparer.Ordinal)
              .LastOrDefault(f => File.ReadAllText(f).Contains("create or replace function tabelas_com_mudanca"))
          ?? ""
        : "";
    if (File.Exists(caminhoSql))
    {
        var nomesSql = System.Text.RegularExpressions.Regex
            .Matches(File.ReadAllText(caminhoSql), @"select '([a-z_]+)'(?:::text)?,")
            .Select(m => m.Groups[1].Value).ToHashSet();
        var esperado = tabs.Append("removido").ToHashSet();
        var faltam = esperado.Except(nomesSql).ToList();
        var sobram = nomesSql.Except(esperado).ToList();
        Confere("lista do SQL = tabelas do aplicativo + removido",
                faltam.Count == 0 && sobram.Count == 0,
                $"(faltam no SQL: [{string.Join(",", faltam)}]; sobram: [{string.Join(",", sobram)}]; {nomesSql.Count} linhas)");
    }
    else
        Console.WriteLine($"(SQL não encontrado em {caminhoSql}; rode de dentro de .previa)");

    Console.WriteLine(falhas == 0 ? "TODOS OS CASOS PASSARAM" : $"{falhas} CASO(S) FALHARAM");
    return;
}

if (args.Contains("aviso-exclusao"))
{
    // Apagar tarefa apaga, no servidor, as horas dela. A pergunta precisa dizer.
    var tt = repo.ListarTarefasDoQuadro();
    var comHoras = tt[0].Tarefa.Id;
    var semHoras = tt[1].Tarefa.Id;
    var hoje0 = DateTime.Today;
    repo.LancarTempo(comHoras, Guid.NewGuid(), hoje0.AddHours(9), hoje0.AddHours(12));
    repo.LancarTempo(comHoras, Guid.NewGuid(), hoje0.AddHours(13), hoje0.AddHours(15).AddMinutes(20));
    repo.LancarTempo(comHoras, Guid.NewGuid(), hoje0.AddHours(16), hoje0.AddHours(17));

    Console.WriteLine("--- sem horas:");
    Console.WriteLine(AvisoDeExclusao.Texto(repo, [semHoras]));
    Console.WriteLine("--- uma tarefa com horas de 3 pessoas:");
    Console.WriteLine(AvisoDeExclusao.Texto(repo, [comHoras]));
    Console.WriteLine("--- varias tarefas, uma com horas:");
    Console.WriteLine(AvisoDeExclusao.Texto(repo, [comHoras, semHoras]));

    // Tarefa concluída: as horas sobrevivem à exclusão, então o aviso não as conta.
    var colunaDone = repo.ListarColunas().Last();
    repo.MoverTarefa(comHoras, colunaDone.Id, destinoConclui: true);
    Console.WriteLine("--- a mesma tarefa, agora concluida (horas sobrevivem):");
    var textoConcluida = AvisoDeExclusao.Texto(repo, [comHoras]);
    Console.WriteLine(textoConcluida);
    Console.WriteLine($"sem aviso de horas: {!textoConcluida.Contains("ATEN")}");

    // Hora solta (tarefa apagada): o servidor devolve tarefa_id nulo, que o
    // espelho guarda como vazio. A tela de Tempo precisa abrir e mostrar. A
    // tela só lista as horas de quem está logado (aqui, o usuário vazio).
    repo.LancarTempo(comHoras, Guid.Empty, hoje0.AddHours(18), hoje0.AddHours(19));
    using (var con = banco.Abrir())
    using (var cmd = con.CreateCommand())
    {
        cmd.CommandText = "UPDATE registro_tempo SET tarefa_id = '' WHERE tarefa_id = $t;";
        cmd.Parameters.AddWithValue("$t", comHoras.ToString());
        Console.WriteLine($"horas soltas no teste: {cmd.ExecuteNonQuery()}");
    }

    var tempoVm = new TempoViewModel(repo, administrador: true);
    Console.WriteLine($"Tempo abre com {tempoVm.Registros.Count} registros; " +
                      $"soltas: {tempoVm.Registros.Count(r => r.TarefaId == Guid.Empty)}; " +
                      $"título: '{tempoVm.Registros.First(r => r.TarefaId == Guid.Empty).Tarefa}'");
    var solta = tempoVm.Registros.First(r => r.TarefaId == Guid.Empty);
    tempoVm.CorrigirCommand.Execute(solta);
    Console.WriteLine($"corrigir hora solta abre sem tarefa escolhida: {tempoVm.TarefaDoFormulario is null}");
    tempoVm.SalvarCommand.Execute(null);
    Console.WriteLine($"salvar sem tarefa: erro='{tempoVm.Erro}'");
    return;
}

if (args.Contains("dica"))
{
    // O balão de dica aberto de dentro do cabeçalho terracota: o texto não
    // pode herdar o branco do cabeçalho.
    var vista = new ModelosView { DataContext = new ModelosViewModel(repo) };
    var janelaD = new Window { Width = 1000, Height = 360, Content = vista };
    janelaD.Show();
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    var botao = vista.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "importar");
    ToolTip.SetIsOpen(botao, true);
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    System.Threading.Thread.Sleep(300);
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    janelaD.CaptureRenderedFrame()?.Save(Path.Combine(pasta, "dica-cabecalho.png"), new PngBitmapEncoderOptions());
    janelaD.Close();
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("tarefas-lote"))
{
    // 1) Arrastar para a coluna que conclui marca o checklist inteiro.
    var q = new TarefasViewModel(repo);
    var origem = q.Colunas.First(c => !c.Conclui && c.Tarefas.Count > 0);
    var cartao = origem.Tarefas[0];
    repo.AdicionarItemChecklist(cartao.Id, "Primeiro item");
    var segundo = repo.AdicionarItemChecklist(cartao.Id, "Segundo item");
    repo.AdicionarItemChecklist(cartao.Id, "Terceiro item");
    repo.SalvarItemChecklist(segundo, "Segundo item", true);
    q.Carregar();
    cartao = q.Colunas.SelectMany(c => c.Tarefas).First(t => t.Id == cartao.Id);
    Console.WriteLine($"antes: {cartao.ChecklistFeitos}/{cartao.ChecklistTotal} (esperado 1/3)");

    // O banco descartável não marca nenhuma coluna como "conclui" (no app
    // real, "Concluído" é). Aqui a coluna é declarada assim, e o resto é o
    // mesmo caminho do arrasto.
    var modelo = q.Colunas.First(c => c.Nome == "Concluído");
    var concluido = new ColunaViewModel(modelo.Id, modelo.Nome, conclui: true);
    q.MoverTarefa(cartao, concluido);
    var depois = q.Colunas.SelectMany(c => c.Tarefas).First(t => t.Id == cartao.Id);
    Console.WriteLine($"depois de arrastar para '{concluido.Nome}': {depois.ChecklistFeitos}/{depois.ChecklistTotal} (esperado 3/3)");

    // Sair da coluna não desmarca nada.
    var aFazer = q.Colunas.First(c => !c.Conclui);
    q.MoverTarefa(depois, aFazer);
    var reaberta = q.Colunas.SelectMany(c => c.Tarefas).First(t => t.Id == cartao.Id);
    Console.WriteLine($"reaberta: {reaberta.ChecklistFeitos}/{reaberta.ChecklistTotal} (esperado 3/3, nada desmarcado)");

    // 2) Marcar todas as tarefas de uma coluna, no modo de seleção.
    q.Selecionando = true;
    var coluna = q.Colunas.First(c => c.Tarefas.Count >= 2);
    Console.WriteLine($"coluna '{coluna.Nome}' tem {coluna.Tarefas.Count}; botão diz '{coluna.TextoMarcarTodas}'");
    coluna.AlternarMarcadasCommand.Execute(null);
    Console.WriteLine($"marcadas={q.TotalMarcadas} (esperado {coluna.Tarefas.Count}); botão diz '{coluna.TextoMarcarTodas}'");

    var janelaL = new Window { Width = 1280, Height = 800, Content = new TarefasView { DataContext = q } };
    janelaL.Show();
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    janelaL.CaptureRenderedFrame()?.Save(Path.Combine(pasta, "tarefas-marcar-coluna.png"), new PngBitmapEncoderOptions());
    janelaL.Close();

    var outra = q.Colunas.First(c => c != coluna && c.Tarefas.Count > 0);
    Console.WriteLine($"outra coluna '{outra.Nome}' marcadas: {outra.Tarefas.Count(t => t.Selecionada)} (esperado 0)");

    coluna.AlternarMarcadasCommand.Execute(null);
    Console.WriteLine($"desmarcou: marcadas={q.TotalMarcadas} (esperado 0); botão diz '{coluna.TextoMarcarTodas}'");

    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("filtro-template"))
{
    // Filtro do quadro por template de origem. Duas tarefas à mão (a semente
    // do banco descartável) mais as de dois templates aplicados.
    var proj = repo.CriarProjeto("Casa Beira-Mar");

    var mA = repo.CriarModelo("Residencial padrão");
    repo.CriarTarefaDoModelo(mA, "Levantamento do terreno");
    repo.CriarTarefaDoModelo(mA, "Estudo preliminar");
    var mB = repo.CriarModelo("Projeto de interiores");
    repo.CriarTarefaDoModelo(mB, "Moodboard");
    repo.CriarTarefaDoModelo(mB, "Especificação de mobiliário");
    repo.CriarModelo("Template sem uso");

    repo.AplicarModelo(mA, proj, DateOnly.FromDateTime(DateTime.Today));
    repo.AplicarModelo(mB, proj, DateOnly.FromDateTime(DateTime.Today));

    int Visiveis(TarefasViewModel v) => v.Colunas.Sum(c => c.Tarefas.Count);

    var q = new TarefasViewModel(repo);
    var total = Visiveis(q);
    Console.WriteLine($"opções: {string.Join(" | ", q.FiltroTemplates.Select(o => o.Nome))}");
    Console.WriteLine($"filtro visível: {q.TemFiltroDeTemplate}; sem filtro: {total} tarefas");
    Capturar("tarefas-filtro-todos", new TarefasView { DataContext = q });

    q.TemplateFiltrado = q.FiltroTemplates.First(o => o.Nome == "Residencial padrão");
    Console.WriteLine($"Residencial padrão: {Visiveis(q)} (esperado 2)");
    Capturar("tarefas-filtro-um-template", new TarefasView { DataContext = q });

    q.TemplateFiltrado = q.FiltroTemplates.First(o => o.Nome == "Projeto de interiores");
    Console.WriteLine($"Projeto de interiores: {Visiveis(q)} (esperado 2)");

    q.TemplateFiltrado = q.FiltroTemplates.First(o => o.Nome == "Sem template");
    Console.WriteLine($"Sem template: {Visiveis(q)} (esperado {total - 4})");

    // Escolha mantida ao recarregar (o sincronismo recarrega o quadro).
    q.Carregar();
    Console.WriteLine($"depois de recarregar, continua em '{q.TemplateFiltrado?.Nome}': {Visiveis(q)}");

    // Template sem uso não é oferecido; trocar de projeto some com opções vazias.
    Console.WriteLine($"oferece o sem uso: {q.FiltroTemplates.Any(o => o.Nome == "Template sem uso")} (esperado False)");
    q.ProjetoFiltrado = q.FiltroProjetos.First(p => p.Id != Guid.Empty && p.Id != proj);
    Console.WriteLine($"em outro projeto: filtro visível={q.TemFiltroDeTemplate}, escolha='{q.TemplateFiltrado?.Nome}'");

    // Pelo caminho de verdade: escolher na caixa, e não no ViewModel. Trocar a
    // propriedade direto não mostra o defeito de a caixa perder o texto da
    // escolha quando a lista é refeita no meio do clique.
    var qq = new TarefasViewModel(repo);
    var janelaT = new Window { Width = 1280, Height = 800, Content = new TarefasView { DataContext = qq } };
    janelaT.Show();
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    var caixa = janelaT.GetVisualDescendants().OfType<ComboBox>()
        .First(c => ReferenceEquals(c.ItemsSource, qq.FiltroTemplates));
    caixa.SelectedIndex = qq.FiltroTemplates.ToList().FindIndex(o => o.Nome == "Residencial padrão");
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    var mostrado = (caixa.SelectedItem as OpcaoDeTemplate)?.Nome;
    Console.WriteLine($"pela caixa: SelectedItem='{mostrado}', VM='{qq.TemplateFiltrado?.Nome}', " +
                      $"tarefas={Visiveis(qq)} (esperado 2)");
    janelaT.CaptureRenderedFrame()?.Save(Path.Combine(pasta, "tarefas-filtro-pela-caixa.png"), new PngBitmapEncoderOptions());
    janelaT.Close();

    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("tarefas"))
{
    var tarefas = new TarefasViewModel(repo);
    Capturar("tarefas-quadro", new TarefasView { DataContext = tarefas });

    tarefas.AbrirTarefa(tarefas.Colunas[0].Tarefas[0]);
    Capturar("tarefas-painel-aberto", new TarefasView { DataContext = tarefas });

    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("briefing-cores"))
{
    var formulario = new FormularioPrecificacao();
    formulario.Blocos.Add(new BlocoFormulario
    {
        Tipo = TipoBloco.MultiplaEscolha,
        Rotulo = "Quando pretende iniciar a obra?",
        GeraFlag = true,
        Opcoes =
        [
            new OpcaoBloco { Rotulo = "Muito fria", TemperaturaValor = 1 },
            new OpcaoBloco { Rotulo = "Fria", TemperaturaValor = 2 },
            new OpcaoBloco { Rotulo = "Morna", TemperaturaValor = 3 },
            new OpcaoBloco { Rotulo = "Quente", TemperaturaValor = 4 },
            new OpcaoBloco { Rotulo = "Muito quente", TemperaturaValor = 5 }
        ]
    });
    formulario.Blocos.Add(new BlocoFormulario
    {
        Tipo = TipoBloco.UploadDeArquivo,
        Rotulo = "Plantas ou levantamento já existentes",
        SubpastaUpload = "Plantas"
    });
    repo.SalvarFormularioPrecificacao(formulario);

    var janelaAlta = new Window
    {
        Width = 1280, Height = 1500,
        Background = Avalonia.Media.Brushes.WhiteSmoke,
        Content = new BriefingView { DataContext = new BriefingViewModel(repo) }
    };
    janelaAlta.Show();
    janelaAlta.CaptureRenderedFrame()?.Save(
        Path.Combine(pasta, "briefing-cores-temperatura.png"), new PngBitmapEncoderOptions());
    janelaAlta.Close();

    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("acompanhamento"))
{
    Acompanhamento();
    PastaAutomaticaDoLead();
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("configuracoes"))
{
    Capturar("configuracoes-contador",
             new ConfiguracoesView { DataContext = new ConfiguracoesViewModel() });

    // A janela baixa: o bloco "Avisos do Windows" fica depois de Sons e não cabe nos 820 px de cima.
    var janelaAlta = new Window
    {
        Width = 1280, Height = 1500, Background = Avalonia.Media.Brushes.WhiteSmoke,
        Content = new ConfiguracoesView { DataContext = new ConfiguracoesViewModel() }
    };
    janelaAlta.Show();
    janelaAlta.CaptureRenderedFrame()?.Save(Path.Combine(pasta, "configuracoes-avisos.png"), new PngBitmapEncoderOptions());
    janelaAlta.Close();
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("icone"))
{
    var destino = args.SkipWhile(a => a != "icone").Skip(1).FirstOrDefault()
                  ?? Path.Combine(pasta, "icone");
    GerarFramesDoIcone(destino);
    Console.WriteLine($"Quadros do ícone em {destino}");
    return;
}

if (args.Contains("planilha"))
{
    Planilhas();
    return;
}

if (args.Contains("migracao-sugestao"))
{
    // Um espelho que já tinha a tabela da versão de teste (sem `apagada`) precisa abrir.
    var arquivoDoTeste = Path.Combine(Path.GetTempPath(), "migracao-sugestao-" + Guid.NewGuid().ToString("N") + ".db");
    var cs = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = arquivoDoTeste, Pooling = false }.ToString();
    using (var con = new Microsoft.Data.Sqlite.SqliteConnection(cs))
    {
        con.Open();
        using (var velho = con.CreateCommand())
        {
            velho.CommandText = "create table sugestao (id text primary key, autor_id text, autor_nome text not null default '', texto text not null default '', criado_em text not null default '');";
            velho.ExecuteNonQuery();
            velho.CommandText = "insert into sugestao (id, texto) values ('a1', 'antiga');";
            velho.ExecuteNonQuery();
        }
        EsquemaEspelho.Criar(con);
        EsquemaEspelho.Criar(con);   // e uma segunda vez, como em toda abertura
        using var ler = con.CreateCommand();
        ler.CommandText = "select apagada from sugestao where id = 'a1';";
        var v = ler.ExecuteScalar();
        Console.WriteLine($"{(v is long and 0 ? "ok  " : "ERRO")} a linha antiga ganhou apagada = 0 e o esquema abre sem erro");
        ler.CommandText = "insert into sugestao (id, autor_id, texto, apagada, criado_em) values ('n1', 'x', 'nova', 0, '2026-10-16');";
        ler.ExecuteNonQuery();
        Console.WriteLine("ok   e a sugestão nova grava com o esquema atual");
    }
    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    try { File.Delete(arquivoDoTeste); } catch { }
    return;
}

if (args.Contains("bloqueio-horas"))
{
    BloqueioDeHorasTeste();
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("solicitacoes"))
{
    SolicitacoesTeste();
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("sugestoes"))
{
    await SugestoesTeste();
    Console.WriteLine($"Capturas em {pasta}");
    return;
}


if (args.Contains("banco-horas"))
{
    Environment.Exit(TesteBancoMensal.Rodar(repo, banco));
}

if (args.Contains("importacao"))
{
    await ImportacaoNaTela();
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("documentos-tela"))
{
    await DocumentosTela();
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("documentos"))
{
    TestarMotorDeDocumentos();
    return;
}

if (args.Contains("logo"))
{
    Logo();
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("saude"))
{
    Saude();
    return;
}

if (args.Contains("carga"))
{
    Carga();
    return;
}

if (args.Contains("salario-parcial"))
{
    await SalarioParcial();
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("tarefas-play"))
{
    await TarefasPlay();
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("tempo-equipe"))
{
    await TempoEquipe();
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

if (args.Contains("cores"))
{
    Cores();
    Console.WriteLine($"Capturas em {pasta}");
    return;
}

Tempo();
Console.WriteLine($"Capturas em {pasta}");

// ------------------------------------------------------------- cronograma

// A tela de Cronograma antes e depois da extração do Gantt, para provar que
// ela não mudou de aparência. O banco semeado nasce sem início nem corrente:
// sem isso, todas as barras cairiam empilhadas no dia de hoje.
void Cronograma(string marca)
{
    var duracoes = new[] { 5, 8, 3, 10, 4, 6, 2 };

    foreach (var projeto in repo.ListarCronograma().Select(r => r.Tarefa)
                                .Where(t => t.ProjetoId is not null)
                                .GroupBy(t => t.ProjetoId!.Value))
    {
        Guid? anterior = null;
        var i = 0;

        foreach (var t in projeto)
        {
            t.Inicio = anterior is null
                ? DateOnly.FromDateTime(DateTime.Today.AddDays(-4))
                : null;
            t.DuracaoDias = duracoes[i % duracoes.Length];
            t.FolgaDias = i == 2 ? 2 : 0;
            t.DependeDe = anterior;
            repo.SalvarTarefa(t);
            anterior = t.Id;
            i++;
        }
    }

    var vm = new CronogramaViewModel(repo);
    vm.DefinirLarguraDisponivel(1180);
    vm.Periodo = PeriodoVisivel.Projeto;
    vm.Carregar();

    Capturar($"cronograma-{marca}", new CronogramaView { DataContext = vm });
}

// --------------------------------------------------------------- template

void Template()
{
    // Nome comprido de propósito, pra conferir a quebra de linha da
    // identidade na barra lateral (ver MainWindow.axaml).
    repo.GravarConfig("escritorio.nome", "Escritório de Exemplo Arquitetura e Urbanismo");

    // A janela inteira, que é onde se vê a barra lateral com fundo.
    var janela = new MainWindow { DataContext = new MainViewModel(repo) };
    janela.Show();
    janela.CaptureRenderedFrame()?.Save(Path.Combine(pasta, "app-janela.png"), new PngBitmapEncoderOptions());
    janela.Close();

    // Sem template nenhum, o estado vazio.
    Capturar("template-vazio", new ModelosView { DataContext = new ModelosViewModel(repo) });

    // Um template de verdade: três etapas, quinze tarefas, corrente montada.
    var id = repo.CriarModelo("Residencial completo",
                              "Do levantamento à entrega do executivo");

    Guid? anterior = null;
    foreach (var (etapa, titulo, dias) in new (string, string, int)[]
    {
        ("Levantamento", "Visita ao terreno", 1),
        ("Levantamento", "Levantamento topográfico", 3),
        ("Levantamento", "Consulta à prefeitura", 5),
        ("Levantamento", "Programa de necessidades", 2),
        ("Estudo preliminar", "Partido e implantação", 5),
        ("Estudo preliminar", "Plantas do estudo", 8),
        ("Estudo preliminar", "Volumetria e imagens", 4),
        ("Estudo preliminar", "Apresentação ao cliente", 1),
        ("Estudo preliminar", "Ajustes do estudo", 3),
        ("Anteprojeto", "Plantas, cortes e fachadas", 10),
        ("Anteprojeto", "Detalhamento das esquadrias", 4),
        ("Anteprojeto", "Compatibilização com estrutura", 5),
        ("Anteprojeto", "Memorial descritivo", 3),
        ("Anteprojeto", "Aprovação na prefeitura", 20),
        ("Anteprojeto", "Entrega do pacote", 1)
    })
    {
        var t = repo.CriarTarefaDoModelo(id, titulo, etapa);
        var tarefa = repo.ListarTarefasDoModelo(id).First(x => x.Id == t);
        tarefa.DuracaoDias = dias;
        tarefa.DependeDe = anterior;
        repo.SalvarTarefaDoModelo(tarefa);
        anterior = t;
    }

    var lista = new ModelosViewModel(repo);
    Capturar("template-lista-de-templates",
             new ModelosView { DataContext = lista });

    var aberto = new ModelosViewModel(repo);
    aberto.Abrir(id);
    Capturar("template-aberto", new ModelosView { DataContext = aberto });

    // Encadeamento por tarefa, direto na lista — sem precisar abrir o
    // Cronograma e arrastar barra nenhuma (ver Cronograma.CandidatasA e
    // ModeloTarefaViewModel.Anterior/Anteriores).
    var primeiraTarefa = aberto.Tarefas[0];
    var terceiraTarefa = aberto.Tarefas[2];
    // A semeadura acima já encadeia tudo em fila — a 3ª já depende da 2ª.
    Console.WriteLine($"3ª tarefa já vem com anterior (semeada em fila): {terceiraTarefa.TemAnterior} (esperado: True)");
    Console.WriteLine($"1ª tarefa é candidata da 3ª: {terceiraTarefa.Anteriores.Any(t => t.Id == primeiraTarefa.Id)} (esperado: True)");
    Console.WriteLine($"A própria 3ª tarefa não é candidata dela mesma: {!terceiraTarefa.Anteriores.Any(t => t.Id == terceiraTarefa.Id)} (esperado: True)");

    // Troca de anterior direto na lista — sem abrir o Cronograma.
    terceiraTarefa.Anterior = terceiraTarefa.Anteriores.First(t => t.Id == primeiraTarefa.Id);
    Capturar("template-tarefa-com-anterior", new ModelosView { DataContext = aberto });

    // A mudança acima chama Recarregar(), que troca todas as
    // ModeloTarefaViewModel por instâncias novas — terceiraTarefa (a de
    // antes) já não está mais na árvore visual. Pega a atual pelo id.
    var terceiraAtual = aberto.Tarefas.First(t => t.Id == terceiraTarefa.Id);

    // A lista realmente abre ao clicar — não basta digitar. Confere achando
    // o ComboBox desta tarefa na árvore visual e abrindo por código, do
    // mesmo jeito que o modo "salario" já prova o combo de método de
    // pagamento.
    var janelaCombo = new Window
    {
        Width = 1280, Height = 820, Background = Avalonia.Media.Brushes.WhiteSmoke,
        Content = new ModelosView { DataContext = aberto }
    };
    janelaCombo.Show();
    var comboAnterior = janelaCombo.GetVisualDescendants().OfType<ComboBox>()
        .FirstOrDefault(c => c.DataContext == terceiraAtual);
    Console.WriteLine($"Achou o combo \"depois de\" da 3ª tarefa: {comboAnterior is not null} (esperado: True)");
    if (comboAnterior is not null) comboAnterior.IsDropDownOpen = true;
    janelaCombo.CaptureRenderedFrame()?.Save(
        Path.Combine(pasta, "template-lista-de-anteriores-aberta.png"), new PngBitmapEncoderOptions());
    janelaCombo.Close();

    var recarregadoDepoisDeLigar = new ModelosViewModel(repo);
    recarregadoDepoisDeLigar.Abrir(id);
    var terceiraRecarregada = recarregadoDepoisDeLigar.Tarefas[2];
    Console.WriteLine($"Vínculo sobreviveu ao recarregar: {terceiraRecarregada.Anterior?.Id == primeiraTarefa.Id} (esperado: True)");

    // Quem já depende de mim não pode virar minha anterior — fecharia um
    // ciclo que o cronograma nunca resolveria.
    var primeiraRecarregada = recarregadoDepoisDeLigar.Tarefas.First(t => t.Id == primeiraTarefa.Id);
    Console.WriteLine($"1ª tarefa NÃO pode depender da 3ª agora (fecharia ciclo): "
        + $"{!primeiraRecarregada.Anteriores.Any(t => t.Id == terceiraRecarregada.Id)} (esperado: True)");

    terceiraRecarregada.LimparAnteriorCommand.Execute(null);
    Console.WriteLine($"\"remover\" solta o vínculo: {!terceiraRecarregada.TemAnterior} (esperado: True)");

    var dobrado = new ModelosViewModel(repo);
    dobrado.Abrir(id);
    dobrado.Etapas[0].Recolhida = true;
    dobrado.Etapas[1].Recolhida = true;
    Capturar("template-etapa-dobrada", new ModelosView { DataContext = dobrado });

    var cronograma = new ModelosViewModel(repo);
    cronograma.Abrir(id);
    cronograma.Visao = VisaoModelo.Cronograma;
    Capturar("template-cronograma", new ModelosView { DataContext = cronograma });
}

/// <summary>
/// Mesmo defeito, mesmo remédio, na ficha de uma tarefa de projeto de
/// verdade: "COMEÇA DEPOIS DE" também era um <c>AutoCompleteBox</c> (campo de
/// texto que filtra ao digitar) em vez de uma lista que abre com um clique —
/// trocado para <c>ComboBox</c>, igual ao de <see cref="Template"/>.
/// </summary>
void TarefaAnteriorComboAbre()
{
    var coluna = repo.CriarColuna("Em andamento");
    var projetoId = repo.CriarProjeto("Reforma Cobertura");

    var primeiraId = repo.CriarTarefa("Demolição", coluna, projetoId);
    var segundaId = repo.CriarTarefa("Alvenaria", coluna, projetoId);

    var segunda = repo.ObterTarefa(segundaId)!;
    segunda.DependeDe = primeiraId;
    repo.SalvarTarefa(segunda);

    var edicao = new EdicaoTarefaViewModel(segunda, repo, () => { });
    Console.WriteLine($"\"Demolição\" é candidata da 2ª tarefa: {edicao.Anteriores.Any(t => t.Id == primeiraId)} (esperado: True)");

    var janela = new Window
    {
        Width = 420, Height = 760, Background = Avalonia.Media.Brushes.WhiteSmoke,
        Content = new EdicaoTarefaView { DataContext = edicao }
    };
    janela.Show();
    // DataContext sozinho não distingue: toda a ficha usa o mesmo "edicao"
    // como contexto, inclusive o combo de PROJETO. O que é único aqui é a
    // lista que alimenta o combo.
    var combo = janela.GetVisualDescendants().OfType<ComboBox>()
        .FirstOrDefault(c => ReferenceEquals(c.ItemsSource, edicao.Anteriores));
    Console.WriteLine($"Achou o combo \"começa depois de\" da tarefa: {combo is not null} (esperado: True)");
    if (combo is not null) combo.IsDropDownOpen = true;
    janela.CaptureRenderedFrame()?.Save(
        Path.Combine(pasta, "tarefa-lista-de-anteriores-aberta.png"), new PngBitmapEncoderOptions());
    janela.Close();
}

// ----------------------------------------------------------------- equipe

// A ficha de integrante nos quatro estados do selo de administrador — ele
// depende do servidor (usuario_id + perfil.admin), que não existe aqui, então
// os estados são simulados chamando AplicarPerfil direto, sem rede nenhuma.
void Equipe()
{
    var semConta = repo.ObterMembro(
        repo.CriarMembro("Ana Beatriz Souza", "AB", "ana@escritorio.com"))!;
    Capturar("equipe-sem-conta", new MembroView { DataContext = new MembroViewModel(semConta, repo) });

    var comConta = repo.ObterMembro(
        repo.CriarMembro("Carlos Eduardo Lima", "CE", "carlos@escritorio.com"))!;
    comConta.UsuarioId = Guid.NewGuid();
    var perfilCarlos = new PerfilDoEscritorio(comConta.UsuarioId.Value, "Carlos", Admin: false);

    var podePromover = new MembroViewModel(comConta, repo);
    podePromover.AplicarPerfil(
        new Dictionary<Guid, PerfilDoEscritorio> { [perfilCarlos.Id] = perfilCarlos },
        viewerPodeAdministrar: true);
    Capturar("equipe-pode-promover", new MembroView { DataContext = podePromover });

    var viewerComum = new MembroViewModel(comConta, repo);
    viewerComum.AplicarPerfil(
        new Dictionary<Guid, PerfilDoEscritorio> { [perfilCarlos.Id] = perfilCarlos },
        viewerPodeAdministrar: false);
    Capturar("equipe-viewer-comum", new MembroView { DataContext = viewerComum });

    var jaAdmin = repo.ObterMembro(
        repo.CriarMembro("Marina Prado", "MP", "marina@escritorio.com"))!;
    jaAdmin.UsuarioId = Guid.NewGuid();
    var perfilMarina = new PerfilDoEscritorio(jaAdmin.UsuarioId.Value, "Marina", Admin: true);

    var jaAdminVm = new MembroViewModel(jaAdmin, repo);
    jaAdminVm.AplicarPerfil(
        new Dictionary<Guid, PerfilDoEscritorio> { [perfilMarina.Id] = perfilMarina },
        viewerPodeAdministrar: true);
    Capturar("equipe-ja-admin", new MembroView { DataContext = jaAdminVm });

    // Remover administrador (servidor/50): aparece sobre OUTRO administrador, nunca sobre si
    // mesmo, e nunca para quem não administra. O servidor recusa o autoalvo de qualquer jeito.
    var outroAdminVm = new MembroViewModel(jaAdmin, repo);
    outroAdminVm.AplicarPerfil(
        new Dictionary<Guid, PerfilDoEscritorio> { [perfilMarina.Id] = perfilMarina },
        viewerPodeAdministrar: true, viewerId: Guid.NewGuid());
    var euMesmoVm = new MembroViewModel(jaAdmin, repo);
    euMesmoVm.AplicarPerfil(
        new Dictionary<Guid, PerfilDoEscritorio> { [perfilMarina.Id] = perfilMarina },
        viewerPodeAdministrar: true, viewerId: jaAdmin.UsuarioId);
    var comumVendoAdminVm = new MembroViewModel(jaAdmin, repo);
    comumVendoAdminVm.AplicarPerfil(
        new Dictionary<Guid, PerfilDoEscritorio> { [perfilMarina.Id] = perfilMarina },
        viewerPodeAdministrar: false, viewerId: Guid.NewGuid());
    Capturar("equipe-remover-admin", new MembroView { DataContext = outroAdminVm });
    Capturar("equipe-admin-sou-eu", new MembroView { DataContext = euMesmoVm });
    Console.WriteLine($"remover-admin: sobre outro admin={outroAdminVm.PodeRemoverAdmin} (esperado True), " +
                      $"sobre mim={euMesmoVm.PodeRemoverAdmin} (False), " +
                      $"viewer comum={comumVendoAdminVm.PodeRemoverAdmin} (False), " +
                      $"sobre não-admin={podePromover.PodeRemoverAdmin} (False)");
}

// ----------------------------------------------------------------- salário

// Sem servidor de verdade não dá para logar; uma sessão é forjada por
// reflexão só para esta prévia — o resto do aplicativo nunca faz isso.
void Salario()
{
    var anaId = repo.CriarMembro("Ana Beatriz Souza", "AB", "ana@escritorio.com");
    var ana = repo.ObterMembro(anaId)!;
    var anaUsuarioId = Guid.NewGuid();

    using (var con = banco.Abrir())
    using (var cmd = con.CreateCommand())
    {
        cmd.CommandText = "update membro set usuario_id = $u where id = $id;";
        cmd.Parameters.AddWithValue("$u", anaUsuarioId.ToString());
        cmd.Parameters.AddWithValue("$id", anaId.ToString());
        cmd.ExecuteNonQuery();
    }

    var linhaId = repo.AdicionarLinhaProdutividade("Ana Beatriz Souza", anaId);
    var linha = repo.ListarProdutividade().First(l => l.Id == linhaId);
    linha.RemuneracaoPorHora = true;
    linha.ValorRemuneracao = 90;
    repo.SalvarLinhaProdutividade(linha);

    var tarefaId = repo.ListarTarefasDoQuadro()[0].Tarefa.Id;
    repo.LancarTempo(tarefaId, anaUsuarioId,
        DateTime.Now.AddDays(-3).AddHours(9), DateTime.Now.AddDays(-3).AddHours(17), "");
    repo.LancarTempo(tarefaId, anaUsuarioId,
        DateTime.Now.AddDays(-1).AddHours(9), DateTime.Now.AddDays(-1).AddHours(13), "");

    repo.DefinirChavePix(anaId, "ana@escritorio.com", "E-mail");

    var sessao = new Sessao();
    DefinirPrivado(sessao, "EhAdministrador", true);
    DefinirPrivado(sessao, "Usuario", new UsuarioLogado(Guid.NewGuid(), "admin@escritorio.com"));

    Capturar("salario-admin", new SalarioView { DataContext = new SalarioViewModel(repo, sessao) });

    DefinirPrivado(sessao, "EhAdministrador", false);
    DefinirPrivado(sessao, "Usuario", new UsuarioLogado(anaUsuarioId, "ana@escritorio.com"));

    Capturar("salario-proprio", new SalarioView { DataContext = new SalarioViewModel(repo, sessao) });

    // Conferência do contraste do menu suspenso, aberto à força para a foto.
    var view = new SalarioView { DataContext = new SalarioViewModel(repo, sessao) };
    var janela = new Window { Width = 1280, Height = 820, Background = Avalonia.Media.Brushes.WhiteSmoke, Content = view };
    janela.Show();
    var combo = view.FindDescendantOfType<ComboBox>();
    if (combo is not null) combo.IsDropDownOpen = true;

    janela.CaptureRenderedFrame()?.Save(Path.Combine(pasta, "salario-menu-aberto.png"), new PngBitmapEncoderOptions());
    janela.Close();
}

void DefinirPrivado(object alvo, string propriedade, object? valor) =>
    alvo.GetType().GetProperty(propriedade)!
        .GetSetMethod(nonPublic: true)!.Invoke(alvo, [valor]);

// ------------------------------------------------------------------ tempo

void Tempo()
{
    var tarefas = repo.ListarTarefasDoQuadro();

    // Sem sessão, o identificador de quem usa é o vazio — o mesmo que a tela
    // vai consultar aqui dentro.
    var usuario = Guid.Empty;

    Capturar("tempo-vazio", new TempoView { DataContext = new TempoViewModel(repo) });

    var hoje = DateTime.Today;
    repo.LancarTempo(tarefas[0].Tarefa.Id, usuario, hoje.AddDays(-1).AddHours(9),
                     hoje.AddDays(-1).AddHours(11).AddMinutes(40), "ajustes no corte AA");
    repo.LancarTempo(tarefas[1].Tarefa.Id, usuario, hoje.AddDays(-1).AddHours(14),
                     hoje.AddDays(-1).AddHours(17), "");
    repo.LancarTempo(tarefas[2].Tarefa.Id, usuario, hoje.AddHours(8).AddMinutes(30),
                     hoje.AddHours(12), "revisão do memorial descritivo");

    // Alguns dias a mais, em tarefas diferentes: o gráfico de barras com a
    // linha por cima, e a pizza com mais de uma fatia.
    for (var d = 2; d <= 5; d++)
    {
        repo.LancarTempo(tarefas[d % 3].Tarefa.Id, usuario, hoje.AddDays(-d).AddHours(9),
                         hoje.AddDays(-d).AddHours(9 + d).AddMinutes(15 * d), "");
        repo.LancarTempo(tarefas[(d + 1) % 3].Tarefa.Id, usuario, hoje.AddDays(-d).AddHours(15),
                         hoje.AddDays(-d).AddHours(17), "");
    }

    Capturar("tempo-lista", new TempoView { DataContext = new TempoViewModel(repo) });

    var comForm = new TempoViewModel(repo, administrador: true);
    comForm.NovoLancamentoCommand.Execute(null);
    Capturar("tempo-formulario", new TempoView { DataContext = comForm });

    // Cronômetro correndo há duas horas, para o relógio aparecer com número em
    // todas as casas
    var correndo = repo.IniciarTempo(tarefas[0].Tarefa.Id, usuario);
    repo.AtualizarTempo(correndo, tarefas[0].Tarefa.Id,
                        DateTime.Now.AddHours(-2).AddMinutes(-13).AddSeconds(-42), null, "");
    Capturar("tempo-rodando", new TempoView { DataContext = new TempoViewModel(repo) });

    // O contador de dinheiro por baixo do relógio. Não dá para chegar aqui
    // pelo caminho normal (precisaria de uma sessão de verdade, com token),
    // então o valor por hora é injetado direto no cartão em andamento — só
    // para conferir o desenho, não o cálculo, que já tem dono em
    // RegistroTempoViewModel.
    var comContador = new TempoViewModel(repo);
    var aberto = repo.ObterTempoAberto(usuario)!;
    comContador.EmAndamento = new RegistroTempoViewModel(aberto, new InfoValorHora(85.0));
    Capturar("tempo-rodando-com-contador", new TempoView { DataContext = comContador });

    // Corrigir o que está correndo: troca tarefa, início, descrição e local sem
    // fechar o registro (o fim continua em branco e o cronômetro segue).
    var corrige = new TempoViewModel(repo, administrador: true);
    corrige.CorrigirCommand.Execute(corrige.EmAndamento);
    Capturar("tempo-corrigindo-andamento", new TempoView { DataContext = corrige });

    corrige.TarefaDoFormulario = corrige.Tarefas.First(o => o.Id == tarefas[1].Tarefa.Id);
    corrige.HoraInicio = DateTime.Now.AddHours(-1).ToString("HH:mm");
    corrige.DescricaoDoFormulario = "corrigido durante a contagem";
    corrige.PresencialDoFormulario = false;
    corrige.SalvarCommand.Execute(null);

    var depois = repo.ObterTempoAberto(usuario)!;
    Console.WriteLine($"correção em andamento: erro='{corrige.Erro}', ainda rodando={depois.Registro.EmAndamento}, " +
                      $"tarefa trocada={depois.Registro.TarefaId == tarefas[1].Tarefa.Id}, " +
                      $"remoto={!depois.Registro.Presencial}, desc='{depois.Registro.Descricao}', " +
                      $"início={depois.Registro.Inicio:HH:mm}");

    // Início no futuro é recusado.
    var futuro = new TempoViewModel(repo, administrador: true);
    futuro.CorrigirCommand.Execute(futuro.EmAndamento);
    futuro.HoraInicio = DateTime.Now.AddHours(1).ToString("HH:mm");
    futuro.SalvarCommand.Execute(null);
    Console.WriteLine($"início no futuro: erro='{futuro.Erro}', formulário ainda aberto={futuro.FormularioAberto}");
}

// ---------------------------------------------------------- acompanhamento

// Não há RPC pública aqui dentro (quem grava "briefing_resposta" é sempre o
// visitante anônimo do site), então a resposta é inserida direto no espelho
// descartável, com um bloco gerador de flag para a temperatura ter o que
// calcular.
void Acompanhamento()
{
    var formulario = new FormularioPrecificacao();
    var blocoFlag = new BlocoFormulario
    {
        Tipo = TipoBloco.MultiplaEscolha,
        Rotulo = "Quando pretende iniciar a obra?",
        GeraFlag = true,
        Opcoes =
        [
            new OpcaoBloco { Rotulo = "Já tenho data marcada", TemperaturaValor = 5 },
            new OpcaoBloco { Rotulo = "Nos próximos 3 meses", TemperaturaValor = 4 },
            new OpcaoBloco { Rotulo = "Ainda não sei", TemperaturaValor = 2 }
        ]
    };

    // Para provar o nome sugerido de projeto ("cliente - tipo - obra").
    var tipoProjetoId = repo.CriarTipoDeProjeto("Residencial unifamiliar");
    var blocoTipoProjeto = new BlocoFormulario
    {
        Tipo = TipoBloco.SelecionarTipoDeProjeto
    };
    var blocoTipoDeObra = new BlocoFormulario
    {
        Tipo = TipoBloco.TipoDeObra,
        Opcoes = [new OpcaoBloco { Rotulo = "Reforma" }, new OpcaoBloco { Rotulo = "Construção nova" }]
    };

    // Para provar que um arquivo recebido de verdade (formato novo, com
    // Caminho) aparece pronto para baixar — ver servidor/29_briefing_upload_arquivo.sql.
    var blocoUpload = new BlocoFormulario
    {
        Tipo = TipoBloco.UploadDeArquivo,
        Rotulo = "Plantas ou levantamento existentes",
        SubpastaUpload = "Plantas"
    };

    // Uma pergunta "com imagem", para provar que a ficha do lead mostra a
    // imagem da opção marcada — não só o rótulo dela.
    var blocoEstilo = new BlocoFormulario
    {
        Tipo = TipoBloco.MultiplaEscolhaComImagem,
        Rotulo = "Qual estilo combina mais com você?",
        Opcoes =
        [
            new OpcaoBloco { Rotulo = "Contemporâneo", Imagem = "https://placehold.co/400x400/9E5540/FFFFFF.png?text=Contemporaneo" },
            new OpcaoBloco { Rotulo = "Rústico", Imagem = "https://placehold.co/400x400/6B4A3A/FFFFFF.png?text=Rustico" }
        ]
    };

    formulario.Blocos.Add(blocoFlag);
    formulario.Blocos.Add(blocoEstilo);
    formulario.Blocos.Add(blocoUpload);
    formulario.Blocos.Add(blocoTipoProjeto);
    formulario.Blocos.Add(blocoTipoDeObra);
    repo.SalvarFormularioPrecificacao(formulario);

    var vazio = new AcompanhamentoBriefingViewModel(repo);
    Capturar("acompanhamento-vazio", new AcompanhamentoBriefingView { DataContext = vazio });

    void SemearResposta(string nome, string email, string? opcaoEscolhida, int diasAtras,
        string? opcaoEstilo = null, bool comTipoProjeto = false, bool comArquivo = false)
    {
        var campos = new List<string>();
        if (opcaoEscolhida is not null) campos.Add($"\"{blocoFlag.Id}\":\"{opcaoEscolhida}\"");
        if (opcaoEstilo is not null) campos.Add($"\"{blocoEstilo.Id}\":\"{opcaoEstilo}\"");
        if (comTipoProjeto)
        {
            campos.Add($"\"{blocoTipoProjeto.Id}\":\"{tipoProjetoId}\"");
            campos.Add($"\"{blocoTipoDeObra.Id}\":\"{blocoTipoDeObra.Opcoes[1].Id}\"");
        }
        if (comArquivo)
        {
            campos.Add($$"""
                "{{blocoUpload.Id}}":[{"Nome":"planta-terreo.pdf","Caminho":"empresa-fake/abc-planta-terreo.pdf"}]
                """);
        }
        var respostas = "{" + string.Join(",", campos) + "}";

        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO briefing_resposta (id, nome, email, telefone, endereco, respostas, criado_em)
            VALUES ($id, $nome, $email, '(11) 91234-5678', 'Rua das Flores, 100', $respostas, $criado);
            """;
        cmd.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
        cmd.Parameters.AddWithValue("$nome", nome);
        cmd.Parameters.AddWithValue("$email", email);
        cmd.Parameters.AddWithValue("$respostas", respostas);
        cmd.Parameters.AddWithValue("$criado", DateTime.Now.AddDays(-diasAtras).ToString("o"));
        cmd.ExecuteNonQuery();
    }

    SemearResposta("Fernanda Reis", "fernanda@exemplo.com", blocoFlag.Opcoes[0].Id, 1);
    SemearResposta("Gustavo Lima", "gustavo@exemplo.com", blocoFlag.Opcoes[1].Id, 3);
    SemearResposta("Helena Costa", "helena@exemplo.com", blocoFlag.Opcoes[2].Id, 5);
    SemearResposta("Igor Nunes", "igor@exemplo.com", null, 2, blocoEstilo.Opcoes[0].Id,
        comTipoProjeto: true, comArquivo: true);

    // Carregar() de novo sincroniza as respostas recém-inseridas em leads.
    var quadro = new AcompanhamentoBriefingViewModel(repo);
    Capturar("acompanhamento-quadro", new AcompanhamentoBriefingView { DataContext = quadro });

    quadro.AbrirLead(quadro.Colunas[0].Leads[0]);
    Capturar("acompanhamento-painel-aberto", new AcompanhamentoBriefingView { DataContext = quadro });

    // Corrigida à mão: quem está com o lead na mão discorda do cálculo.
    var idIgor = quadro.Colunas[0].Leads.First(l => l.Nome == "Igor Nunes").Id;
    quadro.AbrirLead(quadro.Colunas[0].Leads.First(l => l.Nome == "Igor Nunes"));
    quadro.Aberto!.NivelManual = TemperaturaLead.Niveis.First(n => n.Valor == 1);
    Capturar("acompanhamento-temperatura-manual", new AcompanhamentoBriefingView { DataContext = quadro });

    // Fechar e reabrir: a correção precisa sobreviver, não só durar
    // enquanto o painel está aberto.
    quadro.FecharPainel();
    var recarregado = new AcompanhamentoBriefingViewModel(repo);
    var igorRecarregado = recarregado.Colunas.SelectMany(c => c.Leads).First(l => l.Id == idIgor);
    Console.WriteLine($"Depois de recarregar: {igorRecarregado.TemperaturaNome} (esperado: Muito Frio)");

    // Criar projeto a partir do lead: nome sugerido e vínculo com o tipo.
    quadro.AbrirLead(quadro.Colunas.SelectMany(c => c.Leads).First(l => l.Id == idIgor));
    Console.WriteLine($"Nome sugerido: {quadro.Aberto!.NomeProjetoSugerido} "
        + "(esperado: Igor Nunes - Residencial unifamiliar - Construção nova)");
    Capturar("acompanhamento-criar-projeto", new AcompanhamentoBriefingView { DataContext = quadro });

    Guid? projetoCriadoId = null;
    var comCriarProjeto = new AcompanhamentoBriefingViewModel(repo, id => projetoCriadoId = id);
    comCriarProjeto.AbrirLead(comCriarProjeto.Colunas.SelectMany(c => c.Leads).First(l => l.Id == idIgor));
    comCriarProjeto.Aberto!.CriarProjetoCommand.Execute(null);

    var criado = projetoCriadoId is { } id2 ? repo.ObterProjeto(id2) : null;
    Console.WriteLine($"Projeto criado: {criado?.Nome} (esperado: Igor Nunes - Residencial unifamiliar - Construção nova)");
    Console.WriteLine($"Tipo vinculado: {criado?.TipoProjetoId == tipoProjetoId} (esperado: True)");

    // O vínculo lead → projeto precisa sobreviver a um recarregamento —
    // é dele que "baixar arquivos" depende para achar a pasta certa.
    var comProjetoRecarregado = new AcompanhamentoBriefingViewModel(repo);
    var leadRecarregado = repo.ListarLeadsDoQuadro().First(l => l.Lead.Id == idIgor);
    Console.WriteLine($"Lead vinculado ao projeto após recarregar: {leadRecarregado.Lead.ProjetoId == projetoCriadoId} (esperado: True)");

    // Arquivo recebido pelo Briefing: precisa aparecer pronto pra baixar,
    // com a subpasta certa — sem nunca ter falado com um Storage de verdade.
    comProjetoRecarregado.AbrirLead(comProjetoRecarregado.Colunas.SelectMany(c => c.Leads).First(l => l.Id == idIgor));
    var arquivo = comProjetoRecarregado.Aberto!.Respostas.SelectMany(r => r.Arquivos).FirstOrDefault();
    Console.WriteLine($"Tem arquivo para baixar: {comProjetoRecarregado.Aberto!.TemArquivosParaBaixar} (esperado: True)");
    Console.WriteLine($"Arquivo: nome={arquivo?.Nome}, subpasta={arquivo?.SubpastaUpload} "
        + "(esperado: nome=planta-terreo.pdf, subpasta=Plantas)");
    Capturar("acompanhamento-arquivos-recebidos", new AcompanhamentoBriefingView { DataContext = comProjetoRecarregado });
}

/// <summary>
/// A pasta automática do lead (servidor/31_lead_pasta_local.sql): dois
/// leads não podem disputar a mesma pasta, e "Criar projeto" precisa herdar
/// a pasta que o automático já criou em vez de abrir uma segunda, vazia.
/// Não exercita <see cref="AcompanhamentoBriefingViewModel.ProcessarLeadsAutomaticamenteAsync"/>
/// de ponta a ponta — isso pediria um Storage de verdade — só a parte que
/// dá para provar sem rede.
/// </summary>
void PastaAutomaticaDoLead()
{
    // Mesmo truque do modo "arquivos": pasta de configuração dentro do
    // %TEMP% desta prévia, nunca a de verdade de quem estiver usando a máquina.
    var pastaConfigPrevia = Path.Combine(Path.GetTempPath(), $"gea-previa-config-{Guid.NewGuid():N}");
    Directory.CreateDirectory(pastaConfigPrevia);
    typeof(ArquivosViewModel).GetField("PastaConfiguracao", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
        .SetValue(null, pastaConfigPrevia);

    var raizPrevia = Path.Combine(Path.GetTempPath(), $"gea-previa-pasta-automatica-{Guid.NewGuid():N}");
    Directory.CreateDirectory(raizPrevia);
    new ArquivosViewModel(repo).DefinirRaizLocal(raizPrevia);

    Directory.CreateDirectory(Path.Combine(raizPrevia, "Julia Prado - Residencial unifamiliar - Reforma"));
    var metodo = typeof(AcompanhamentoBriefingViewModel).GetMethod("NomeDePastaDisponivel",
        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
    var nomeEvitandoColisao = (string)metodo.Invoke(null, [raizPrevia, "Julia Prado - Residencial unifamiliar - Reforma"])!;
    Console.WriteLine($"Nome de pasta sem colidir: {nomeEvitandoColisao} "
        + "(esperado: Julia Prado - Residencial unifamiliar - Reforma (2))");

    var respostaId = Guid.NewGuid();
    using (var con = banco.Abrir())
    using (var cmd = con.CreateCommand())
    {
        cmd.CommandText = """
            INSERT INTO briefing_resposta (id, nome, email, telefone, endereco, respostas, criado_em)
            VALUES ($id, 'Julia Prado', 'julia@exemplo.com', '', '', '{}', $criado);
            """;
        cmd.Parameters.AddWithValue("$id", respostaId.ToString());
        cmd.Parameters.AddWithValue("$criado", DateTime.Now.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    // Simula o que ProcessarLeadsAutomaticamenteAsync já teria feito antes
    // de alguém abrir a ficha e clicar "Criar projeto".
    var quadro = new AcompanhamentoBriefingViewModel(repo);
    var leadJulia = quadro.Colunas.SelectMany(c => c.Leads).First(l => l.Nome == "Julia Prado");
    var pastaJaCriada = "Julia Prado - pasta que o automático já criou";
    Directory.CreateDirectory(Path.Combine(raizPrevia, pastaJaCriada));
    repo.SalvarPastaLocalDoLead(leadJulia.Id, pastaJaCriada);

    var recarregado = new AcompanhamentoBriefingViewModel(repo);
    recarregado.AbrirLead(recarregado.Colunas.SelectMany(c => c.Leads).First(l => l.Nome == "Julia Prado"));
    recarregado.Aberto!.CriarProjetoCommand.Execute(null);

    var leadDepois = repo.ListarLeadsDoQuadro().First(l => l.Resposta.Id == respostaId);
    var projetoDeJulia = leadDepois.Lead.ProjetoId is { } pid ? repo.ObterProjeto(pid) : null;
    Console.WriteLine($"Projeto herdou a pasta já criada pelo automático: {projetoDeJulia?.PastaDriveId == pastaJaCriada} "
        + "(esperado: True)");
}

// -------------------------------------------------------------- planilha

// A leitura de .xlsx e a análise de uma planilha de clientes. A planilha real
// (dados de clientes de verdade) só é lida se estiver na pasta Downloads; o que
// vai ao console são contagens e números de linha, nunca nomes nem documentos.
void Planilhas()
{
    var ok = true;
    void Confere(string o, bool certo)
    {
        Console.WriteLine($"{(certo ? "ok  " : "ERRO")} {o}");
        ok &= certo;
    }

    // ---- nomes
    Confere("caixa alta vira Nome Próprio", ImportacaoDeContatos.ArrumarNome("AWDRY ELLE ABREU BARRETO CARDOSO") == "Awdry Elle Abreu Barreto Cardoso");
    Confere("partículas ficam minúsculas", ImportacaoDeContatos.ArrumarNome("MARCELO DO ESPIRITO SANTO MENDES") == "Marcelo do Espirito Santo Mendes");
    Confere("minúscula no meio é corrigida", ImportacaoDeContatos.ArrumarNome("Wilson da silva Goncalves Júnior") == "Wilson da Silva Goncalves Júnior");
    Confere("siglas de empresa ficam em maiúsculas", ImportacaoDeContatos.ArrumarNome("AYTY ECOVILLA EMPREENDIMENTOS SPE LTDA") == "Ayty Ecovilla Empreendimentos SPE LTDA");
    Confere("ponto final solto sai", ImportacaoDeContatos.ArrumarNome("Mário Fernande Almeida.") == "Mário Fernande Almeida");
    Confere("nome já certo não muda", ImportacaoDeContatos.ArrumarNome("Maria da Penha da Silva Donna") == "Maria da Penha da Silva Donna");

    // ---- linhas sintéticas
    var existentes = new List<Contato> { new() { Nome = "Maria Já Cadastrada", Documento = "52998224725" } };
    IReadOnlyList<IReadOnlyList<string>> planilha =
    [
        ["Column1", "Column2", "Column3", "Column4", "Column5", "Column6"],
        ["nome", "cpf", "telefone", "email", "endereco", "cep"],
        ["João Bom", "529.982.247-25", "(28) 99999-0000", "JOAO@X.COM", "Rua A, 10, Centro, Cachoeiro - ES", "29300-000"],            // 3: mesmo CPF da existente
        ["ANA PAULA LIMA", "111.444.777-35", "28988887777", "ana@x.com", "Rua B, 20", ""],                                           // 4: ok
        ["Beto Doc Ruim", "123.456.789-00", "(28) 99999-1111", "beto@x", "Rua C", "29300000"],                                       // 5: CPF e e-mail ruins
        ["e contratad a", "222.333.444-05", "28999990000", "", "", ""],                                                              // 6: lixo
        ["regime de comunhão parcial de bens", "", "", "", "", ""],                                                                  // 7: lixo
        ["Igor Rodrigues Bonet E", "", "5528999990000", "", "Rua D, CEP 29.300-123", ""],                                            // 8: cortado; CEP no endereço; 55 na frente
        ["Casal Um e Casal Dois", "", "", "", "", ""],                                                                               // 9: duas pessoas
        ["Cristo", "", "", "", "", ""],                                                                                              // 10: uma palavra
        ["TIAGO DE GODOY RODRIGUES EIRELI", "11.222.333/0001-81", "28999998888", "t@x.com", "Av. E", ""],                            // 11: CNPJ
        ["Ana Paula Lima", "", "", "", "", ""],                                                                                      // 12: mesmo nome de uma linha anterior (sem documento)
        ["", "", "", "", "", ""],                                                                                                    // vazia
    ];

    var a = ImportacaoDeContatos.Analisar(planilha, existentes);
    Confere("achou o cabeçalho na SEGUNDA linha (a primeira é lixo)", a.Erro is null && a.ColunasReconhecidas.Count == 6);
    Confere("linha vazia é ignorada", a.Linhas.Count == 10);
    LinhaImportada L(int n) => a.Linhas.First(l => l.LinhaNaPlanilha == n);

    Confere("mesmo CPF de um contato existente: duplicado e desmarcado", L(3).Situacao == SituacaoDaLinha.Duplicado && !L(3).Marcada && L(3).Avisos[0].Contains("Maria Já Cadastrada"));
    Confere("linha certa: marcada, CPF e telefone só com dígitos", L(4).Marcada && L(4).Contato.Documento == "11144477735" && L(4).Contato.Telefone == "28988887777" && L(4).Contato.Nome == "Ana Paula Lima");
    Confere("CPF que não fecha NÃO é gravado como CPF; fica nas observações", L(5).Contato.Documento == "" && L(5).Contato.Observacoes.Contains("123.456.789-00") && L(5).Situacao == SituacaoDaLinha.Atencao);
    Confere("e-mail inválido idem", L(5).Contato.Email == "" && L(5).Contato.Observacoes.Contains("beto@x"));
    Confere("nome que é frase de contrato vem desmarcado", L(6).Situacao == SituacaoDaLinha.Revisar && !L(6).Marcada && L(7).Situacao == SituacaoDaLinha.Revisar);
    Confere("nome terminando em 'E' vem desmarcado", L(8).Situacao == SituacaoDaLinha.Revisar && !L(8).Marcada);
    Confere("CEP escrito dentro do endereço é achado; o 55 do telefone sai", L(8).Contato.Cep == "29300123" && L(8).Contato.Telefone == "28999990000");
    Confere("duas pessoas no mesmo nome: avisa mas importa", L(9).Marcada && L(9).Avisos.Any(x => x.Contains("duas pessoas")));
    Confere("nome de uma palavra só vem desmarcado", L(10).Situacao == SituacaoDaLinha.Revisar);
    Confere("CNPJ válido vira pessoa jurídica", L(11).Contato.Tipo == TipoPessoa.Juridica && L(11).Contato.Documento == "11222333000181");
    Confere("mesmo nome de uma linha anterior, uma delas sem documento: duplicado", L(12).Situacao == SituacaoDaLinha.Duplicado && L(12).ExistenteComNome == "outra linha desta planilha");
    var homonimos = ImportacaoDeContatos.Analisar(
        [["nome", "cpf"], ["Pedro Alves", "529.982.247-25"], ["Pedro Alves", "111.444.777-35"]], []);
    Confere("mesmo nome com documentos DIFERENTES são homônimos, não duplicados", homonimos.Linhas.All(l => l.Situacao != SituacaoDaLinha.Duplicado));
    Confere("endereço em texto livre vai inteiro para o logradouro, com nota", L(4).Contato.Logradouro == "Rua B, 20" && L(4).Contato.Observacoes.Contains("texto livre"));
    Confere("papel é Cliente", a.Linhas.All(l => l.Contato.Papel == PapelContato.Cliente));

    var semNome = ImportacaoDeContatos.Analisar([["cpf", "telefone"], ["1", "2"]], []);
    Confere("planilha sem coluna de nome: erro em português, sem exceção", semNome.Erro is not null && semNome.Erro.Contains("nome"));

    var estruturada = ImportacaoDeContatos.Analisar(
        [["Nome", "CPF", "Cidade", "UF", "Bairro", "Número", "CEP"], ["Zé Antônio Souza", "52998224725", "Vitória", "es", "Centro", "10", "29000-000"]], []);
    Confere("planilha com cidade/UF/bairro: vai para os campos certos, sem nota de texto livre",
        estruturada.Linhas[0].Contato.Cidade == "Vitória" && estruturada.Linhas[0].Contato.Uf == "ES" && estruturada.Linhas[0].Contato.Bairro == "Centro"
        && estruturada.Linhas[0].Contato.Numero == "10" && !estruturada.Linhas[0].Contato.Observacoes.Contains("texto livre"));

    // ---- a leitura de .xlsx
    byte[] XlsxMinimo()
    {
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void E(string nome, string conteudo) { var e = z.CreateEntry(nome); using var w = new StreamWriter(e.Open(), new System.Text.UTF8Encoding(false)); w.Write(conteudo); }
            E("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>");
            E("xl/workbook.xml", "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"A\" sheetId=\"1\" r:id=\"rId7\"/></sheets></workbook>");
            E("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId7\" Type=\"x\" Target=\"worksheets/aba-um.xml\"/></Relationships>");
            E("xl/sharedStrings.xml", "<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><si><t>nome</t></si><si><r><t>Mar</t></r><r><t>ia</t></r></si></sst>");
            E("xl/worksheets/aba-um.xml", "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>" +
                "<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"C1\" t=\"inlineStr\"><is><t>tel</t></is></c></row>" +
                "<row r=\"2\"><c r=\"A2\" t=\"s\"><v>1</v></c><c r=\"D2\"><v>47996898926</v></c></row></sheetData></worksheet>");
        }
        return ms.ToArray();
    }
    var lidas = Planilha.LerPrimeiraAba(XlsxMinimo());
    Confere("lê texto compartilhado, em trechos (rich text), inline e número", lidas[1][0] == "Maria" && lidas[0][2] == "tel" && lidas[1][3] == "47996898926");
    Confere("célula pulada vira vazio, sem deslocar as colunas", lidas[0][1] == "" && lidas[0].Count == 3 && lidas[1].Count == 4);
    Confere("segue a relação do workbook para achar a aba (nome do arquivo livre)", lidas.Count == 2);

    var recusou = false;
    try { Planilha.LerPrimeiraAba([1, 2, 3]); } catch (InvalidDataException) { recusou = true; }
    Confere("arquivo que não é .xlsx: erro claro, sem travar", recusou);

    // ---- a planilha real (se estiver à mão)
    var real = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "Clientes tratados com CEP corrigidos.xlsx");
    if (File.Exists(real))
    {
        var linhas = Planilha.LerPrimeiraAba(File.ReadAllBytes(real));
        var analise = ImportacaoDeContatos.Analisar([.. linhas.Select(l => (IReadOnlyList<string>)l)], []);
        var porSituacao = analise.Linhas.GroupBy(l => l.Situacao).ToDictionary(g => g.Key, g => g.Count());
        Console.WriteLine($"      planilha real: {analise.Linhas.Count} linhas lidas; colunas: {string.Join(", ", analise.ColunasReconhecidas)}");
        Console.WriteLine("      " + string.Join("; ", porSituacao.Select(p => $"{p.Key}: {p.Value}")));
        Console.WriteLine($"      desmarcadas (linhas da planilha): {string.Join(", ", analise.Linhas.Where(l => !l.Marcada).Select(l => l.LinhaNaPlanilha))}");
        Console.WriteLine($"      avisos gerais: {string.Join(" | ", analise.AvisosGerais)}");
        Confere("a planilha real foi lida por inteiro", analise.Erro is null && analise.Linhas.Count == 78);
        Confere("CPFs e CNPJs inválidos nunca viram documento", analise.Linhas.All(l => l.Contato.Documento.Length == 0 || Documentos.CpfValido(l.Contato.Documento) || Documentos.CnpjValido(l.Contato.Documento)));
        Confere("telefones todos com 10 ou 11 dígitos", analise.Linhas.All(l => l.Contato.Telefone.Length is 10 or 11));
    }
    else Console.WriteLine("      (planilha real não encontrada em Downloads; só os testes sintéticos rodaram)");

    Console.WriteLine(ok ? "TUDO CERTO" : "HÁ ERROS");
}

// ------------------------------------------------------ bloqueio de horas

// Só administrador lança hora à mão e corrige dia, início e fim. Todo mundo corrige a
// tarefa, a descrição e o local. A tela do colega comum precisa NÃO TER como mexer no horário.
void BloqueioDeHorasTeste()
{
    var ok = true;
    void Confere(string o, bool certo)
    {
        Console.WriteLine($"{(certo ? "ok  " : "ERRO")} {o}");
        ok &= certo;
    }

    var usuario = Guid.NewGuid();
    var tarefas = repo.ListarTarefasDoQuadro();
    var tarefaA = tarefas[0].Tarefa.Id;
    var tarefaB = tarefas[1].Tarefa.Id;

    // A segunda-feira desta semana: a tela abre na semana de hoje.
    var dia = DateTime.Today.AddDays(-(((int)DateTime.Today.DayOfWeek + 6) % 7));
    var deDia = DateOnly.FromDateTime(dia);
    var id = repo.LancarTempo(tarefaA, usuario, dia.AddHours(9), dia.AddHours(12), "original", presencial: true);

    var comum = new TempoViewModel(repo, administrador: false, usuario: usuario);
    var chefe = new TempoViewModel(repo, administrador: true, usuario: usuario);

    Confere("colega comum: não pode editar horários", !comum.PodeEditarHorarios);
    Confere("administrador: pode", chefe.PodeEditarHorarios);
    Confere("a dica da lista vazia não oferece o '+ lançamento' a quem não pode usá-lo",
        !comum.DicaDaListaVazia.Contains("lançamento") && chefe.DicaDaListaVazia.Contains("lançamento"));

    // ---- lançar à mão
    comum.NovoLancamentoCommand.Execute(null);
    Confere("colega comum: '+ lançamento' não abre o formulário", !comum.FormularioAberto);
    chefe.NovoLancamentoCommand.Execute(null);
    Confere("administrador: abre", chefe.FormularioAberto);
    chefe.CancelarCommand.Execute(null);

    // ---- corrigir: o colega mexe em tudo no formulário, mas só tarefa, descrição e local valem
    comum.Carregar();
    var linha = comum.Registros.First(r => r.Id == id);
    comum.CorrigirCommand.Execute(linha);
    Confere("colega comum: 'corrigir' abre o formulário", comum.FormularioAberto);

    comum.TarefaDoFormulario = comum.Tarefas.First(o => o.Id == tarefaB);
    comum.DescricaoDoFormulario = "descrição nova";
    comum.PresencialDoFormulario = false;
    comum.HoraInicio = "06:00";        // tentativa de mudar o horário
    comum.HoraFim = "20:00";
    comum.DataDoFormulario = new DateTime(2026, 9, 1);
    comum.SalvarCommand.Execute(null);

    var depois = repo.ListarTempo(deDia, deDia.AddDays(6), null)
        .First(r => r.Registro.Id == id).Registro;
    Confere("tarefa, descrição e local mudaram",
        depois.TarefaId == tarefaB && depois.Descricao == "descrição nova" && !depois.Presencial);
    Confere("o horário NÃO mudou (09:00 às 12:00, no mesmo dia)",
        depois.Inicio == dia.AddHours(9) && depois.Fim == dia.AddHours(12));
    Confere("o formulário fechou sem erro", !comum.FormularioAberto && !comum.TemErro);

    // ---- o cronômetro em andamento: tarefa e local livres, início não
    var correndo = repo.IniciarTempo(tarefaA, usuario, presencial: true);
    var inicioCorrendo = repo.ObterTempoAberto(usuario)!.Registro.Inicio;
    comum.Carregar();
    comum.CorrigirCommand.Execute(comum.EmAndamento);
    comum.TarefaDoFormulario = comum.Tarefas.First(o => o.Id == tarefaB);
    comum.PresencialDoFormulario = false;
    comum.HoraInicio = "00:01";
    comum.SalvarCommand.Execute(null);
    var emCurso = repo.ObterTempoAberto(usuario)!.Registro;
    Confere("cronômetro correndo: a tarefa e o local mudaram", emCurso.TarefaId == tarefaB && !emCurso.Presencial);
    Confere("...e o início não", emCurso.Inicio == inicioCorrendo && emCurso.Fim is null);
    repo.PararTempo(correndo);

    // ---- administrador segue podendo corrigir o horário
    chefe.Carregar();
    chefe.CorrigirCommand.Execute(chefe.Registros.First(r => r.Id == id));
    chefe.HoraInicio = "10:00";
    chefe.HoraFim = "11:30";
    chefe.SalvarCommand.Execute(null);
    var doChefe = repo.ListarTempo(deDia, deDia.AddDays(6), null)
        .First(r => r.Registro.Id == id).Registro;
    Confere("administrador: o horário muda (10:00 às 11:30)", doChefe.Inicio == dia.AddHours(10) && doChefe.Fim == dia.AddHours(11.5));

    // ---- a tela
    comum.Carregar();
    comum.CorrigirCommand.Execute(comum.Registros.First(r => r.Id == id));
    Capturar("tempo-correcao-colega", new TempoView { DataContext = comum });

    Console.WriteLine(ok ? "TUDO CERTO" : "HÁ ERROS");
}

// ------------------------------------------------ pedidos de correção de horário

// Quem não é administrador pede a correção de dia/horário; o administrador decide, e
// também corrige e lança hora de outras pessoas. Prova o caminho que a tela percorre.
void SolicitacoesTeste()
{
    var ok = true;
    void Confere(string o, bool certo)
    {
        Console.WriteLine($"{(certo ? "ok  " : "ERRO")} {o}");
        ok &= certo;
    }

    var ana = Guid.NewGuid();
    var chefe = Guid.NewGuid();
    var tarefas = repo.ListarTarefasDoQuadro();
    var tarefaA = tarefas[0].Tarefa.Id;
    var tarefaB = tarefas[1].Tarefa.Id;

    // A segunda-feira desta semana: a tela abre na semana de hoje.
    var dia = DateTime.Today.AddDays(-(((int)DateTime.Today.DayOfWeek + 6) % 7));
    var deDia = DateOnly.FromDateTime(dia);

    var r1 = repo.LancarTempo(tarefaA, ana, dia.AddHours(9), dia.AddHours(12), "r1", presencial: true);
    var r2 = repo.LancarTempo(tarefaA, ana, dia.AddHours(14), dia.AddHours(16), "r2", presencial: true);

    Verao.Core.Modelos.RegistroTempo Ler(Guid id) => repo.ListarTempo(deDia, deDia.AddDays(6), null).First(x => x.Registro.Id == id).Registro;

    var daAna = new TempoViewModel(repo, administrador: false, usuario: ana);
    var doChefe = new TempoViewModel(repo, administrador: true, usuario: chefe);

    // ---- Ana pede para mudar o horário da r1 (e já troca a descrição)
    daAna.Carregar();
    daAna.CorrigirCommand.Execute(daAna.Registros.First(x => x.Id == r1));
    Confere("Ana: 'corrigir' abre o formulário com horário editável", daAna.FormularioAberto && !daAna.PodeEditarHorarios);
    daAna.DescricaoDoFormulario = "r1 revisada";
    daAna.HoraInicio = "08:00";
    daAna.HoraFim = "12:30";
    daAna.MotivoDoPedido = "esqueci de iniciar";
    daAna.SalvarCommand.Execute(null);

    var a1 = Ler(r1);
    Confere("a descrição mudou na hora", a1.Descricao == "r1 revisada");
    Confere("o horário NÃO mudou (09:00 às 12:00)", a1.Inicio == dia.AddHours(9) && a1.Fim == dia.AddHours(12));

    var pedidos = repo.ListarSolicitacoes(ana, administrador: false);
    Confere("nasceu UM pedido pendente", pedidos.Count == 1 && pedidos[0].Pendente);
    Confere("o pedido guarda o que se pede e o que era",
        pedidos[0].NovoInicio == dia.AddHours(8) && pedidos[0].NovoFim == dia.AddHours(12.5)
        && pedidos[0].InicioAnterior == dia.AddHours(9) && pedidos[0].FimAnterior == dia.AddHours(12)
        && pedidos[0].Motivo == "esqueci de iniciar");
    Confere("Ana vê o recado do pedido", daAna.TemRecado && daAna.Recado.Contains("Pedido enviado"));
    Confere("a linha ganha a marca 'correção pedida'", daAna.Registros.First(x => x.Id == r1).PedidoPendente);
    Confere("a r2 não tem marca", !daAna.Registros.First(x => x.Id == r2).PedidoPendente);

    // ---- corrigir SEM mudar o horário não pede nada
    daAna.CorrigirCommand.Execute(daAna.Registros.First(x => x.Id == r2));
    daAna.DescricaoDoFormulario = "r2 revisada";
    daAna.SalvarCommand.Execute(null);
    Confere("sem mudar horário: nenhum pedido novo, e o recado some",
        repo.ListarSolicitacoes(ana, false).Count == 1 && !daAna.TemRecado
        && Ler(r2).Descricao == "r2 revisada");

    // ---- horário inválido: não grava nada (nem a tarefa)
    daAna.CorrigirCommand.Execute(daAna.Registros.First(x => x.Id == r1));
    daAna.TarefaDoFormulario = daAna.Tarefas.First(o => o.Id == tarefaB);
    daAna.HoraInicio = "xx";
    daAna.SalvarCommand.Execute(null);
    Confere("horário inválido: erro, formulário aberto e a tarefa NÃO trocou",
        daAna.TemErro && daAna.FormularioAberto && Ler(r1).TarefaId == tarefaA);
    daAna.CancelarCommand.Execute(null);

    // ---- pedir de novo a mesma hora reescreve o pedido, não empilha
    daAna.CorrigirCommand.Execute(daAna.Registros.First(x => x.Id == r1));
    daAna.HoraInicio = "08:30";
    daAna.SalvarCommand.Execute(null);
    var de2 = repo.ListarSolicitacoes(ana, false);
    Confere("segundo pedido da mesma hora reescreve o primeiro", de2.Count == 1 && de2[0].NovoInicio == dia.AddHours(8.5));

    // ---- o administrador vê o aviso; os demais não
    doChefe.Carregar();
    Confere("administrador: aviso de 1 pedido esperando", doChefe.TemSolicitacoesPendentes && doChefe.SolicitacoesPendentes == 1);
    Confere("Ana não vê aviso de pedidos", !daAna.TemSolicitacoesPendentes);

    // ---- a lista do administrador e a de Ana
    var listaChefe = new SolicitacoesViewModel(repo, administrador: true, usuario: chefe);
    var listaAna = new SolicitacoesViewModel(repo, administrador: false, usuario: ana);
    var outra = Guid.NewGuid();
    var rOutra = repo.LancarTempo(tarefaA, outra, dia.AddHours(9), dia.AddHours(10), "", presencial: true);
    repo.PedirCorrecaoDeHorario(rOutra, outra, dia.AddHours(9), dia.AddHours(11), "outra pessoa");
    listaChefe.Carregar();
    listaAna.Carregar();
    Confere("administrador vê os 2 pedidos do escritório, e decide", listaChefe.Total == 2 && listaChefe.Itens.All(i => i.PodeDecidir));
    Confere("Ana vê SÓ o dela, sem botões de decidir", listaAna.Total == 1 && listaAna.Itens.All(i => !i.PodeDecidir));
    Capturar("solicitacoes-administrador", new SolicitacoesView { DataContext = listaChefe });
    Capturar("solicitacoes-colega", new SolicitacoesView { DataContext = listaAna });

    // ---- aprovar: o horário da hora muda e o pedido fecha
    var avisou = 0;
    listaChefe.AoDecidir = () => avisou++;
    listaChefe.AprovarCommand.Execute(listaChefe.Itens.First(i => i.Solicitante != "Você" && i.Tarefa.Length > 0 && i.De.Contains("09:00") && i.Para.Contains("08:30")));
    var aprovada = Ler(r1);
    Confere("aprovado: a hora passou para 08:30 às 12:00 (o fim não foi pedido de novo)",
        aprovada.Inicio == dia.AddHours(8.5) && aprovada.Fim == dia.AddHours(12));
    Confere("o pedido ficou aprovado, com quem decidiu", repo.ListarSolicitacoes(chefe, true)
        .Any(s => s.Situacao == "aprovada" && s.DecididoPor == chefe && s.RegistroId == r1));
    Confere("a tela de Tempo foi avisada", avisou == 1);
    Confere("sobra 1 pedido pendente", listaChefe.Pendentes == 1);

    // ---- recusar: a hora fica como está (sem janela de pergunta: a captura fechou a de mentira)
    listaChefe.Confirmar = (_, _, _) => Task.FromResult(true);
    listaChefe.RecusarCommand.Execute(listaChefe.Itens.First(i => i.Pendente));
    Confere("recusado: a hora da outra pessoa continua 09:00 às 10:00",
        Ler(rOutra).Inicio == dia.AddHours(9) && Ler(rOutra).Fim == dia.AddHours(10));
    Confere("nada mais pendente", repo.ContarSolicitacoesPendentes() == 0);

    // ---- aprovar de novo o que já foi decidido não faz nada
    var jaDecidido = repo.ListarSolicitacoes(chefe, true).First(s => s.Situacao == "aprovada");
    Confere("decidir duas vezes é recusado", repo.AprovarSolicitacao(jaDecidido.Id, chefe) is not null);

    // ---- horário que não cabe mais: nada é gravado
    var rCurta = repo.LancarTempo(tarefaA, ana, dia.AddHours(17), dia.AddHours(18), "", presencial: true);
    repo.PedirCorrecaoDeHorario(rCurta, ana, dia.AddHours(19), null, "");
    var pCurta = repo.ListarSolicitacoes(chefe, true).First(s => s.RegistroId == rCurta);
    Confere("pediu início depois do fim da hora (já fechada): aprovar recusa com mensagem",
        repo.AprovarSolicitacao(pCurta.Id, chefe) is not null
        && Ler(rCurta).Inicio == dia.AddHours(17)
        && repo.ListarSolicitacoes(chefe, true).First(s => s.Id == pCurta.Id).Pendente);

    // ---- hora excluída: o pedido some da lista e do contador (e aprovar avisa)
    repo.ExcluirTempo(rCurta);
    Confere("hora excluída: o pedido sai da lista e do contador",
        repo.ContarSolicitacoesPendentes() == 0 && repo.ListarSolicitacoes(chefe, true).All(s => s.Id != pCurta.Id));
    Confere("hora excluída: aprovar avisa e não grava",
        repo.AprovarSolicitacao(pCurta.Id, chefe) is { } m && m.Contains("excluída"));

    // ---- administrador corrige e exclui hora de outra pessoa
    doChefe.Carregar();
    var linhaDaAna = doChefe.Registros.First(x => x.Id == r2);
    Confere("administrador: a hora da Ana é mexível, e não é dele", linhaDaAna.PodeMexer && !linhaDaAna.Meu);
    doChefe.CorrigirCommand.Execute(linhaDaAna);
    Confere("o título diz de quem é a hora", doChefe.TituloDoFormulario.StartsWith("CORRIGIR LANÇAMENTO DE "));
    doChefe.HoraInicio = "13:00";
    doChefe.SalvarCommand.Execute(null);
    Confere("administrador corrigiu o horário da Ana direto", Ler(r2).Inicio == dia.AddHours(13) && Ler(r2).UsuarioId == ana);
    Confere("...e sem pedido nenhum", repo.ContarSolicitacoesPendentes() == 0);

    // ---- administrador lança hora para outra pessoa (que tem ficha com login)
    var membro = repo.CriarMembro("Bia da Equipe", "BE");
    var bia = Guid.NewGuid();
    using (var con = banco.Abrir())
    using (var cmd = con.CreateCommand())
    {
        cmd.CommandText = "update membro set usuario_id = $u where id = $id;";
        cmd.Parameters.AddWithValue("$u", bia.ToString());
        cmd.Parameters.AddWithValue("$id", membro.ToString());
        cmd.ExecuteNonQuery();
    }

    doChefe.Carregar();
    doChefe.NovoLancamentoCommand.Execute(null);
    Confere("o seletor 'de quem é a hora' aparece e lista a Bia",
        doChefe.EscolhendoPessoa && doChefe.PessoasDoFormulario.Any(o => o.UsuarioId == bia));
    doChefe.PessoaDoFormulario = doChefe.PessoasDoFormulario.First(o => o.UsuarioId == bia);
    doChefe.TarefaDoFormulario = doChefe.Tarefas.First(o => o.Id == tarefaA);
    doChefe.DataDoFormulario = dia.AddDays(1);
    doChefe.HoraInicio = "09:00";
    doChefe.HoraFim = "10:15";
    doChefe.SalvarCommand.Execute(null);
    var daBia = repo.ListarTempo(deDia, deDia.AddDays(6), null, usuarioId: bia);
    Confere("a hora lançada ficou em nome da Bia (1h15)",
        daBia.Count == 1 && daBia[0].Registro.Duracao == TimeSpan.FromMinutes(75));

    // ---- o formulário de quem não é administrador não tem o seletor
    daAna.Carregar();
    Confere("Ana não vê o seletor de pessoa", !daAna.EscolhendoPessoa);

    Capturar("tempo-pedido-colega", new TempoView { DataContext = daAna });
    daAna.CorrigirCommand.Execute(daAna.Registros.First(x => x.Id == r1));
    Capturar("tempo-correcao-colega-pedido", new TempoView { DataContext = daAna });

    Console.WriteLine(ok ? "TUDO CERTO" : "HÁ ERROS");
}

// ------------------------------------------------------------ sugestões

// A tela de Sugestões pelo caminho da pessoa: escrever, votar, trocar o voto,
// apagar. Duas pessoas (e um administrador) no mesmo banco descartável.
async Task SugestoesTeste()
{
    var ok = true;
    void Confere(string o, bool certo)
    {
        Console.WriteLine($"{(certo ? "ok  " : "ERRO")} {o}");
        ok &= certo;
    }

    var ana = Guid.NewGuid();
    var bia = Guid.NewGuid();
    var chefe = Guid.NewGuid();

    var daAna = new SugestoesViewModel(repo, usuario: ana);
    var daBia = new SugestoesViewModel(repo, usuario: bia);
    var doChefe = new SugestoesViewModel(repo, usuario: chefe);

    Confere("começa vazia", daAna.Total == 0 && !daAna.TemItens);

    daAna.Texto = "   ";
    Confere("texto em branco não pode ser enviado", !daAna.PodeEnviar);

    daAna.Texto = "Um botão para exportar as horas em planilha";
    Confere("texto escrito: pode enviar", daAna.PodeEnviar);
    daAna.EnviarCommand.Execute(null);
    Confere("enviada: aparece na lista, o campo limpa e há um recado", daAna.Total == 1 && daAna.Texto == "" && daAna.Recado.Length > 0);
    Confere("anônima: a sugestão não tem nome de autor nem data para mostrar",
        typeof(SugestaoItem).GetProperty("AutorNome") is null && typeof(SugestaoItem).GetProperty("QuandoTexto") is null);
    var colunasDaTabela = new List<string>();
    using (var con = banco.Abrir())
    using (var cmd = con.CreateCommand())
    {
        cmd.CommandText = "select name from pragma_table_info('sugestao');";
        using var r = cmd.ExecuteReader();
        while (r.Read()) colunasDaTabela.Add(r.GetString(0));
    }
    Confere("e o nome nem é guardado no banco", !colunasDaTabela.Contains("autor_nome"));

    daAna.Texto = "Modo escuro manual para o fim do dia";
    daAna.EnviarCommand.Execute(null);
    daAna.Texto = new string('x', 900);
    daAna.EnviarCommand.Execute(null);
    daAna.OrdenarCommand.Execute("data");
    Confere("o limite de 600 caracteres vale no banco", daAna.Itens.Max(i => i.Texto.Length) == 600);

    daBia.Carregar();
    Confere("a colega vê as três", daBia.Total == 3);

    // votos
    daBia.OrdenarCommand.Execute("votos");
    var primeira = daBia.Itens.First(i => i.Texto.StartsWith("Um botão"));
    daBia.CurtirCommand.Execute(primeira);
    var vista = daBia.Itens.First(i => i.Texto.StartsWith("Um botão"));
    Confere("curtir: 1 like e o voto é meu", vista is { Likes: 1, Deslikes: 0, Curti: true });
    daAna.Carregar();
    Confere("o contador é o mesmo para quem não votou",
        daAna.Itens.First(i => i.Texto.StartsWith("Um botão")) is { Likes: 1, Curti: false, NaoCurti: false });

    daBia.CurtirCommand.Execute(vista);
    Confere("curtir de novo tira o voto", daBia.Itens.First(i => i.Texto.StartsWith("Um botão")) is { Likes: 0, Curti: false });

    daBia.CurtirCommand.Execute(daBia.Itens.First(i => i.Texto.StartsWith("Um botão")));
    daBia.NaoCurtirCommand.Execute(daBia.Itens.First(i => i.Texto.StartsWith("Um botão")));
    Confere("trocar para deslike: o like some e vira deslike (um voto só por pessoa)",
        daBia.Itens.First(i => i.Texto.StartsWith("Um botão")) is { Likes: 0, Deslikes: 1, NaoCurti: true });

    var votosDaBia = 0;
    using (var con = banco.Abrir())
    using (var cmd = con.CreateCommand())
    {
        cmd.CommandText = "select count(*) from sugestao_voto where usuario_id = $u;";
        cmd.Parameters.AddWithValue("$u", bia.ToString());
        votosDaBia = (int)(long)cmd.ExecuteScalar()!;
    }
    Confere("no banco: uma linha só por pessoa e sugestão, com id previsível",
        votosDaBia == 1 && Repositorio.IdDoVoto(primeira.Id, bia) == Repositorio.IdDoVoto(primeira.Id, bia)
        && Repositorio.IdDoVoto(primeira.Id, bia) != Repositorio.IdDoVoto(primeira.Id, ana));

    // outra sugestão com mais votos
    var escuro = daAna.Itens.First(i => i.Texto.StartsWith("Modo escuro"));
    daBia.Carregar();
    daBia.CurtirCommand.Execute(daBia.Itens.First(i => i.Texto.StartsWith("Modo escuro")));
    doChefe.Carregar();
    doChefe.CurtirCommand.Execute(doChefe.Itens.First(i => i.Texto.StartsWith("Modo escuro")));
    daAna.Carregar();
    daAna.CurtirCommand.Execute(daAna.Itens.First(i => i.Texto.StartsWith("Modo escuro")));
    daBia.Carregar();
    Confere("mais votadas: a de 3 likes vem primeiro e a de deslike por último",
        daBia.Itens[0].Texto.StartsWith("Modo escuro") && daBia.Itens[0].Likes == 3 && daBia.Itens[^1].Deslikes == 1);
    daBia.OrdenarCommand.Execute("data");
    Confere("mais recentes: a última escrita vem primeiro", daBia.Itens[0].Texto.Length == 600);

    // apagar
    Confere("quem não escreveu não pode apagar", daBia.Itens.All(i => !i.PodeApagar));
    Confere("o autor pode apagar as próprias", daAna.Itens.All(i => i.PodeApagar));
    doChefe.Carregar();
    Confere("nem administrador apaga o que é de outra pessoa (a lista atravessa escritórios)", doChefe.Itens.All(i => !i.PodeApagar));

    await daAna.ApagarCommand.ExecuteAsync(daAna.Itens.First(i => i.Texto.StartsWith("Modo escuro")));
    long apagadaNoBanco = -1, linhaNoBanco = -1;
    using (var con = banco.Abrir())
    using (var cmd = con.CreateCommand())
    {
        cmd.CommandText = "select apagada from sugestao where id = $s;";
        cmd.Parameters.AddWithValue("$s", escuro.Id.ToString());
        apagadaNoBanco = (long)(cmd.ExecuteScalar() ?? -1L);
        cmd.CommandText = "select count(*) from sugestao where id = $s;";
        linhaNoBanco = (long)cmd.ExecuteScalar()!;
    }
    Confere("apagar só MARCA a linha (nada é removido: a remoção não chega a outros escritórios)",
        daAna.Total == 2 && apagadaNoBanco == 1 && linhaNoBanco == 1);
    daBia.Carregar();
    Confere("e some da lista dos outros", daBia.Itens.All(i => i.Id != escuro.Id));

    // tirar o voto grava 0 e NÃO apaga a linha
    var algum = daBia.Itens[0];
    daBia.CurtirCommand.Execute(algum);
    daBia.Carregar();
    daBia.CurtirCommand.Execute(daBia.Itens.First(i => i.Id == algum.Id));
    long valorDoVoto = -9;
    using (var con = banco.Abrir())
    using (var cmd = con.CreateCommand())
    {
        cmd.CommandText = "select valor from sugestao_voto where sugestao_id = $s and usuario_id = $u;";
        cmd.Parameters.AddWithValue("$s", algum.Id.ToString());
        cmd.Parameters.AddWithValue("$u", bia.ToString());
        valorDoVoto = (long)(cmd.ExecuteScalar() ?? -9L);
    }
    Confere("tirar o voto grava 0 (a linha fica, para a mudança chegar aos outros escritórios)", valorDoVoto == 0);
    daBia.Carregar();
    Confere("e o voto zero não conta nem como like nem como deslike",
        daBia.Itens.First(i => i.Id == algum.Id) is { Curti: false, NaoCurti: false });

    // a tela
    daBia.Carregar();
    daBia.OrdenarCommand.Execute("votos");
    Confere("a ordem escolhida (mais votadas) vale na hora da captura", daBia.PorVotos && !daBia.PorData);
    Capturar("sugestoes-lista", new SugestoesView { DataContext = daBia });

    Console.WriteLine(ok ? "TUDO CERTO" : "HÁ ERROS");
}

async Task ImportacaoNaTela()
{
    var ok = true;
    void Confere(string o, bool certo)
    {
        Console.WriteLine($"{(certo ? "ok  " : "ERRO")} {o}");
        ok &= certo;
    }

    string[][] linhas =
    [
        ["nome", "cpf", "telefone", "email", "endereco", "cep"],
        ["MARIA IMPORTADA SILVA", "529.982.247-25", "(28) 99999-0000", "maria@x.com", "Rua A, 10, Centro", "29300-000"],
        ["Beto Doc Ruim", "123.456.789-00", "28999991111", "", "Rua C", ""],
        ["Cristo", "", "", "", "", ""],
        ["JOSE JA CADASTRADO", "111.444.777-35", "", "", "", ""],
    ];

    byte[] Xlsx()
    {
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void E(string nome, string conteudo) { var e = z.CreateEntry(nome); using var w = new StreamWriter(e.Open(), new System.Text.UTF8Encoding(false)); w.Write(conteudo); }
            E("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>");
            E("xl/workbook.xml", "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"A\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            E("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"x\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
            var sb = new System.Text.StringBuilder("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
            for (var r = 0; r < linhas.Length; r++)
            {
                sb.Append($"<row r=\"{r + 1}\">");
                for (var c = 0; c < linhas[r].Length; c++)
                    sb.Append($"<c r=\"{(char)('A' + c)}{r + 1}\" t=\"inlineStr\"><is><t>{System.Security.SecurityElement.Escape(linhas[r][c])}</t></is></c>");
                sb.Append("</row>");
            }
            sb.Append("</sheetData></worksheet>");
            E("xl/worksheets/sheet1.xml", sb.ToString());
        }
        return ms.ToArray();
    }

    // Um contato que já existe, para a linha ser reconhecida como duplicada.
    var jaExiste = repo.CriarContato("Jose Ja Cadastrado");
    var jc = repo.ListarContatos().First(c => c.Id == jaExiste);
    jc.Documento = "11144477735";
    repo.SalvarContato(jc);

    var antes = repo.ListarContatos().Count;
    var vm = new ContatosViewModel(repo);
    vm.EscolherPlanilha = () => Task.FromResult<ArquivoEscolhido?>(new ArquivoEscolhido("clientes.xlsx", Xlsx()));

    Confere("lista aparece antes de importar", vm.MostrandoLista && !vm.ImportacaoAberta);

    await vm.ImportarPlanilhaCommand.ExecuteAsync(null);
    Confere("abre a conferência e esconde a lista", vm.ImportacaoAberta && !vm.MostrandoLista && vm.LinhasDaImportacao.Count == 4);
    Confere("ler a planilha NÃO grava nada", repo.ListarContatos().Count == antes);
    Capturar("importacao-conferencia", new ContatosView { DataContext = vm });
    // A tela refaz a ligação do seletor de arquivo ao receber o modelo; a janela
    // da captura já fechou, então o falso volta a ser o do teste.
    vm.EscolherPlanilha = () => Task.FromResult<ArquivoEscolhido?>(new ArquivoEscolhido("clientes.xlsx", Xlsx()));

    var porNome = vm.LinhasDaImportacao.ToDictionary(l => l.Linha.Contato.Nome);
    Confere("nome arrumado e marcado", porNome.ContainsKey("Maria Importada Silva") && porNome["Maria Importada Silva"].Marcada);
    Confere("uma palavra só vem desmarcada (Revisar)", !porNome["Cristo"].Marcada && porNome["Cristo"].EhRevisar);
    Confere("quem já existe vem desmarcado (Já existe)", porNome.Values.Any(l => l.EhDuplicado && !l.Marcada));

    vm.MarcarTodasAsDaImportacaoCommand.Execute(null);
    Confere("'marcar todas' não marca duplicado", vm.LinhasDaImportacao.Where(l => l.EhDuplicado).All(l => !l.Marcada)
        && vm.LinhasDaImportacao.Where(l => !l.EhDuplicado).All(l => l.Marcada));
    porNome["Cristo"].Marcada = false;
    Confere("botão mostra quantos entram", vm.PodeImportar && vm.TextoDoBotaoImportar == "Importar 2 contatos");

    vm.CancelarImportacaoCommand.Execute(null);
    Confere("cancelar volta à lista sem gravar", vm.MostrandoLista && repo.ListarContatos().Count == antes);

    await vm.ImportarPlanilhaCommand.ExecuteAsync(null);
    vm.DesmarcarTodasAsDaImportacaoCommand.Execute(null);

    Confere("nada marcado: botão desligado", !vm.PodeImportar);
    foreach (var l in vm.LinhasDaImportacao.Where(l => l.Linha.Contato.Nome is "Maria Importada Silva" or "Beto Doc Ruim")) l.Marcada = true;
    vm.ConfirmarImportacaoCommand.Execute(null);

    var depois = repo.ListarContatos();
    Confere("entraram só os 2 marcados", depois.Count == antes + 2 && !vm.ImportacaoAberta && vm.Total == depois.Count);
    var maria = depois.FirstOrDefault(c => c.Nome == "Maria Importada Silva");
    var beto = depois.FirstOrDefault(c => c.Nome == "Beto Doc Ruim");
    Confere("Maria com CPF, telefone e papel de cliente", maria is { Documento: "52998224725", Telefone: "28999990000", Papel: PapelContato.Cliente });
    Confere("CPF inválido do Beto NÃO virou documento; ficou nas observações", beto is { Documento: "" } && beto.Observacoes.Contains("123.456.789-00"));
    Confere("quem não foi marcado não entrou", depois.All(c => c.Nome != "Cristo"));
    Confere("recado ao usuário", vm.TemRecadoDaImportacao && vm.RecadoDaImportacao.Contains("2 contatos importados"));
    Capturar("importacao-concluida", new ContatosView { DataContext = vm });

    // arquivo que não é planilha (o seletor falso entra de novo, pelo mesmo motivo de cima)
    vm.EscolherPlanilha = () => Task.FromResult<ArquivoEscolhido?>(new ArquivoEscolhido("x.xlsx", [1, 2, 3]));
    await vm.ImportarPlanilhaCommand.ExecuteAsync(null);
    Confere("arquivo estragado: recado claro, sem abrir conferência", !vm.ImportacaoAberta && vm.RecadoDaImportacao.Contains("planilha"));

    Console.WriteLine(ok ? "TUDO CERTO" : "HÁ ERROS");
}

// -------------------------------------------------------------- documentos

// O motor que preenche modelos .docx: número por extenso, o catálogo de
// campos, e — o que mais importa — o marcador que o Word parte em pedaços.
void TestarMotorDeDocumentos()
{
    var ok = true;
    void Confere(string o, bool certo)
    {
        Console.WriteLine($"{(certo ? "ok  " : "ERRO")} {o}");
        ok &= certo;
    }

    // ---- por extenso
    var casos = new (long N, string Esperado)[]
    {
        (0, "zero"), (1, "um"), (11, "onze"), (21, "vinte e um"), (100, "cem"), (101, "cento e um"),
        (999, "novecentos e noventa e nove"), (1000, "mil"), (1001, "mil e um"), (1100, "mil e cem"),
        (1234, "mil duzentos e trinta e quatro"), (2500, "dois mil e quinhentos"),
        (12345, "doze mil trezentos e quarenta e cinco"), (100000, "cem mil"),
        (1_000_000, "um milhão"), (1_200_000, "um milhão e duzentos mil"),
        (2_300_500, "dois milhões, trezentos mil e quinhentos"), (1_000_000_000, "um bilhão"),
    };
    foreach (var (n, esperado) in casos)
    {
        var obtido = Extenso.Numero(n);
        Confere($"{n:N0} -> \"{obtido}\"", obtido == esperado);
    }

    var moedas = new (decimal V, string Esperado)[]
    {
        (0m, "zero reais"), (1m, "um real"), (2m, "dois reais"), (1500m, "mil e quinhentos reais"),
        (1.01m, "um real e um centavo"), (0.5m, "cinquenta centavos"), (0.01m, "um centavo"),
        (1_000_000m, "um milhão de reais"), (2_000_000m, "dois milhões de reais"),
        (1234.56m, "mil duzentos e trinta e quatro reais e cinquenta e seis centavos"),
        (17448.64m, "dezessete mil quatrocentos e quarenta e oito reais e sessenta e quatro centavos"),
    };
    foreach (var (v, esperado) in moedas)
    {
        var obtido = Extenso.Moeda(v);
        Confere($"R$ {v} -> \"{obtido}\"", obtido == esperado);
    }

    Confere("data por extenso", Extenso.Data(new DateOnly(2026, 10, 11)) == "11 de outubro de 2026");
    Confere("dia 1 é '1º'", Extenso.Data(new DateOnly(2026, 3, 1)) == "1º de março de 2026");

    Confere("lê '1500'", Extenso.TentarLerMoeda("1500", out var m1) && m1 == 1500m);
    Confere("lê '1.500,50'", Extenso.TentarLerMoeda("1.500,50", out var m2) && m2 == 1500.50m);
    Confere("lê 'R$ 1.500,50'", Extenso.TentarLerMoeda("R$ 1.500,50", out var m3) && m3 == 1500.50m);
    Confere("'1.234' sem vírgula é mil duzentos e trinta e quatro", Extenso.TentarLerMoeda("1.234", out var m4) && m4 == 1234m);
    Confere("'12.5' é doze e meio", Extenso.TentarLerMoeda("12.5", out var m5) && m5 == 12.5m);
    Confere("texto que não é dinheiro é recusado", !Extenso.TentarLerMoeda("abc", out _) && !Extenso.TentarLerMoeda("", out _) && !Extenso.TentarLerMoeda("-5", out _));

    // ---- catálogo
    var contexto = new ContextoDoDocumento
    {
        Escritorio = new Dictionary<string, string>
        {
            ["nome"] = "ESCRITORIO DE EXEMPLO", ["cnpj"] = "12345678000195", ["email"] = "contato@manu.com",
            ["telefone"] = "28999990000", ["logradouro"] = "Rua das Palmeiras", ["numero"] = "100",
            ["bairro"] = "Centro", ["cidade"] = "Cachoeiro", ["uf"] = "ES", ["cep"] = "29300000"
        },
        Contato = new Contato
        {
            Nome = "Maria Souza", Documento = "12345678909", Email = "maria@x.com", Telefone = "28988887777",
            Logradouro = "Av. Brasil", Numero = "55", Complemento = "apto 3", Bairro = "Jardim", Cidade = "Vitória", Uf = "ES", Cep = "29000000"
        },
        Projeto = new Projeto { Nome = "Casa Souza", Codigo = "CSZ", Cliente = "Maria Souza", AreaConstruida = 180.5, Entrega = new DateOnly(2027, 2, 15) },
        TipoDoProjeto = "Residencial",
        GeradoPor = "Mayckon Vares",
        Hoje = new DateTime(2026, 10, 11)
    };
    var campos = CatalogoDeCampos.Resolver(contexto);
    Confere("hoje", campos["hoje"] == "11/10/2026" && campos["hoje.extenso"] == "11 de outubro de 2026");
    Confere("cpf formatado e tipo", campos["contato.documento"] == "123.456.789-09" && campos["contato.tipo_documento"] == "CPF");
    Confere("cnpj do escritório formatado", campos["escritorio.cnpj"] == "12.345.678/0001-95");
    Confere("endereço sem vírgulas sobrando", campos["contato.endereco"] == "Av. Brasil, 55, apto 3, Jardim, Vitória/ES, CEP 29000-000");
    Confere("área e datas do projeto", campos["projeto.area"] == "180,50 m²" && campos["projeto.entrega"] == "15/02/2027");
    Confere("projeto sem início fica vazio", campos["projeto.inicio"] == "");
    Confere("catálogo: toda chave resolve", CatalogoDeCampos.Todos.All(c => campos.ContainsKey(c.Chave)));
    Confere("chave com espaço e maiúscula é reconhecida", CatalogoDeCampos.EhConhecida("  Contato.NOME ") && !CatalogoDeCampos.EhConhecida("valor total"));

    var vazio = CatalogoDeCampos.Resolver(new ContextoDoDocumento());
    Confere("sem contato e sem projeto, tudo vazio e nada quebra", vazio["contato.nome"] == "" && vazio["projeto.nome"] == "" && vazio["contato.tipo_documento"] == "");

    // ---- os modelos de exemplo
    var exemplos = ModelosDeExemplo.Todos();
    Confere("4 modelos de exemplo", exemplos.Count == 4);
    foreach (var e in exemplos)
    {
        Confere($"exemplo '{e.Nome}' é um .docx válido", Docx.EhValido(e.Docx, out var motivo));
        var cs = Docx.Campos(e.Docx);
        Console.WriteLine($"      campos: {string.Join(", ", cs.Select(c => (c.Conhecido ? "" : "*") + c.Chave))}");
    }

    var contrato = exemplos[0].Docx;
    var camposContrato = Docx.Campos(contrato);
    var manuais = Gerador.CamposManuais(camposContrato);
    Confere("contrato: manuais são valor total, forma de pagamento e foro (o '.extenso' não pede à parte)",
        manuais.Select(c => c.Chave).OrderBy(x => x).SequenceEqual(["cidade do foro", "forma de pagamento", "valor total"]));

    var digitados = new Dictionary<string, string>
    {
        ["valor total"] = "17.448,64", ["forma de pagamento"] = "30% na assinatura e o restante em 4 parcelas", ["cidade do foro"] = "Cachoeiro de Itapemirim"
    };
    var pronto = Docx.Preencher(contrato, Gerador.Montar(campos, digitados));
    var textoPronto = TextoDoDocx(pronto);
    Confere("contrato gerado: nenhum marcador sobrou", !textoPronto.Contains("{{"));
    Confere("contrato: valor e extenso", textoPronto.Contains("17.448,64 (dezessete mil quatrocentos e quarenta e oito reais e sessenta e quatro centavos)"));
    Confere("contrato: dados do cliente e do escritório", textoPronto.Contains("Maria Souza") && textoPronto.Contains("12.345.678/0001-95") && textoPronto.Contains("CPF sob o nº 123.456.789-09"));
    Confere("contrato: data por extenso", textoPronto.Contains("11 de outubro de 2026."));
    Confere("contrato gerado ainda é um .docx válido", Docx.EhValido(pronto, out _));

    var faltando = Docx.Preencher(contrato, Gerador.Montar(campos, new Dictionary<string, string>()));
    Confere("campo manual não digitado fica visível no documento", TextoDoDocx(faltando).Contains("{{Valor total}}"));

    var semDado = Gerador.ConhecidosSemDado(Docx.Campos(contrato), CatalogoDeCampos.Resolver(new ContextoDoDocumento { Escritorio = contexto.Escritorio, Hoje = contexto.Hoje }));
    Confere("aviso de campos conhecidos sem dado (sem cliente e sem projeto)", semDado.Any(c => c.Chave == "contato.nome") && semDado.Any(c => c.Chave == "projeto.nome"));

    // ---- o marcador que o Word parte em pedaços
    byte[] ComCorpo(string corpo, string? cabecalho = null)
    {
        using var origem = new ZipArchive(new MemoryStream(contrato), ZipArchiveMode.Read);
        using var saida = new MemoryStream();
        using (var destino = new ZipArchive(saida, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var e in origem.Entries)
            {
                var n = destino.CreateEntry(e.FullName);
                using var w = n.Open();
                if (e.FullName == "word/document.xml")
                {
                    var xml = $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>{corpo}</w:body></w:document>";
                    var b = System.Text.Encoding.UTF8.GetBytes(xml); w.Write(b, 0, b.Length);
                }
                else { using var r = e.Open(); r.CopyTo(w); }
            }
            if (cabecalho is not null)
            {
                var h = destino.CreateEntry("word/header1.xml");
                using var w = h.Open();
                var b = System.Text.Encoding.UTF8.GetBytes($"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><w:hdr xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">{cabecalho}</w:hdr>");
                w.Write(b, 0, b.Length);
            }
        }
        return saida.ToArray();
    }

    string R(string t, bool negrito = false) =>
        $"<w:r>{(negrito ? "<w:rPr><w:b/></w:rPr>" : "")}<w:t xml:space=\"preserve\">{t}</w:t></w:r>";
    string P(params string[] runs) => "<w:p>" + string.Concat(runs) + "</w:p>";
    Func<string, string?> Valores(params (string K, string V)[] pares) =>
        chave => pares.FirstOrDefault(x => x.K == chave) is { K: not null } par ? par.V : null;

    var partido = ComCorpo(P(R("Olá, "), R("{{", true), R("contato", true), R(".nome"), R("}}"), R("! Tudo bem?")));
    var r1 = Docx.Preencher(partido, Valores(("contato.nome", "Maria")));
    Confere("marcador partido em 5 pedaços é achado e trocado", TextoDoDocx(r1) == "Olá, Maria! Tudo bem?");
    var xmlR1 = XmlDoDocx(r1);
    Confere("o valor herdou a formatação (negrito) do pedaço onde o marcador começou",
        Regex.IsMatch(xmlR1, @"<w:b\s*/></w:rPr><w:t[^>]*>Maria</w:t>"));
    Confere("Campos() também acha o marcador partido", Docx.Campos(partido).Select(c => c.Chave).SequenceEqual(["contato.nome"]));

    var dois = ComCorpo(P(R("A {{x"), R("}} e {{y}} B")));
    Confere("dois marcadores, um terminando e outro começando no mesmo pedaço",
        TextoDoDocx(Docx.Preencher(dois, Valores(("x", "1"), ("y", "2")))) == "A 1 e 2 B");

    var colados = ComCorpo(P(R("{{a}}{{b}}{{a}}")));
    Confere("marcadores colados e repetidos", TextoDoDocx(Docx.Preencher(colados, Valores(("a", "X"), ("b", "-")))) == "X-X");

    var comEspacos = ComCorpo(P(R("{{  Contato.Nome  }}")));
    Confere("espaço e maiúscula dentro das chaves não atrapalham", TextoDoDocx(Docx.Preencher(comEspacos, Valores(("contato.nome", "Ana")))) == "Ana");

    var emTabela = ComCorpo("<w:tbl><w:tr><w:tc>" + P(R("Cliente: {{contato.nome}}")) + "</w:tc></w:tr></w:tbl>");
    Confere("marcador dentro de tabela", TextoDoDocx(Docx.Preencher(emTabela, Valores(("contato.nome", "Rui")))) == "Cliente: Rui");

    var comCabecalho = ComCorpo(P(R("corpo")), P(R("{{escritorio.nome}} — página")));
    var rCab = Docx.Preencher(comCabecalho, Valores(("escritorio.nome", "MANU")));
    using (var z = new ZipArchive(new MemoryStream(rCab), ZipArchiveMode.Read))
    {
        using var rd = new StreamReader(z.GetEntry("word/header1.xml")!.Open());
        var h = rd.ReadToEnd();
        Confere("marcador no cabeçalho", h.Contains("MANU — página") && !h.Contains("{{"));
    }

    var comQuebra = ComCorpo(P(R("Endereço: {{x}}.")));
    var rQuebra = Docx.Preencher(comQuebra, Valores(("x", "Rua A\nBairro B")));
    Confere("quebra de linha no valor vira <w:br/> e continua um .docx válido", XmlDoDocx(rQuebra).Contains("<w:br />") || XmlDoDocx(rQuebra).Contains("<w:br/>"));
    Confere("texto com a quebra", TextoDoDocx(rQuebra) == "Endereço: Rua ABairro B.");

    var perigoso = Docx.Preencher(ComCorpo(P(R("{{x}}"))), Valores(("x", "A & B < C > \"d\" \u0001\u0008 fim\ttab")));
    Confere("caracteres especiais e de controle não quebram o XML", Docx.EhValido(perigoso, out _) && TextoDoDocx(perigoso) == "A & B < C > \"d\"  fim tab");

    var original = new ZipArchive(new MemoryStream(contrato), ZipArchiveMode.Read).Entries.Select(e => e.FullName).ToList();
    var depois = new ZipArchive(new MemoryStream(pronto), ZipArchiveMode.Read).Entries.Select(e => e.FullName).ToList();
    Confere("o .zip mantém os mesmos arquivos, na mesma ordem", original.SequenceEqual(depois));

    Confere("lixo não é .docx", !Docx.EhValido([1, 2, 3, 4, 5], out var motivoLixo) && motivoLixo.Length > 0);
    using (var ms = new MemoryStream())
    {
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true)) z.CreateEntry("outra-coisa.txt");
        Confere("zip qualquer (sem document.xml) não é .docx", !Docx.EhValido(ms.ToArray(), out _));
    }

    Confere("nome do arquivo", Gerador.NomeDoArquivo("Contrato de prestação", "Maria / Souza", new DateTime(2026, 10, 11)) == "Contrato de prestação - Maria Souza - 2026-10-11.docx");
    Confere("nome do arquivo sem cliente", Gerador.NomeDoArquivo("Recibo", null, new DateTime(2026, 10, 11)) == "Recibo - 2026-10-11.docx");

    Console.WriteLine(ok ? "TUDO CERTO" : "HÁ ERROS");
}

// A tela de Documentos pelo caminho de verdade: os mesmos comandos dos botões,
// com as caixas de arquivo trocadas por respostas prontas.
async Task DocumentosTela()
{
    var ok = true;
    void Confere(string o, bool certo)
    {
        Console.WriteLine($"{(certo ? "ok  " : "ERRO")} {o}");
        ok &= certo;
    }

    var vm = new DocumentosViewModel(repo, administrador: true);
    var perguntas = new List<string>();
    var resposta = true;
    var abertos = new List<string>();
    vm.AbrirNoSistema = caminho => abertos.Add(caminho);
    Func<string, Task<string?>> aoSalvar = _ => Task.FromResult<string?>(null);
    Func<Task<ArquivoEscolhido?>> aoEscolher = () => Task.FromResult<ArquivoEscolhido?>(null);

    // Mostrar a tela numa janela religa as caixas da própria tela (é o que ela faz
    // ao receber o modelo) e apaga as respostas prontas: religa-se depois de cada foto.
    void Fakes()
    {
        vm.Confirmar = (t, m, c) => { perguntas.Add(m); return Task.FromResult(resposta); };
        vm.EscolherOndeSalvar = nome => aoSalvar(nome);
        vm.EscolherDocx = () => aoEscolher();
    }
    Fakes();
    vm.DadosDoEscritorio = new Dictionary<string, string>
    {
        ["nome"] = "ESCRITORIO DE EXEMPLO", ["cnpj"] = "12345678000195", ["email"] = "contato@manu.com",
        ["telefone"] = "28999990000", ["logradouro"] = "Rua das Palmeiras", ["numero"] = "100", ["bairro"] = "Centro",
        ["cidade"] = "Cachoeiro", ["uf"] = "ES", ["cep"] = "29300000"
    };

    Capturar("documentos-vazio", new DocumentosView { DataContext = vm });
    Fakes();
    Confere("sem modelos: a tela diz isso", vm.SemModelos && !vm.TemModelos);

    // ---- quem não é administrador não mexe nos modelos
    var comum = new DocumentosViewModel(repo, administrador: false);
    comum.CriarExemplosCommand.Execute(null);
    await comum.ImportarCommand.ExecuteAsync(null);
    Confere("quem não administra não cria exemplos nem importa", comum.SemModelos && !comum.FormularioAberto);
    Capturar("documentos-vazio-sem-admin", new DocumentosView { DataContext = comum });
    Confere("sem modelos, a tela é o convite (e sem a grade de painéis vazios)", vm.MostrarConvite && !vm.MostrarGrade);
    Confere("sem modelos, quem não administra não vê o catálogo de campos", !comum.PodeVerCatalogo);

    // ---- exemplos
    vm.CriarExemplosCommand.Execute(null);
    Confere("4 exemplos criados", vm.Modelos.Count == 4);
    vm.CriarExemplosCommand.Execute(null);
    Confere("pedir de novo não duplica", vm.Modelos.Count == 4 && vm.Recado.Contains("já estão"));
    Confere("com modelos, a tela passa à grade dos passos e o botão de exemplos vai para o alto",
        !vm.MostrarConvite && vm.MostrarGrade && vm.MostrarExemplosNoCabecalho);
    Capturar("documentos-escolher", new DocumentosView { DataContext = vm });
    Fakes();

    // ---- o cliente e o projeto
    var contatoId = repo.CriarContato("Maria Souza");
    var contatoCriado = repo.ListarContatos().First(c => c.Id == contatoId);
    contatoCriado.Documento = "12345678909"; contatoCriado.Email = "maria@x.com"; contatoCriado.Telefone = "28988887777";
    contatoCriado.Logradouro = "Av. Brasil"; contatoCriado.Numero = "55"; contatoCriado.Bairro = "Jardim";
    contatoCriado.Cidade = "Vitória"; contatoCriado.Uf = "ES"; contatoCriado.Cep = "29000000";
    repo.SalvarContato(contatoCriado);
    var casa = repo.ListarProjetos().First(p => p.Codigo == "RVN");
    casa.ContatoId = contatoId;
    casa.Cliente = "Maria Souza";
    casa.AreaConstruida = 180.5;
    repo.SalvarProjeto(casa);
    vm.Carregar();

    var contrato = vm.Modelos.First(m => m.Categoria == "Contrato");
    vm.EscolherCommand.Execute(contrato);
    Confere("escolher o modelo lê os campos: três manuais", vm.CamposManuais.Count == 3);
    Confere("sem projeto e sem cliente, os campos automáticos aparecem sem dado", vm.CamposAutomaticos.Any(c => c.SemDado));

    vm.ProjetoEscolhido = vm.Projetos.First(o => o.Id == casa.Id);
    Confere("escolher o projeto escolhe o cliente dele", vm.ContatoEscolhido?.Id == contatoId);
    var nomeCliente = vm.CamposAutomaticos.First(c => c.Marcador == "{{contato.nome}}");
    Confere("e o campo mostra o valor que vai entrar", nomeCliente.Valor == "Maria Souza");
    Confere("área do projeto formatada", vm.CamposAutomaticos.Any(c => c.Marcador == "{{projeto.area}}" && c.Valor == "180,50 m²"));

    vm.CamposManuais.First(c => c.Chave == "valor total").Valor = "17.448,64";
    vm.CamposManuais.First(c => c.Chave == "forma de pagamento").Valor = "30% na assinatura e 4 parcelas";
    Confere("o campo de valor explica o extenso", vm.CamposManuais.First(c => c.Chave == "valor total").TemDica);
    Confere("o resumo do que o Verão preenche diz quantos campos ficaram sem dado",
        vm.TemAutomaticoSemDado && vm.ResumoSemDado.Contains("sem dado") && !vm.AutomaticosAbertos);
    Capturar("documentos-gerar", new DocumentosView { DataContext = vm });
    Fakes();
    vm.AlternarAutomaticosCommand.Execute(null);
    Confere("'Conferir' abre a lista do que foi preenchido sozinho", vm.AutomaticosAbertos && vm.TextoDosAutomaticos == "Esconder");
    Capturar("documentos-gerar-conferindo", new DocumentosView { DataContext = vm });
    Fakes();
    vm.AlternarAutomaticosCommand.Execute(null);
    vm.AlternarCatalogoCommand.Execute(null);
    Confere("o catálogo de campos abre e fecha, e começa fechado", vm.CatalogoAberto && vm.TextoDoCatalogo == "Esconder os campos");
    Capturar("documentos-catalogo", new DocumentosView { DataContext = vm });
    Fakes();
    vm.AlternarCatalogoCommand.Execute(null);

    // ---- gerar, com campo manual faltando: pergunta primeiro
    var pastaSaida = Path.Combine(Path.GetTempPath(), $"verao-docs-{Guid.NewGuid():N}");
    Directory.CreateDirectory(pastaSaida);
    aoSalvar = nome => Task.FromResult<string?>(Path.Combine(pastaSaida, nome));

    resposta = false;
    await vm.GerarCommand.ExecuteAsync(null);
    Console.WriteLine($"      [recado: {vm.Recado}] [perguntas: {perguntas.Count}] [ocupado {vm.Ocupado}]");
    Confere("com campos sem dado, pergunta antes de gerar", perguntas.Count == 1 && perguntas[0].Contains("Cidade do foro"));
    Confere("recusou: nada foi gerado", Directory.GetFiles(pastaSaida).Length == 0 && vm.Gerados.Count == 0);

    vm.CamposManuais.First(c => c.Chave == "cidade do foro").Valor = "Cachoeiro de Itapemirim";
    perguntas.Clear();
    resposta = true;
    await vm.GerarCommand.ExecuteAsync(null);
    var arquivos = Directory.GetFiles(pastaSaida);
    Console.WriteLine("      [pergunta] " + (perguntas.Count > 0 ? perguntas[0].Replace((char)10, (char)124) : "(nenhuma)"));
    Confere("só pergunta pelo que falta (o projeto não tem tipo), e não pelo que já foi digitado",
        perguntas.Count == 1 && perguntas[0].Contains("Tipo do projeto") && !perguntas[0].Contains("Cidade do foro"));
    Confere("gerou um .docx com o nome 'Modelo - Cliente - data'",
        arquivos.Length == 1 && Path.GetFileName(arquivos[0]).StartsWith("Contrato de prestação de serviços - Maria Souza - "));

    var bytes = File.ReadAllBytes(arquivos[0]);
    var texto = TextoDoDocx(bytes);
    Confere("o arquivo gerado é um .docx válido e sem marcador sobrando", Docx.EhValido(bytes, out _) && !texto.Contains("{{"));
    Confere("tem o cliente, o escritório, o valor e o extenso",
        texto.Contains("Maria Souza") && texto.Contains("12.345.678/0001-95") && texto.Contains("17.448,64 (dezessete mil quatrocentos e quarenta e oito reais e sessenta e quatro centavos)"));
    Confere("tem o projeto e a área (e o tipo, sem dado, ficou em branco)", texto.Contains("Residência Vila Nova") && texto.Contains("180,50 m²") && texto.Contains("()"));
    Confere("histórico registrou o documento", vm.Gerados.Count == 1 && vm.Gerados[0].ModeloNome == "Contrato de prestação de serviços");
    Confere("o botão Abrir aponta para o arquivo gerado", vm.TemUltimoArquivo && vm.UltimoArquivo == arquivos[0]);
    vm.AbrirUltimoCommand.Execute(null);
    vm.AbrirPastaDoUltimoCommand.Execute(null);
    Confere("abrir e abrir pasta chegam ao sistema", abertos.SequenceEqual([arquivos[0], pastaSaida]));
    Capturar("documentos-gerado", new DocumentosView { DataContext = vm });
    Fakes();

    // ---- nunca sobrescreve
    var livre1 = DocumentosViewModel.CaminhoLivre(pastaSaida, Path.GetFileName(arquivos[0]));
    File.WriteAllText(livre1, "x");
    var livre2 = DocumentosViewModel.CaminhoLivre(pastaSaida, Path.GetFileName(arquivos[0]));
    Confere("se o nome já existe, vira '(2)', depois '(3)'; nunca sobrescreve",
        livre1.EndsWith("(2).docx") && livre2.EndsWith("(3).docx"));

    // ---- cancelar a caixa de salvar não gera nada
    aoSalvar = _ => Task.FromResult<string?>(null);
    var antes = vm.Gerados.Count;
    await vm.GerarCommand.ExecuteAsync(null);
    Confere("cancelar o 'salvar como' não gera nem registra", vm.Gerados.Count == antes);

    // ---- recibo: o extenso pede o valor, não o extenso
    vm.EscolherCommand.Execute(vm.Modelos.First(m => m.Categoria == "Recibo"));
    Confere("recibo: pede valor recebido e a que se refere",
        vm.CamposManuais.Select(c => c.Chave).OrderBy(x => x).SequenceEqual(["referente a", "valor recebido"]));

    // ---- importar um .docx do escritório
    var seu = ModelosDeExemplo.Todos()[2].Docx;
    aoEscolher = () => Task.FromResult<ArquivoEscolhido?>(new ArquivoEscolhido("Aditivo de prazo.docx", seu));
    await vm.ImportarCommand.ExecuteAsync(null);
    Console.WriteLine($"      [import] aberto={vm.FormularioAberto} nome='{vm.NomeDoForm}' recado='{vm.Recado}'");
    Confere("importar abre o formulário já com o nome do arquivo", vm.FormularioAberto && vm.NomeDoForm == "Aditivo de prazo");
    vm.CategoriaDoForm = "Outro";
    vm.DescricaoDoForm = "Aditivo de prazo de entrega";
    vm.SalvarFormularioCommand.Execute(null);
    Confere("salvar cria o modelo e o deixa escolhido", vm.Modelos.Count == 5 && vm.ModeloEscolhido?.Nome == "Aditivo de prazo");

    aoEscolher = () => Task.FromResult<ArquivoEscolhido?>(new ArquivoEscolhido("lixo.docx", [1, 2, 3, 4]));
    await vm.ImportarCommand.ExecuteAsync(null);
    Confere("arquivo que não é .docx é recusado com o motivo", !vm.FormularioAberto && vm.Recado.Contains("não é um documento do Word"));

    aoEscolher = () => Task.FromResult<ArquivoEscolhido?>(new ArquivoEscolhido("grande.docx", new byte[DocumentoModelo.TamanhoMaximoEmBytes + 1]));
    await vm.ImportarCommand.ExecuteAsync(null);
    Confere("arquivo grande demais é recusado", !vm.FormularioAberto && vm.Recado.Contains("limite"));

    // ---- editar dados, trocar arquivo, baixar, excluir
    vm.EditarDadosCommand.Execute(null);
    vm.NomeDoForm = "Aditivo contratual";
    vm.SalvarFormularioCommand.Execute(null);
    Confere("editar dados renomeia", vm.Modelos.Any(m => m.Nome == "Aditivo contratual") && vm.Modelos.Count == 5);

    aoEscolher = () => Task.FromResult<ArquivoEscolhido?>(new ArquivoEscolhido("novo.docx", ModelosDeExemplo.Todos()[0].Docx));
    await vm.SubstituirArquivoCommand.ExecuteAsync(null);
    Confere("trocar o arquivo mantém o nome e atualiza os campos", vm.ModeloEscolhido?.Nome == "Aditivo contratual" && vm.CamposManuais.Count == 3);

    var baixado = Path.Combine(pastaSaida, "baixado.docx");
    aoSalvar = _ => Task.FromResult<string?>(baixado);
    await vm.BaixarCommand.ExecuteAsync(null);
    Confere("baixar grava o .docx do modelo", File.Exists(baixado) && Docx.EhValido(File.ReadAllBytes(baixado), out _));

    resposta = false;
    await vm.ExcluirCommand.ExecuteAsync(null);
    Confere("recusar a exclusão não apaga", vm.Modelos.Count == 5);
    resposta = true;
    await vm.ExcluirCommand.ExecuteAsync(null);
    Confere("confirmar apaga o modelo", vm.Modelos.Count == 4 && vm.ModeloEscolhido is null);
    Confere("o histórico do que foi gerado com um modelo continua depois de ele ser apagado", vm.Gerados.Count >= 1);

    try { Directory.Delete(pastaSaida, true); } catch { }
    Console.WriteLine(ok ? "TUDO CERTO" : "HÁ ERROS");
}

string XmlDoDocx(byte[] docx)
{
    using var z = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
    using var r = new StreamReader(z.GetEntry("word/document.xml")!.Open());
    return r.ReadToEnd();
}

string TextoDoDocx(byte[] docx) =>
    string.Concat(System.Xml.Linq.XDocument.Parse(XmlDoDocx(docx))
        .Descendants(System.Xml.Linq.XName.Get("t", "http://schemas.openxmlformats.org/wordprocessingml/2006/main"))
        .Select(t => t.Value));

// ------------------------------------------------------------------ logo

// A logo nova (01.svg) redesenhada à mão: círculo + dois traços, com as sombras.
// Serve para ver como ela fica sobre as cores do Verão e em tamanho pequeno.
Canvas ArteDaLogo(bool comSombra, bool grossa = false)
{
    var traco = Avalonia.Media.Color.Parse("#AF5141");
    var sol = Avalonia.Media.Color.Parse("#E1A55D");

    // Em 16 ou 32 px o traço de 6 (de 160) vira meio pixel e some: a versão
    // pequena engrossa os traços e tira a sombra, que só vira mancha.
    var espessuraCurva = grossa ? 12.5 : 6;
    var espessuraAro = grossa ? 9 : 5;

    Avalonia.Controls.Shapes.Path Curva(string d) => new()
    {
        Data = Avalonia.Media.Geometry.Parse(d),
        Stroke = new Avalonia.Media.SolidColorBrush(traco),
        StrokeThickness = espessuraCurva,
        StrokeLineCap = Avalonia.Media.PenLineCap.Round,
        StrokeJoin = Avalonia.Media.PenLineJoin.Round
    };

    var curvas = new Canvas { Width = 160, Height = 160 };
    var c1 = Curva("M136.35,48.73c-.52-.03-1.03-.06-1.55-.07-6.08-.2-11.99.53-17.59,2.07-23.57,6.48-41.56,27.27-43.31,53.03-.19,2.84-.18,5.65.03,8.4");
    var c2 = Curva("M47.14,82.12c15.52,1.05,27.26,14.49,26.21,30.01");
    var grupo = new Canvas { Width = 160, Height = 160 };
    grupo.Children.Add(c1);
    grupo.Children.Add(c2);
    if (comSombra)
        grupo.Effect = new Avalonia.Media.DropShadowEffect { OffsetX = 10, OffsetY = 5, BlurRadius = 8, Color = Avalonia.Media.Colors.Black, Opacity = 0.3 };

    var disco = new Avalonia.Controls.Shapes.Ellipse
    {
        Width = 101.68, Height = 101.68,
        Fill = new Avalonia.Media.SolidColorBrush(sol),
        Stroke = new Avalonia.Media.SolidColorBrush(traco),
        StrokeThickness = espessuraAro
    };
    Canvas.SetLeft(disco, 74.49 - 50.84);
    Canvas.SetTop(disco, 80 - 50.84);

    curvas.Children.Add(disco);
    curvas.Children.Add(grupo);
    return curvas;
}

Control LogoNova(double lado, bool comSombra = true) =>
    new Viewbox { Width = lado, Height = lado, Child = ArteDaLogo(comSombra, grossa: lado <= 32) };

// Gera um PNG por tamanho do .ico, com fundo transparente.
void GerarFramesDoIcone(string pastaSaida)
{
    Directory.CreateDirectory(pastaSaida);
    foreach (var n in new[] { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 })
    {
        var pequeno = n <= 32;
        var arte = ArteDaLogo(comSombra: !pequeno, grossa: pequeno);

        // A arte ocupa uns 3/4 do quadrado de 160; um enquadramento mais fechado
        // aproveita os pixels. Sem sombra (até 32 px) o desenho vai de x=21 a 140
        // e quase não sobra margem. Com sombra, o desenho INCLUI a sombra (que
        // cai para a direita e para baixo, até uns 148 e 140), então o
        // enquadramento é deslocado para o centro dele: sem isso, aumentar o
        // zoom cortaria a sombra de um lado só.
        var k = pequeno ? 1.32 : n <= 48 ? 1.24 : 1.27;
        var (cx, cy) = pequeno ? (80.3, 80.0) : (83.0, 81.5);
        var raiz = new Viewbox
        {
            Width = n, Height = n,
            Child = new Border
            {
                Width = 160, Height = 160,
                RenderTransformOrigin = new Avalonia.RelativePoint(0.5, 0.5, Avalonia.RelativeUnit.Relative),
                RenderTransform = new Avalonia.Media.TransformGroup
                {
                    Children =
                    {
                        new Avalonia.Media.TranslateTransform(80 - cx, 80 - cy),
                        new Avalonia.Media.ScaleTransform(k, k)
                    }
                },
                Child = arte
            }
        };
        raiz.Measure(new Size(n, n));
        raiz.Arrange(new Rect(0, 0, n, n));

        var rtb = new RenderTargetBitmap(new PixelSize(n, n), new Vector(96, 96));
        rtb.Render(raiz);
        rtb.Save(Path.Combine(pastaSaida, $"{n}.png"));
    }
}

void Logo()
{
    Control Fundo(string cor, string rotulo, string corTexto, double[] lados)
    {
        var linha = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 16, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        foreach (var l in lados) linha.Children.Add(LogoNova(l, comSombra: l >= 48));
        var coluna = new StackPanel { Spacing = 14 };
        coluna.Children.Add(new TextBlock { Text = rotulo, Foreground = Avalonia.Media.Brush.Parse(corTexto), FontSize = 13 });
        coluna.Children.Add(linha);
        return new Border { Background = Avalonia.Media.Brush.Parse(cor), Padding = new Thickness(24), Child = coluna };
    }

    var painel = new StackPanel();
    painel.Children.Add(Fundo("#F6F3EE", "sobre o Fundo claro do Verão", "#1F1B18", [200, 64, 32, 16]));
    painel.Children.Add(Fundo("#A65B44", "sobre o terracota (cabeçalho dos módulos)", "#FFFFFF", [200, 64, 32, 16]));
    painel.Children.Add(Fundo("#1B181D", "sobre o modo noite", "#F0EAE5", [200, 64, 32, 16]));
    painel.Children.Add(Fundo("#FFFFFF", "sobre branco (Windows, instalador)", "#1F1B18", [200, 64, 32, 16]));

    var janela = new Window { Width = 560, Height = 1000, Content = painel };
    janela.Show();
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    janela.CaptureRenderedFrame()?.Save(Path.Combine(pasta, "logo-nova.png"), new PngBitmapEncoderOptions());
    janela.Close();
}

// ------------------------------------------------------------------ saúde

// As três correções de saúde: o registro de erros, a atualização que não refaz
// tudo a cada aviso, e as listas virtualizadas.
void Saude()
{
    var ok = true;
    void Confere(string o, bool certo)
    {
        Console.WriteLine($"{(certo ? "ok  " : "ERRO")} {o}");
        ok &= certo;
    }

    // ---- registro de erros
    var pastaLog = Path.Combine(Path.GetTempPath(), $"verao-log-{Guid.NewGuid():N}");
    Registro.Erro("antes de iniciar", new Exception("não deve ir a lugar nenhum"));
    Confere("sem Iniciar, nada é escrito (o pré-visualizador não suja a pasta de ninguém)", !Directory.Exists(pastaLog));

    Registro.Iniciar(pastaLog);
    var arquivo = Directory.GetFiles(pastaLog, "verao-*.log").Single();
    Registro.Erro("teste", new InvalidOperationException("falha de mentira"));
    Registro.Erro("teste", new InvalidOperationException("falha de mentira"));
    Registro.Erro("teste", new InvalidOperationException("falha de mentira"));
    var texto = File.ReadAllText(arquivo);
    Confere("o erro vai para o arquivo, com a pilha", texto.Contains("[teste] falha de mentira") && texto.Contains("InvalidOperationException"));
    Confere("o mesmo erro repetido vira uma linha só", texto.Split("falha de mentira").Length - 1 == 2 /* mensagem + o texto da exceção */);

    using (Registro.Fazendo("operação lenta de mentira", limiteMs: 50)) Thread.Sleep(120);
    using (Registro.Fazendo("operação rápida", limiteMs: 50)) { }
    texto = File.ReadAllText(arquivo);
    Confere("operação lenta deixa linha de AVISO com a duração", texto.Contains("operação lenta de mentira levou"));
    Confere("operação rápida não deixa nada", !texto.Contains("operação rápida"));

    Registro.Fazendo("x").Dispose();
    Confere("o que se está fazendo volta ao normal depois de terminar", Registro.Atual == "");
    using (Registro.Fazendo("fase")) Confere("durante a operação, ela é a atual", Registro.Atual == "fase");

    // arquivo velho sai sozinho (só os do próprio aplicativo, com mais de 30 dias)
    var velho = Path.Combine(pastaLog, "verao-2020-01-01.log");
    File.WriteAllText(velho, "antigo");
    File.SetLastWriteTime(velho, DateTime.Now.AddDays(-60));
    Registro.Iniciar(pastaLog);
    Confere("log com mais de 30 dias é removido ao abrir", !File.Exists(velho));
    Registro.Parar();
    try { Directory.Delete(pastaLog, true); } catch { }

    // ---- o vigia: tela travada deixa prova, com o nome do que travou
    var pastaVigia = Path.Combine(Path.GetTempPath(), $"verao-vigia-{Guid.NewGuid():N}");
    Registro.Iniciar(pastaVigia);
    Verao.App.Vigia.Iniciar();
    Thread.Sleep(1200);
    using (Registro.Fazendo("bloqueio de teste", limiteMs: 99999)) Thread.Sleep(2600);
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    Thread.Sleep(400);
    var textoVigia = File.ReadAllText(Directory.GetFiles(pastaVigia, "verao-*.log").Single());
    Confere("tela travada por 2,6 s: o vigia registra o travamento e o que estava sendo feito",
        textoVigia.Contains("[travou]") && textoVigia.Contains("bloqueio de teste"));
    Registro.Parar();
    try { Directory.Delete(pastaVigia, true); } catch { }

    // ---- quadro: uma recarga = uma montagem
    var tarefasVm = new TarefasViewModel(repo);
    var refeitas = 0;
    tarefasVm.Colunas.CollectionChanged += (_, e) =>
    {
        if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset) refeitas++;
    };

    tarefasVm.RecarregarProjetos();
    tarefasVm.RecarregarEquipe();
    tarefasVm.Carregar();
    var antes = refeitas;
    refeitas = 0;
    tarefasVm.RecarregarTudo();
    Confere($"o sincronismo refaz o quadro UMA vez (antes eram {antes})", refeitas == 1 && antes >= 3);

    // ---- só a tela aberta é refeita; as outras esperam
    var main = new MainViewModel(repo);
    var projetosTela = main.Sections.Select(s => s.Conteudo).OfType<ProjetosViewModel>().Single();
    var tarefasTela = main.Sections.Select(s => s.Conteudo).OfType<TarefasViewModel>().Single();
    main.SelectedSection = main.Sections.First(s => s.Title == "Tarefas");

    var projetosAntes = projetosTela.Projetos.Count;
    var tarefasAntes = tarefasTela.Colunas.Sum(c => c.Tarefas.Count);
    repo.CriarProjeto("Chegou do servidor");
    repo.CriarTarefa("Chegou do servidor", repo.ListarColunas()[0].Id);

    main.RecarregarTudo();
    Confere("a tela aberta (Tarefas) se atualiza na hora", tarefasTela.Colunas.Sum(c => c.Tarefas.Count) == tarefasAntes + 1);
    Confere("a que está fechada (Projetos) espera", projetosTela.Projetos.Count == projetosAntes);

    main.SelectedSection = main.Sections.First(s => s.Title == "Projetos");
    Confere("ao abrir a tela que esperava, ela se atualiza", projetosTela.Projetos.Count == projetosAntes + 1);

    // ---- rajada de avisos: nada acontece na hora
    var tarefasAntes2 = tarefasTela.Colunas.Sum(c => c.Tarefas.Count);
    main.SelectedSection = main.Sections.First(s => s.Title == "Tarefas");
    repo.CriarTarefa("Segunda chegada", repo.ListarColunas()[0].Id);
    for (var i = 0; i < 5; i++) main.SolicitarRecarga();
    Confere("cinco avisos seguidos não refazem nada na hora", tarefasTela.Colunas.Sum(c => c.Tarefas.Count) == tarefasAntes2);

    Thread.Sleep(1800);
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    Confere("depois da calmaria, uma atualização só",
        tarefasTela.Colunas.Sum(c => c.Tarefas.Count) == tarefasAntes2 + 1);

    // ---- listas virtualizadas (o ganho está no modo "carga")
    Confere("Tempo, Entradas/Saídas e quadro usam painel virtualizado",
        File.ReadAllText(Path.Combine(raiz!, "..", "src", "Verao.App", "Views", "TempoView.axaml")).Contains("<VirtualizingStackPanel")
        && File.ReadAllText(Path.Combine(raiz!, "..", "src", "Verao.App", "Views", "EntradasSaidasView.axaml")).Contains("<VirtualizingStackPanel")
        && File.ReadAllText(Path.Combine(raiz!, "..", "src", "Verao.App", "Views", "TarefasView.axaml")).Contains("<VirtualizingStackPanel"));

    Console.WriteLine(ok ? "TUDO CERTO" : "HÁ ERROS");
}

// ------------------------------------------------------------ carga e tempo

// Quanto custa abrir e refazer cada tela com o volume de um escritório depois
// de um ou dois anos de uso. Não prova nada: mede. É o que diz se um
// travamento vem do banco/telas ou de outra parte.
void Carga()
{
    var cron = System.Diagnostics.Stopwatch.StartNew();
    string Marca(string o) { var t = cron.ElapsedMilliseconds; cron.Restart(); return $"{t,6} ms  {o}"; }

    var colunas = repo.ListarColunas();
    var gente = new List<Guid>();
    for (var i = 0; i < 6; i++)
    {
        var m = repo.CriarMembro($"Pessoa {i + 1}");
        var u = Guid.NewGuid();
        gente.Add(u);
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "update membro set usuario_id = $u where id = $m;";
        cmd.Parameters.AddWithValue("$u", u.ToString());
        cmd.Parameters.AddWithValue("$m", m.ToString());
        cmd.ExecuteNonQuery();
    }

    var projetos = Enumerable.Range(0, 60).Select(i => repo.CriarProjeto($"Projeto {i}", $"P{i:00}")).ToList();
    var tarefas = new List<Guid>();
    for (var i = 0; i < 1500; i++)
        tarefas.Add(repo.CriarTarefa($"Tarefa {i}", colunas[i % colunas.Count].Id, projetos[i % projetos.Count]));
    Console.WriteLine(Marca("semear 60 projetos e 1500 tarefas"));

    var hoje = DateTime.Today;
    var rnd = new Random(7);
    using (var con = banco.Abrir())
    using (var tx = con.BeginTransaction())
    {
        for (var i = 0; i < 9000; i++)
        {
            var dia = hoje.AddDays(-rnd.Next(0, 540));
            var ini = dia.AddHours(8 + rnd.Next(0, 8));
            using var cmd = con.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "insert into registro_tempo (id, tarefa_id, usuario_id, inicio, fim, descricao, criado_em, presencial) values ($i,$t,$u,$a,$b,'',$a,1);";
            cmd.Parameters.AddWithValue("$i", Guid.NewGuid().ToString());
            cmd.Parameters.AddWithValue("$t", tarefas[rnd.Next(tarefas.Count)].ToString());
            cmd.Parameters.AddWithValue("$u", gente[rnd.Next(gente.Count)].ToString());
            cmd.Parameters.AddWithValue("$a", ini.ToString("o"));
            cmd.Parameters.AddWithValue("$b", ini.AddMinutes(30 + rnd.Next(0, 240)).ToString("o"));
            cmd.ExecuteNonQuery();
        }
        for (var i = 0; i < 6000; i++)
        {
            using var cmd = con.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "insert into checklist_item (id, tarefa_id, texto, feito, ordem) values ($i,$t,'item',$f,$o);";
            cmd.Parameters.AddWithValue("$i", Guid.NewGuid().ToString());
            cmd.Parameters.AddWithValue("$t", tarefas[rnd.Next(tarefas.Count)].ToString());
            cmd.Parameters.AddWithValue("$f", rnd.Next(2));
            cmd.Parameters.AddWithValue("$o", i);
            cmd.ExecuteNonQuery();
        }
        for (var i = 0; i < 4000; i++)
        {
            using var cmd = con.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "insert into entradas_saidas (id, tipo, valor, descricao, nome_contraparte, banco_origem, data_transacao, origem, texto_ocr, criado_em, previsto) values ($i,$t,$v,'x','y','z',$d,'manual','',$d,0);";
            cmd.Parameters.AddWithValue("$i", Guid.NewGuid().ToString());
            cmd.Parameters.AddWithValue("$t", rnd.Next(3) == 0 ? "entrada" : "saida");
            cmd.Parameters.AddWithValue("$v", rnd.Next(50, 5000));
            cmd.Parameters.AddWithValue("$d", hoje.AddDays(-rnd.Next(0, 540)).ToString("yyyy-MM-dd"));
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }
    Console.WriteLine(Marca("semear 9000 horas, 6000 itens de checklist, 4000 lançamentos"));

    long Medir(Action a, int vezes = 3)
    {
        a();   // aquece
        var t = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < vezes; i++) a();
        return t.ElapsedMilliseconds / vezes;
    }

    var tarefasVm = new TarefasViewModel(repo);
    Console.WriteLine($"{Medir(() => tarefasVm.Carregar()),6} ms  Tarefas.Carregar (1500 tarefas)");

    var projetosVm = new ProjetosViewModel(repo);
    Console.WriteLine($"{Medir(() => projetosVm.Carregar()),6} ms  Projetos.Carregar (60 projetos)");

    var tempoVm = new TempoViewModel(repo, administrador: true);
    tempoVm.PessoaFiltrada = tempoVm.Pessoas.First(o => o.UsuarioId is null);
    foreach (var modo in new[] { "semana", "mes", "ano" })
    {
        tempoVm.DefinirModoCommand.Execute(modo);
        Console.WriteLine($"{Medir(() => tempoVm.Carregar()),6} ms  Tempo.Carregar, todos, {modo} ({tempoVm.Registros.Count} registros na lista)");
    }

    var esVm = new EntradasSaidasViewModel(repo);
    Console.WriteLine($"{Medir(() => esVm.Carregar()),6} ms  Entradas/Saídas.Carregar (4000 lançamentos)");

    var salarioVm = new SalarioViewModel(repo);
    Console.WriteLine($"{Medir(() => salarioVm.Carregar()),6} ms  Salário.Carregar");

    // O que um aviso de sincronismo faz: refaz tudo, na thread da tela.
    var tudo = Medir(() =>
    {
        projetosVm.Carregar(); tarefasVm.RecarregarProjetos(); tarefasVm.RecarregarEquipe(); tarefasVm.Carregar();
        tempoVm.Carregar(); esVm.Carregar(); salarioVm.Carregar();
    });
    Console.WriteLine($"{tudo,6} ms  >>> o que um aviso de sincronismo refaz (soma das telas, na thread da interface)");

    // ---- agora COM a tela: criar os controles é onde o tempo vai de verdade.
    long Desenhar(Control tela, Func<int> contar, out int quantos)
    {
        var janela = new Window { Width = 1280, Height = 820, Content = tela };
        var t = System.Diagnostics.Stopwatch.StartNew();
        janela.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        janela.CaptureRenderedFrame();
        t.Stop();
        quantos = contar();
        janela.Close();
        return t.ElapsedMilliseconds;
    }

    var qual = args.FirstOrDefault(a => a.StartsWith("so-"));   // só uma tela (o desenho é lento)
    tempoVm.DefinirModoCommand.Execute("ano");
    if (qual is null or "so-tempo")
    {
    var telaTempo = new TempoView { DataContext = tempoVm };
    var msTempo = Desenhar(telaTempo,
        () => telaTempo.GetVisualDescendants().OfType<Border>().Count(b => b.Classes.Contains("linhaLista")), out var linhasTempo);
    Console.WriteLine($"{msTempo,6} ms  desenhar a tela de Tempo (ano): {linhasTempo} linhas na árvore, de {tempoVm.Registros.Count} registros");
    }

    if (qual is null or "so-es")
    {
    esVm.DefinirModoCommand.Execute("ano");
    var telaES = new EntradasSaidasView { DataContext = esVm };
    var msES = Desenhar(telaES,
        () => telaES.GetVisualDescendants().OfType<TextBox>().Count(), out var caixasES);
    Console.WriteLine($"{msES,6} ms  desenhar Entradas/Saídas (ano): {caixasES} caixas de texto na árvore, de {esVm.Lancamentos.Count} lançamentos");
    }

    if (qual is null or "so-tarefas")
    {
    var telaTarefas = new TarefasView { DataContext = tarefasVm };
    var msTarefas = Desenhar(telaTarefas,
        () => telaTarefas.GetVisualDescendants().OfType<Border>().Count(b => b.Classes.Contains("cartao")), out var cartoes);
    Console.WriteLine($"{msTarefas,6} ms  desenhar o quadro de Tarefas: {cartoes} cartões na árvore, de {tarefasVm.Colunas.Sum(c => c.Tarefas.Count)} tarefas");
    }
}

// ------------------------------------------------- salário: pagamento parcial

// Pagar só uma parte: o QR responde ao valor digitado, o parcial abate do que
// falta sem reiniciar as horas, e cada pagamento vira uma saída no
// Entradas/Saídas. O servidor é trocado por funções de mentira: o que se prova
// aqui é a conta, o QR e o lançamento — não o transporte.
async Task SalarioParcial()
{
    var ok = true;
    void Confere(string o, bool certo)
    {
        Console.WriteLine($"{(certo ? "ok  " : "ERRO")} {o}");
        ok &= certo;
    }

    var membro = repo.CriarMembro("Marina Costa", "MC");
    var usuario = Guid.NewGuid();
    using (var con = banco.Abrir())
    using (var cmd = con.CreateCommand())
    {
        cmd.CommandText = "update membro set usuario_id = $u where id = $m;";
        cmd.Parameters.AddWithValue("$u", usuario.ToString());
        cmd.Parameters.AddWithValue("$m", membro.ToString());
        cmd.ExecuteNonQuery();
    }

    // R$ 100 por hora, jornada de 8 h, hora extra sem acréscimo: 10 h valem R$ 1.000.
    var linhaId = repo.AdicionarLinhaProdutividade("Marina Costa", membro);
    var linha = repo.ListarProdutividade().First(l => l.Id == linhaId);
    linha.RemuneracaoPorHora = true;
    linha.JornadaHorasDia = 8;
    linha.ValorHoraPresencial = 100;
    linha.ValorHoraRemoto = 100;
    linha.MultiplicadorHoraExtra = 1;
    repo.SalvarLinhaProdutividade(linha);
    repo.DefinirChavePix(membro, "12345678909", "CPF/CNPJ");

    var tarefa = repo.ListarTarefasDoQuadro()[0].Tarefa.Id;
    var dia = DateTime.Today.AddDays(-2);
    repo.LancarTempo(tarefa, usuario, dia.AddHours(8), dia.AddHours(18), presencial: true);

    var categoriaEquipe = repo.CriarCategoriaDeLancamento("Equipe");

    var chamadas = new List<string>();
    var m = repo.ObterMembro(membro)!;
    var linhaVm = new SalarioLinhaViewModel(m, repo, null, mostrarQrEBotao: true)
    {
        RegistrarCompleto = id => { chamadas.Add($"completo {id == membro}"); return Task.CompletedTask; },
        RegistrarParcial = (id, valor) => { chamadas.Add($"parcial {valor:0.00}"); return Task.CompletedTask; }
    };
    var avisos = 0;
    linhaVm.AoLancarPagamento = () => avisos++;

    Confere($"a receber: {linhaVm.AReceberTexto} (esperado R$ 1.000,00)", linhaVm.AReceberTexto == Numeros.FormatarMoeda(1000));
    Confere("QR do valor inteiro", linhaVm.TemQrCode && linhaVm.ValorDoQrTexto == "QR de " + Numeros.FormatarMoeda(1000));
    Confere("botão: 'Pagamento feito'", linhaVm.TextoDoBotao == "Pagamento feito");

    // ---- parcial marcado, sem valor
    linhaVm.ParcialMarcado = true;
    Confere("parcial marcado sem valor: sem QR e diz o que fazer",
        !linhaVm.TemQrCode && linhaVm.SemQrTexto.Contains("digite o valor") && linhaVm.TextoDoBotao == "Pagamento parcial feito");

    // ---- o QR responde ao valor
    linhaVm.ValorParcialTexto = "250";
    Confere("com 250 digitado o QR cobra 250", linhaVm.TemQrCode && linhaVm.ValorDoQrTexto == "QR de " + Numeros.FormatarMoeda(250));
    var payload250 = Pix.GerarPayload("12345678909", "CPF/CNPJ", "Marina Costa", "BRASIL", 250);
    var payload1000 = Pix.GerarPayload("12345678909", "CPF/CNPJ", "Marina Costa", "BRASIL", 1000);
    Confere("o código do QR muda com o valor", payload250 != payload1000 && payload250.Contains("250.00"));
    Capturar("salario-parcial", new SalarioView { DataContext = SalarioDe(linhaVm) });

    linhaVm.ValorParcialTexto = "1.234,56";
    Confere("passa do que falta: sem QR e avisa", !linhaVm.TemQrCode && linhaVm.Recado.Contains("passa do que falta"));
    linhaVm.ValorParcialTexto = "abc";
    Confere("texto que não é número: sem QR e avisa", !linhaVm.TemQrCode && linhaVm.Recado.Length > 0);
    linhaVm.ValorParcialTexto = "0";
    Confere("zero: sem QR e avisa", !linhaVm.TemQrCode && linhaVm.Recado.Length > 0);

    await linhaVm.MarcarPagamentoFeitoAsync();
    Confere("valor inválido não paga nada", chamadas.Count == 0 && repo.ListarLancamentos().Count == 0);

    // ---- pagamento parcial de 250
    linhaVm.ValorParcialTexto = "250";
    await linhaVm.MarcarPagamentoFeitoAsync();
    Confere("registrou o parcial de 250 (e não o completo)", chamadas.SequenceEqual(["parcial 250,00"]) || chamadas.SequenceEqual(["parcial 250.00"]));
    Confere($"agora falta {linhaVm.AReceberTexto} (esperado R$ 750,00)", linhaVm.AReceberTexto == Numeros.FormatarMoeda(750));
    Confere("mostra o que já foi pago em partes", linhaVm.TemParcialJaPago && linhaVm.ParcialJaPagoTexto.Contains("250"));
    Confere("a marca e o campo voltam ao normal", !linhaVm.ParcialMarcado && linhaVm.ValorParcialTexto == "");
    Confere("o QR volta a cobrar o que falta (750)", linhaVm.ValorDoQrTexto == "QR de " + Numeros.FormatarMoeda(750));

    var lancados = repo.ListarLancamentos();
    Confere("virou UMA saída no Entradas/Saídas, de 250, com o nome da pessoa",
        lancados.Count == 1 && lancados[0].Tipo == TipoLancamento.Saida && Math.Abs(lancados[0].Valor - 250) < 1e-9
        && lancados[0].NomeContraparte == "Marina Costa" && lancados[0].Descricao.Contains("parcial"));
    Confere("na categoria 'Equipe'", lancados[0].CategoriaId == categoriaEquipe);
    Confere("avisou a tela de Entradas/Saídas", avisos == 1);

    // Reler (como o sincronismo faria): o parcial recente não se perde antes de o servidor devolver a linha.
    linhaVm.Carregar();
    Confere("reler antes do sincronismo não devolve o parcial", linhaVm.AReceberTexto == Numeros.FormatarMoeda(750));

    // ---- um "parcial" que cobre tudo o que falta é o pagamento completo
    linhaVm.ParcialMarcado = true;
    linhaVm.ValorParcialTexto = "750";
    await linhaVm.MarcarPagamentoFeitoAsync();
    Confere("parcial de 750 (tudo o que falta) vira pagamento completo",
        chamadas.Count == 2 && chamadas[1] == "completo True");
    Confere("depois do completo não resta nada", linhaVm.AReceberTexto == Numeros.FormatarMoeda(0) && !linhaVm.TemParcialJaPago);

    lancados = repo.ListarLancamentos();
    Confere("duas saídas, somando 1.000 (o salário todo)",
        lancados.Count == 2 && Math.Abs(lancados.Sum(l => l.Valor) - 1000) < 1e-9);
    Confere("a última é 'Salário' inteiro, sem 'parcial'",
        lancados.Any(l => Math.Abs(l.Valor - 750) < 1e-9 && l.Descricao == "Salário"));

    // ---- pagamento completo sem marcar nada
    var membro2 = repo.CriarMembro("Davi Nunes", "DN");
    var usuario2 = Guid.NewGuid();
    using (var con = banco.Abrir())
    using (var cmd = con.CreateCommand())
    {
        cmd.CommandText = "update membro set usuario_id = $u where id = $m;";
        cmd.Parameters.AddWithValue("$u", usuario2.ToString());
        cmd.Parameters.AddWithValue("$m", membro2.ToString());
        cmd.ExecuteNonQuery();
    }
    var linha2Id = repo.AdicionarLinhaProdutividade("Davi Nunes", membro2);
    var linha2 = repo.ListarProdutividade().First(l => l.Id == linha2Id);
    linha2.RemuneracaoPorHora = true; linha2.JornadaHorasDia = 8; linha2.ValorHoraPresencial = 50; linha2.ValorHoraRemoto = 50; linha2.MultiplicadorHoraExtra = 1;
    repo.SalvarLinhaProdutividade(linha2);
    repo.DefinirChavePix(membro2, "12345678909", "CPF/CNPJ");
    repo.LancarTempo(tarefa, usuario2, dia.AddHours(8), dia.AddHours(12), presencial: true);

    var davi = new SalarioLinhaViewModel(repo.ObterMembro(membro2)!, repo, null, mostrarQrEBotao: true)
    {
        RegistrarCompleto = id => { chamadas.Add("completo davi"); return Task.CompletedTask; },
        RegistrarParcial = (id, v) => { chamadas.Add("parcial davi"); return Task.CompletedTask; }
    };
    Confere("Davi tem R$ 200,00 a receber", davi.AReceberTexto == Numeros.FormatarMoeda(200));
    await davi.MarcarPagamentoFeitoAsync();
    var doDavi = repo.ListarLancamentos().Where(l => l.NomeContraparte == "Davi Nunes").ToList();
    Confere("pagamento completo comum: uma saída de 200, 'Salário'",
        chamadas[^1] == "completo davi" && doDavi.Count == 1 && Math.Abs(doDavi[0].Valor - 200) < 1e-9 && doDavi[0].Descricao == "Salário");

    Console.WriteLine(ok ? "TUDO CERTO" : "HÁ ERROS");
}

SalarioViewModel SalarioDe(SalarioLinhaViewModel linha)
{
    var vm = new SalarioViewModel(repo);
    vm.Linhas.Clear();
    vm.Linhas.Add(linha);
    vm.Total = 1;
    return vm;
}

// ------------------------------------------------------ tarefas: o play

// O botão de play nos cartões: só em "A fazer" e "Em andamento"; em "A fazer"
// move para "Em andamento" na hora; e o cartão mostra quem está contando.
async Task TarefasPlay()
{
    var ok = true;
    void Confere(string o, bool certo)
    {
        Console.WriteLine($"{(certo ? "ok  " : "ERRO")} {o}");
        ok &= certo;
    }

    var vm = new TarefasViewModel(repo);
    var aFazer = vm.Colunas.First(c => c.Nome == "A fazer");
    var emAndamento = vm.Colunas.First(c => c.Nome == "Em andamento");
    var concluido = vm.Colunas.First(c => c.Nome == "Concluído");

    Confere("play em 'A fazer' e 'Em andamento'", aFazer.Tarefas.All(t => t.PodeContar) && emAndamento.Tarefas.All(t => t.PodeContar));
    Confere("sem play em 'Concluído'", concluido.Tarefas.Count > 0 && concluido.Tarefas.All(t => !t.PodeContar));

    // Quem trabalha com a conta "outro" (outra pessoa do escritório).
    var outroMembro = repo.CriarMembro("Marina Costa", "MC");
    var outro = Guid.NewGuid();
    using (var con = banco.Abrir())
    using (var cmd = con.CreateCommand())
    {
        cmd.CommandText = "update membro set usuario_id = $u where id = $m;";
        cmd.Parameters.AddWithValue("$u", outro.ToString());
        cmd.Parameters.AddWithValue("$m", outroMembro.ToString());
        cmd.ExecuteNonQuery();
    }

    var tarefaDoOutro = emAndamento.Tarefas.First();
    repo.IniciarTempo(tarefaDoOutro.Id, outro);
    vm.Carregar();
    aFazer = vm.Colunas.First(c => c.Nome == "A fazer");
    emAndamento = vm.Colunas.First(c => c.Nome == "Em andamento");

    var cartaoDoOutro = emAndamento.Tarefas.First(t => t.Id == tarefaDoOutro.Id);
    Confere("o cartão mostra quem está contando", cartaoDoOutro.TemContando && cartaoDoOutro.Contando[0].Nome == "Marina Costa"
        && cartaoDoOutro.Contando[0].Iniciais == "MC");
    Confere("contagem de outra pessoa não vira 'eu contando'", !cartaoDoOutro.EuContando);

    // O play de uma tarefa 'A fazer'.
    var alvo = aFazer.Tarefas.First();
    var nAntes = emAndamento.Tarefas.Count;
    await alvo.AlternarTempoCommand.ExecuteAsync(null);

    aFazer = vm.Colunas.First(c => c.Nome == "A fazer");
    emAndamento = vm.Colunas.First(c => c.Nome == "Em andamento");
    var depois = emAndamento.Tarefas.FirstOrDefault(t => t.Id == alvo.Id);
    Confere("play em 'A fazer' moveu para 'Em andamento' na hora", depois is not null && aFazer.Tarefas.All(t => t.Id != alvo.Id));
    var aberto = repo.ObterTempoAberto(Guid.Empty);
    Confere("e abriu o cronômetro nessa tarefa", aberto is not null && aberto.Registro.TarefaId == alvo.Id);
    Confere("o cartão sabe que sou eu contando", depois is { EuContando: true, TemContando: true });
    Confere("a coluna 'Em andamento' ganhou uma tarefa", emAndamento.Tarefas.Count == nAntes + 1);

    // Tocar play em outra tarefa com uma contagem correndo: PERGUNTA antes.
    var outraDelas = vm.Colunas.First(c => c.Nome == "Em andamento").Tarefas.First(t => t.Id != alvo.Id && !t.TemContando);
    var perguntas = new List<string>();
    var resposta = false;
    vm.Confirmar = (titulo, mensagem, confirmar) => { perguntas.Add(mensagem); return Task.FromResult(resposta); };

    await outraDelas.AlternarTempoCommand.ExecuteAsync(null);
    var abertoDepoisDeRecusar = repo.ObterTempoAberto(Guid.Empty);
    Confere("recusou a troca: a contagem de antes segue, nada mudou",
        perguntas.Count == 1 && abertoDepoisDeRecusar is not null && abertoDepoisDeRecusar.Registro.TarefaId == alvo.Id);
    Confere("a pergunta diz o que está contando e o que vai começar",
        perguntas[0].Contains(alvo.Titulo) && perguntas[0].Contains(outraDelas.Titulo));

    // Recusar também não pode mover o cartão de coluna (a ordem é: perguntar, depois mexer).
    var colunaAntes = vm.Colunas.First(c => c.Tarefas.Contains(outraDelas)).Nome;
    Confere("recusar não moveu o cartão", colunaAntes == "Em andamento");

    resposta = true;
    await outraDelas.AlternarTempoCommand.ExecuteAsync(null);
    Confere("confirmou a troca: perguntou de novo e trocou", perguntas.Count == 2);
    var todosAbertos = repo.ListarContagensEmAndamento().Where(c => c.UsuarioId == Guid.Empty).ToList();
    Confere("só um cronômetro aberto por pessoa", todosAbertos.Count == 1 && todosAbertos[0].TarefaId == outraDelas.Id);

    Capturar("tarefas-play", new TarefasView { DataContext = vm });

    // Parar pelo mesmo botão.
    var contando = vm.Colunas.SelectMany(c => c.Tarefas).First(t => t.EuContando);
    contando.AlternarTempoCommand.Execute(null);
    Confere("o mesmo botão para a contagem", repo.ObterTempoAberto(Guid.Empty) is null);

    Console.WriteLine(ok ? "TUDO CERTO" : "HÁ ERROS");
}

// -------------------------------------------------------------- tempo da equipe

// O administrador vendo as horas de todos: o filtro de pessoa, o gráfico
// comparativo (barras por projeto, uma linha por pessoa) e a lista com a
// coluna de quem trabalhou.
async Task TempoEquipe()
{
    var ok = true;
    void Confere(string o, bool certo)
    {
        Console.WriteLine($"{(certo ? "ok  " : "ERRO")} {o}");
        ok &= certo;
    }

    var tarefas = repo.ListarTarefasDoQuadro();
    var gente = new[] { ("Marina Costa", "MC"), ("Rafael Lima", "RL"), ("Júlia Prado", "JP"), ("Davi Nunes", "DN") };
    var usuarios = new List<Guid>();

    foreach (var (nome, ini) in gente)
    {
        var membro = repo.CriarMembro(nome, ini);
        var usuario = Guid.NewGuid();
        usuarios.Add(usuario);
        using var con = banco.Abrir();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "update membro set usuario_id = $u where id = $m;";
        cmd.Parameters.AddWithValue("$u", usuario.ToString());
        cmd.Parameters.AddWithValue("$m", membro.ToString());
        cmd.ExecuteNonQuery();
    }

    // Horas de segunda a hoje, cada um com um ritmo.
    var hoje = DateTime.Today;
    var segunda = hoje.AddDays(-(((int)hoje.DayOfWeek + 6) % 7));
    var ritmo = new[] { new[] { 6, 7, 5, 8, 6 }, new[] { 3, 4, 2, 5, 4 }, new[] { 8, 2, 6, 3, 7 }, new[] { 0, 5, 5, 0, 4 } };

    for (var p = 0; p < usuarios.Count; p++)
        for (var d = 0; d < 5; d++)
        {
            var dia = segunda.AddDays(d);
            if (dia > hoje || ritmo[p][d] == 0) continue;

            // Duas tarefas por dia, de projetos diferentes.
            var meio = ritmo[p][d] / 2.0;
            repo.LancarTempo(tarefas[(p + d) % tarefas.Count].Tarefa.Id, usuarios[p], dia.AddHours(8), dia.AddHours(8 + meio), "");
            repo.LancarTempo(tarefas[(p + d + 3) % tarefas.Count].Tarefa.Id, usuarios[p], dia.AddHours(13), dia.AddHours(13 + ritmo[p][d] - meio), "");
        }

    // O administrador é o primeiro da lista, para o "(você)" aparecer.
    var eu = usuarios[0];
    var vm = new TempoViewModel(repo, administrador: true);
    Confere("administrador tem o filtro de pessoa", vm.EhAdministrador && vm.Pessoas.Count == 1 + gente.Length + 0 || vm.Pessoas.Count > 1);

    // Sem sessão o "eu" é o usuário vazio (que não está na Equipe): abre em "Todos".
    var todos = vm.Pessoas.First(o => o.UsuarioId is null);
    vm.PessoaFiltrada = todos;
    Confere("visão de todos ligada", vm.VisaoTodos);
    Confere("gráfico comparativo: uma linha por pessoa com hora", vm.LinhasDePessoas.Count == gente.Length);
    Confere("barras divididas por projeto", vm.Dias.Any(d => d.Partes.Count > 0));
    Confere("a soma das linhas bate com a barra de cada dia",
        vm.Dias.Select((d, i) => Math.Abs(vm.LinhasDePessoas.Sum(l => l.Horas[i]) - d.Horas) < 1e-6).All(x => x));
    Confere("a lista tem horas de todas as pessoas", vm.Registros.Select(r => r.Pessoa).Distinct().Count() == gente.Length);
    Confere("hora de outra pessoa não se corrige nem se exclui", vm.Registros.All(r => !r.Meu));
    Capturar("tempo-equipe-todos", new TempoView { DataContext = vm });

    // Dia a dia: um dia por linha, dividido por pessoa na visão de todos.
    vm.DefinirVisaoCommand.Execute("dia");
    Confere("por dia: um dia por linha, do mais recente ao mais antigo",
        vm.VerPorDia && vm.ResumoDosDias.Count == vm.Dias.Count(d => d.Horas > 0));
    Confere("por dia: na visão de todos o detalhe é por pessoa",
        vm.ResumoDosDias.All(d => d.Detalhe.Contains("Marina") || d.Detalhe.Contains("Rafael") || d.Detalhe.Contains("Júlia") || d.Detalhe.Contains("Davi")));
    Capturar("tempo-equipe-por-dia", new TempoView { DataContext = vm });
    vm.DefinirVisaoCommand.Execute("lista");

    // Uma pessoa só: barras lisas e nenhuma linha.
    vm.PessoaFiltrada = vm.Pessoas.First(o => o.Rotulo.StartsWith("Rafael"));
    Confere("uma pessoa só: sem linhas e sem partes",
        !vm.VisaoTodos && vm.LinhasDePessoas.Count == 0 && vm.Dias.All(d => d.Partes.Count == 0));
    Confere("uma pessoa só: a lista é só dela", vm.Registros.All(r => r.Pessoa.StartsWith("Rafael")));
    Capturar("tempo-equipe-uma-pessoa", new TempoView { DataContext = vm });

    // Quem não administra nem tem o filtro: vê só as próprias horas.
    var comum = new TempoViewModel(repo, administrador: false);
    Confere("quem não administra: sem filtro de pessoa", !comum.EhAdministrador && comum.Pessoas.Count == 0 && !comum.VisaoTodos);

    // O play numa linha: começa uma contagem igual, no nome de quem usa o aplicativo.
    var linhaCom = vm.Registros.First();
    var tarefaDaLinha = linhaCom.TarefaId;
    await vm.IniciarDaLinhaCommand.ExecuteAsync(linhaCom);
    var aberto = repo.ObterTempoAberto(Guid.Empty);
    Confere("play da linha: abriu um cronômetro na mesma tarefa, no nome de quem usa",
        aberto is not null && aberto.Registro.TarefaId == tarefaDaLinha && aberto.Registro.UsuarioId == Guid.Empty);
    Confere("play da linha: copiou local", aberto is not null && aberto.Registro.Presencial == linhaCom.Presencial);

    // Com uma contagem correndo, o play de OUTRA tarefa pergunta; da mesma, não faz nada.
    var perguntasTempo = new List<string>();
    var respostaTempo = false;
    vm.Confirmar = (t, m, c) => { perguntasTempo.Add(m); return Task.FromResult(respostaTempo); };

    var outraLinha = vm.Registros.First(r => r.TarefaId != tarefaDaLinha);
    await vm.IniciarDaLinhaCommand.ExecuteAsync(outraLinha);
    Confere("tempo: recusou a troca, a contagem de antes segue",
        perguntasTempo.Count == 1 && repo.ObterTempoAberto(Guid.Empty)!.Registro.TarefaId == tarefaDaLinha);
    Confere("tempo: a pergunta cita as duas tarefas",
        perguntasTempo[0].Contains(linhaCom.Tarefa) && perguntasTempo[0].Contains(outraLinha.Tarefa));

    await vm.IniciarDaLinhaCommand.ExecuteAsync(linhaCom);
    Confere("tempo: play da MESMA tarefa que já conta não pergunta nem muda nada",
        perguntasTempo.Count == 1 && repo.ObterTempoAberto(Guid.Empty)!.Registro.TarefaId == tarefaDaLinha);

    respostaTempo = true;
    await vm.IniciarDaLinhaCommand.ExecuteAsync(outraLinha);
    Confere("tempo: confirmou, trocou para a outra tarefa",
        perguntasTempo.Count == 2 && repo.ObterTempoAberto(Guid.Empty)!.Registro.TarefaId == outraLinha.TarefaId);

    // ---- modo "Dia a dia": um dia por vez, hora a hora
    vm.Confirmar = null;
    vm.PessoaFiltrada = todos;
    vm.DefinirModoCommand.Execute("dia");
    vm.Referencia = segunda.AddDays(1);   // terça
    var doDia = vm.Registros.Where(r => r.Registro.Inicio.Date == segunda.AddDays(1)).ToList();
    Confere("dia a dia: o período é um dia só", vm.ModoDia && vm.Registros.Count == doDia.Count && doDia.Count > 0);
    Confere("dia a dia: o gráfico é hora a hora, na faixa do expediente ou mais",
        vm.GraficoPorHora && vm.Dias.Count >= 10 && vm.Dias[0].Dia.Date == segunda.AddDays(1));
    Confere("dia a dia: a soma das horas do gráfico é a soma do dia",
        Math.Abs(vm.Dias.Sum(d => d.Horas) - doDia.Sum(r => r.Registro.Duracao.TotalHours)) < 1e-6);
    Confere("dia a dia: na visão de todos há barras por projeto e uma linha por pessoa",
        vm.VisaoTodos && vm.LinhasDePessoas.Count > 0 && vm.Dias.Any(d => d.Partes.Count > 0));
    Confere("dia a dia: as linhas por pessoa somam o mesmo total",
        Math.Abs(vm.LinhasDePessoas.Sum(l => l.Total) - vm.Dias.Sum(d => d.Horas)) < 1e-6);
    vm.VerPorDia = true;
    Confere("dia a dia: o resumo por dia fica desligado (já é um dia só)", !vm.VerResumo && vm.VerLista);
    vm.VerPorDia = false;
    Capturar("tempo-dia-a-dia", new TempoView { DataContext = vm });
    vm.AnteriorCommand.Execute(null);
    Confere("dia a dia: a seta anda um dia", vm.Referencia.Date == segunda.Date);
    vm.DefinirModoCommand.Execute("semana");

    Console.WriteLine(ok ? "TUDO CERTO" : "HÁ ERROS");
}

// ----------------------------------------------------------------- cores

// A lista de cores (10 + 10), a cor de cada tarefa e projeto, o seletor e a
// tela de Tempo com a pizza cheia (20 fatias mais "outras").
void Cores()
{
    var ok = true;
    void Confere(string o, bool certo)
    {
        Console.WriteLine($"{(certo ? "ok  " : "ERRO")} {o}");
        ok &= certo;
    }

    // ---- lista e codificação
    Confere("lista tem 20 cores", CoresDoAplicativo.Lista.Count == CoresDoAplicativo.Quantidade);
    Confere("categorias usam as 10 primeiras", CategoriaLancamento.CoresNaPaleta == 10);

    var p = CoresDoAplicativo.Personalizada(0x3A, 0x7B, 0xD5);
    Confere("personalizada é reconhecida", CoresDoAplicativo.EhPersonalizada(p));
    Confere("personalizada volta ao hexadecimal", CoresDoAplicativo.Hex(p) == "#3A7BD5");
    Confere("1 a 20 não são personalizadas", Enumerable.Range(1, 20).All(n => !CoresDoAplicativo.EhPersonalizada(n)));
    Confere("hex lido com #", CoresDoAplicativo.TentarLerHex("#3a7bd5", out var a) && a == p);
    Confere("hex lido sem #", CoresDoAplicativo.TentarLerHex("3A7BD5", out var b) && b == p);
    Confere("hex curto #fff", CoresDoAplicativo.TentarLerHex("#fff", out var c) && CoresDoAplicativo.Hex(c) == "#FFFFFF");
    Confere("hex inválido é recusado",
        !CoresDoAplicativo.TentarLerHex("#12345", out _) && !CoresDoAplicativo.TentarLerHex("azul", out _)
        && !CoresDoAplicativo.TentarLerHex("#GGGGGG", out _) && !CoresDoAplicativo.TentarLerHex("", out _));
    Confere("branco puro (16777215+16777216) cabe num int", CoresDoAplicativo.Personalizada(255, 255, 255) > 0);
    Confere("valor fora da lista vira 'sem cor'",
        CoresDoAplicativo.Normalizar(21) == 0 && CoresDoAplicativo.Normalizar(-3) == 0
        && CoresDoAplicativo.Normalizar(11, 10) == 0 && CoresDoAplicativo.Normalizar(7) == 7);

    var id = Guid.NewGuid();
    Confere("automática é estável e está na lista",
        CoresDoAplicativo.Automatica(id) == CoresDoAplicativo.Automatica(id)
        && CoresDoAplicativo.Automatica(id) is >= 1 and <= 20);
    Confere("Valer: a escolhida ganha da automática",
        CoresDoAplicativo.Valer(5, id) == 5 && CoresDoAplicativo.Valer(0, id) == CoresDoAplicativo.Automatica(id));

    // ---- horas
    var dia0 = new DateTime(2026, 10, 5);
    var dias = HorasDoPeriodo.PorDia(
        [(dia0.AddHours(9), TimeSpan.FromHours(2)), (dia0.AddHours(14), TimeSpan.FromHours(1.5)),
         (dia0.AddDays(2).AddHours(9), TimeSpan.FromHours(3)), (dia0.AddDays(9), TimeSpan.FromHours(5))],
        dia0, dia0.AddDays(6));
    Confere("7 dias no recorte", dias.Count == 7);
    Confere("dia 0 soma 3,5 h", Math.Abs(dias[0].Horas - 3.5) < 1e-9);
    Confere("dia sem hora entra com zero", dias[1].Horas == 0 && dias[1].Partes.Count == 0);
    Confere("a soma do período é 6,5 h e o registro de fora não entra", Math.Abs(dias.Sum(d => d.Horas) - 6.5) < 1e-9);

    // ---- visão de todos: barra por projeto e linha por pessoa
    var pa = Guid.NewGuid();
    var pb = Guid.NewGuid();
    var ana = Guid.NewGuid();
    var beto = Guid.NewGuid();
    var base0 = new DateTime(2026, 10, 5);
    var divididos = HorasDoPeriodo.PorDiaEProjeto(
        [(base0.AddHours(9), TimeSpan.FromHours(2), pa, "AAA", 3), (base0.AddHours(13), TimeSpan.FromHours(1), pb, "BBB", 4),
         (base0.AddHours(15), TimeSpan.FromHours(1), pa, "AAA", 3), (base0.AddDays(1).AddHours(9), TimeSpan.FromHours(4), pb, "BBB", 4)],
        base0, base0.AddDays(2));
    Confere("barra empilhada: dia 0 soma 4 h em 2 projetos, o maior primeiro",
        Math.Abs(divididos[0].Horas - 4) < 1e-9 && divididos[0].Partes.Count == 2
        && divididos[0].Partes[0].Nome == "AAA" && Math.Abs(divididos[0].Partes[0].Horas - 3) < 1e-9);
    Confere("barra empilhada: as partes somam o total do dia",
        divididos.All(d => Math.Abs(d.Partes.Sum(x => x.Horas) - d.Horas) < 1e-9));
    Confere("barra empilhada: dia vazio não tem partes", divididos[2].Horas == 0 && divididos[2].Partes.Count == 0);

    var linhas = HorasDoPeriodo.PorPessoa(
        [(base0.AddHours(9), TimeSpan.FromHours(3), ana, "Ana", 1), (base0.AddDays(1).AddHours(9), TimeSpan.FromHours(5), ana, "Ana", 1),
         (base0.AddHours(10), TimeSpan.FromHours(1), beto, "Beto", 2)],
        base0, base0.AddDays(2));
    Confere("linhas: uma por pessoa, a que mais trabalhou primeiro",
        linhas.Count == 2 && linhas[0].Nome == "Ana" && Math.Abs(linhas[0].Total - 8) < 1e-9);
    Confere("linhas: um valor por dia, com os zeros",
        linhas[0].Horas.Count == 3 && linhas[0].Horas[2] == 0 && Math.Abs(linhas[1].Horas[0] - 1) < 1e-9);
    Confere("linhas: a soma das pessoas no dia é a barra do dia",
        Math.Abs(linhas.Sum(l => l.Horas[0]) - 4) < 1e-9);

    // ---- hora a hora: o tempo fica na hora em que foi gasto
    var dia9 = new DateTime(2026, 10, 5);
    var pj = Guid.NewGuid();
    var (faixaA, faixaB) = HorasDoPeriodo.Faixa([(dia9.AddHours(9.5), TimeSpan.FromHours(1.75))], dia9);
    Confere("faixa: o expediente (8h–17h) no mínimo", faixaA == 8 && faixaB == 17);
    var (faixaC, faixaD) = HorasDoPeriodo.Faixa([(dia9.AddHours(6.5), TimeSpan.FromHours(1)), (dia9.AddHours(19), TimeSpan.FromHours(2))], dia9);
    Confere("faixa: abre para quem começou cedo e terminou tarde", faixaC == 6 && faixaD == 20);
    var horaAHora = HorasDoPeriodo.PorHora([(dia9.AddHours(9.5), TimeSpan.FromHours(1.75), pj, "P", 1)], dia9, 8, 17);
    Confere("9:30 às 11:15: 0,5 h na hora 9, 1 h na 10, 0,25 h na 11",
        Math.Abs(horaAHora[1].Horas - 0.5) < 1e-9 && Math.Abs(horaAHora[2].Horas - 1) < 1e-9
        && Math.Abs(horaAHora[3].Horas - 0.25) < 1e-9 && horaAHora.Sum(h => h.Horas) is var somaHoras && Math.Abs(somaHoras - 1.75) < 1e-9);
    var fimCheio = HorasDoPeriodo.PorHora([(dia9.AddHours(9), TimeSpan.FromHours(1), pj, "P", 1)], dia9, 8, 17);
    Confere("9:00 às 10:00 não toca a hora 10", Math.Abs(fimCheio[1].Horas - 1) < 1e-9 && fimCheio[2].Horas == 0);
    var meiaNoite = HorasDoPeriodo.PorHora([(dia9.AddHours(23), TimeSpan.FromHours(3), pj, "P", 1)], dia9, 8, 23);
    Confere("registro que atravessa a meia-noite conta só a parte do dia", Math.Abs(meiaNoite.Sum(h => h.Horas) - 1) < 1e-9);

    var t1 = Guid.NewGuid();
    var t2 = Guid.NewGuid();
    var fatias = HorasDoPeriodo.PorTarefa([(t1, "A", 3, 1.0), (t2, "B", 4, 3.0), (t1, "A", 3, 1.0)]);
    Confere("pizza: maior fatia primeiro", fatias[0].Nome == "B" && fatias[1].Nome == "A");
    Confere("pizza: A soma 2 h de 5", Math.Abs(fatias[1].Valor - 2.0) < 1e-9 && Math.Abs(fatias[1].Percentual - 0.4) < 1e-9);

    var muitas = Enumerable.Range(0, 25).Select(i => (Guid.NewGuid(), $"T{i}", i % 20 + 1, 25.0 - i)).ToList();
    var vinte = HorasDoPeriodo.PorTarefa(muitas);
    Confere("pizza: 25 tarefas viram 20 fatias + 'Outras tarefas'",
        vinte.Count == 21 && vinte[^1].Nome == "Outras tarefas" && vinte[^1].Cor == 0);

    // ---- banco: tarefas e projetos novos nascem com cores diferentes
    var coluna = repo.ListarColunas()[0].Id;
    var antes = repo.CoresDasTarefas().Count;
    for (var i = 0; i < 24; i++) repo.CriarTarefa($"Tarefa de cor {i + 1}", coluna);
    var cores = repo.CoresDasTarefas();
    var novas = cores.Values.Skip(antes).ToList();

    // As 20 primeiras tarefas NOVAS (depois das semeadas) não repetem cor entre
    // si quando as semeadas já ocupam as suas — o que vale é a menos usada.
    var uso = cores.Values.Where(v => v > 0).GroupBy(v => v).Select(g => g.Count()).ToList();
    Confere($"cores das tarefas: nenhuma passa da lista; uso máximo {uso.Max()}, mínimo {uso.Min()} (diferença no máximo 1)",
        cores.Values.All(v => v is >= 1 and <= 20) && uso.Max() - uso.Min() <= 1);

    var projetos = repo.CoresDosProjetos();
    Confere("projetos semeados têm cor", projetos.Count > 0 && projetos.Values.All(v => v is >= 1 and <= 20));

    var novoProjeto = repo.CriarProjeto("Projeto novo");
    Confere("projeto novo ganhou cor", repo.CoresDosProjetos()[novoProjeto] is >= 1 and <= 20);

    var alvo = repo.ListarTarefasDoQuadro()[0].Tarefa.Id;
    repo.AlterarCorDaTarefa(alvo, p);
    Confere("cor personalizada grava e volta igual", repo.CoresDasTarefas()[alvo] == p);
    repo.AlterarCorDaTarefa(alvo, 99);
    Confere("valor inválido grava 'sem cor' (0)", repo.CoresDasTarefas()[alvo] == 0);

    // ---- pessoas: as dez primeiras da lista, e a personalizada
    foreach (var nome in new[] { "Marina Costa", "Rafael Lima", "Júlia Prado", "Davi Nunes", "Ana Souza" })
        repo.CriarMembro(nome);

    var corMembros = repo.CoresDosMembros();
    var usoMembros = corMembros.Values.Where(v => v > 0).GroupBy(v => v).Select(g => g.Count()).ToList();
    Confere($"cor das pessoas: dentro das 10 primeiras, bem repartidas ({corMembros.Count} integrantes)",
        corMembros.Values.All(v => v is >= 1 and <= 10) && usoMembros.Max() - usoMembros.Min() <= 1);

    var umMembro = corMembros.Keys.First();
    repo.AlterarCorDoMembro(umMembro, p);
    Confere("pessoa: cor personalizada grava e volta igual", repo.ObterCorDoMembro(umMembro) == p);
    repo.AlterarCorDoMembro(umMembro, 15);
    Confere("pessoa: a cor 15 (só do Tempo/tarefas) não vale para pessoa — vira 'sem cor'", repo.ObterCorDoMembro(umMembro) == 0);
    repo.AlterarCorDoMembro(umMembro, 4);

    Capturar("cores-equipe", new EquipeView { DataContext = new EquipeViewModel(repo) });

    // ---- telas
    Capturar("cores-seletor-categoria",
        new Border
        {
            Padding = new Thickness(18), Width = 300, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            Child = new SeletorDeCor { Quantidade = 10, Cor = 3 }
        });
    Capturar("cores-seletor-tempo-personalizada",
        new Border
        {
            Padding = new Thickness(18), Width = 300, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            Child = new SeletorDeCor { Quantidade = 20, Cor = p }
        });

    // A roda de cores completa (a mesma do Briefing), aberta pelo botão
    // "Cor personalizada…". O clique é o de verdade: levanta o evento do botão.
    {
        var seletor = new SeletorDeCor { Quantidade = 20, Cor = 4 };
        var janelaRoda = new Window
        {
            Width = 340, Height = 620, Background = Avalonia.Media.Brushes.WhiteSmoke,
            Content = new Border { Padding = new Thickness(18), Child = seletor }
        };
        janelaRoda.Show();
        var abrirRoda = seletor.GetVisualDescendants().OfType<Button>()
            .First(b => (b.Content as string) == "Cor personalizada…");
        abrirRoda.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Console.WriteLine($"roda de cores abriu: {seletor.GetVisualDescendants().OfType<ColorView>().Any()}");

        // "Usar esta cor": grava a personalizada e fecha a roda.
        int? escolhida = null;
        seletor.Escolher = new CommunityToolkit.Mvvm.Input.RelayCommand<int>(c => escolhida = c);
        seletor.GetVisualDescendants().OfType<ColorView>().First().Color = Avalonia.Media.Color.Parse("#3A7BD5");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        janelaRoda.CaptureRenderedFrame()?.Save(Path.Combine(pasta, "cores-roda-aberta.png"), new PngBitmapEncoderOptions());

        var usarCor = seletor.GetVisualDescendants().OfType<Button>().First(b => (b.Content as string) == "Usar esta cor");
        usarCor.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Console.WriteLine($"usar esta cor devolveu {(escolhida is { } e ? CoresDoAplicativo.Hex(e) : "nada")} (esperado #3A7BD5); " +
                          $"roda fechou: {!seletor.GetVisualDescendants().OfType<ColorView>().Any()}");
        janelaRoda.Close();
    }

    repo.AlterarCorDaTarefa(alvo, 2);

    Capturar("cores-tarefas", new TarefasView { DataContext = new TarefasViewModel(repo) });
    Capturar("cores-projetos", new ProjetosView { DataContext = new ProjetosViewModel(repo) });

    // Tempo com 24 tarefas trabalhadas no mês: a pizza chega a 20 fatias e "Outras".
    var hoje = DateTime.Today;
    var todas = repo.ListarTarefasDoQuadro();
    for (var i = 0; i < todas.Count; i++)
    {
        var d = hoje.AddDays(-(i % 20));
        repo.LancarTempo(todas[i].Tarefa.Id, Guid.Empty, d.AddHours(9), d.AddHours(9 + 1 + i % 5).AddMinutes(10 * (i % 6)), "");
    }

    var tempo = new TempoViewModel(repo);
    tempo.DefinirModoCommand.Execute("mes");
    Capturar("cores-tempo-mes", new TempoView { DataContext = tempo });

    Console.WriteLine(ok ? "TUDO CERTO" : "HÁ ERROS");
}

void Capturar(string nome, Control conteudo)
{
    var janela = new Window
    {
        Width = 1280,
        Height = 820,
        Background = Avalonia.Media.Brushes.WhiteSmoke,
        Content = conteudo
    };

    janela.Show();
    janela.CaptureRenderedFrame()?.Save(Path.Combine(pasta, nome + ".png"), new PngBitmapEncoderOptions());
    janela.Close();
}

[System.Runtime.InteropServices.DllImport("shell32.dll")]
static extern void SetCurrentProcessExplicitAppUserModelID([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string appId);
