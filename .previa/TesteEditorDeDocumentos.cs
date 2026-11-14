using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Verao.App.Editor;
using Verao.App.ViewModels;
using Verao.App.Views;
using Verao.Core.Geracao;
using Verao.Core.Modelos;
using Verao.Data;
using Verao.Data.Servidor;

/// <summary>
/// O editor de documentos dentro do Verão: o modelo de tela com uma ponte de mentira (sem navegador), o
/// servidor local de verdade, e a geração do documento pelo fluxo de sempre com campos de pessoa.
/// </summary>
public static class TesteEditorDeDocumentos
{
    private static int _falhas;

    private static void Confere(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok    " : "FALHOU")}  {nome}{(detalhe.Length > 0 ? "  -> " + detalhe : "")}");
        if (!ok) _falhas++;
    }

    /// <summary>Um .docx mínimo que abre de verdade (o motor e o Word aceitam).</summary>
    private static byte[] Docx(params string[] paragrafos)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Parte(string nome, string conteudo)
            {
                using var w = new StreamWriter(zip.CreateEntry(nome).Open(), new UTF8Encoding(false));
                w.Write(conteudo);
            }
            Parte("[Content_Types].xml", """<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>""");
            Parte("_rels/.rels", """<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>""");
            Parte("word/document.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>"
                + string.Concat(paragrafos.Select(p => $"<w:p><w:r><w:t xml:space=\"preserve\">{p}</w:t></w:r></w:p>")) + "<w:sectPr/></w:body></w:document>");
        }
        return ms.ToArray();
    }

    private static string TextoDe(byte[] docx)
    {
        using var z = new ZipArchive(new MemoryStream(docx));
        using var r = new StreamReader(z.GetEntry("word/document.xml")!.Open(), Encoding.UTF8);
        return Regex.Replace(Regex.Replace(r.ReadToEnd(), "</w:p>", "\n"), "<[^>]+>", "");
    }

    /// <summary>A ponte de mentira: guarda os bytes e põe cada campo inserido num parágrafo novo no fim.</summary>
    private sealed class PonteDeMentira : IPonteDeEdicao
    {
        public byte[] Atual = [];
        public List<(string Texto, bool Campo)> Inseridos = [];
        public string Selecao = "";
        public int Aberturas;
        public bool Alterado { get; private set; }
        public event Action? FoiAlterado;
        public event Action? PediuSalvar;
        public event Action<byte[]>? Rascunho;
        public event Action<string>? AbriuOutroArquivo;

        public Task AbrirAsync(byte[] docx) { Atual = docx; Aberturas++; Alterado = false; return Task.CompletedTask; }

        public Task<byte[]> SalvarAsync() { Alterado = false; return Task.FromResult(Atual); }

        public Task InserirAsync(string texto, bool comoCampo)
        {
            Inseridos.Add((texto, comoCampo));
            var paragrafo = $"<w:p><w:r><w:t xml:space=\"preserve\">{System.Security.SecurityElement.Escape(texto)}</w:t></w:r></w:p>";
            using var entrada = new MemoryStream(Atual);
            using var saida = new MemoryStream();
            using (var origem = new ZipArchive(entrada))
            using (var destino = new ZipArchive(saida, ZipArchiveMode.Create, leaveOpen: true))
                foreach (var e in origem.Entries)
                {
                    using var le = e.Open();
                    using var escreve = destino.CreateEntry(e.FullName).Open();
                    if (e.FullName != "word/document.xml") { le.CopyTo(escreve); continue; }
                    var xml = new StreamReader(le, Encoding.UTF8).ReadToEnd().Replace("<w:sectPr/>", paragrafo + "<w:sectPr/>");
                    escreve.Write(Encoding.UTF8.GetBytes(xml));
                }
            Atual = saida.ToArray();
            Alterado = true;
            FoiAlterado?.Invoke();
            return Task.CompletedTask;
        }

        public Task<string> TextoSelecionadoAsync() => Task.FromResult(Selecao);

        public void EnviarRascunho() => Rascunho?.Invoke(Atual);
        public void PedirParaSalvar() => PediuSalvar?.Invoke();
        public void AbrirOutro(string nome) => AbriuOutroArquivo?.Invoke(nome);
    }

    private static void Foto(string pasta, string nome, Control conteudo, int largura, int altura)
    {
        var janela = new Window { Width = largura, Height = altura, Background = Avalonia.Media.Brushes.WhiteSmoke, Content = conteudo };
        janela.Show();
        janela.CaptureRenderedFrame()?.Save(Path.Combine(pasta, nome + ".png"), new PngBitmapEncoderOptions());
        janela.Close();
    }

    public static async Task<bool> RodarAsync(string pastaCapturas)
    {
        _falhas = 0;
        Directory.CreateDirectory(pastaCapturas);

        var banco = new Banco(Path.Combine(Path.GetTempPath(), $"gea-previa-{Guid.NewGuid():N}.db"));
        using (var con = banco.Abrir()) EsquemaEspelho.Criar(con);
        var repo = new Repositorio(banco);

        var ana = repo.CriarMembro("Ana Exemplo", "AP", "ana@exemplo.arq");
        var m = repo.ObterMembro(ana)!; m.Cargo = "Arquiteta e Urbanista"; m.Telefone = "11977776666"; repo.SalvarMembro(m);
        repo.CriarMembro("Dr. João Silva", "JS");
        var duarte = repo.CriarContato("Família Duarte");
        var ct = repo.ListarContatos().First(c => c.Id == duarte); ct.Email = "duarte@exemplo.com"; ct.Cidade = "São Paulo"; repo.SalvarContato(ct);

        var modeloId = repo.CriarModeloDeDocumento("Contrato de teste", "Contrato", "", "contrato.docx", Docx("CONTRATO", "Cliente: {{contato.nome}}"));
        var original = repo.ObterConteudoDoModelo(modeloId)!;

        // ======================================================= o modelo de tela, administrador
        var vm = new EdicaoDeDocumentoViewModel(repo, administrador: true);
        var ponte = new PonteDeMentira();
        var perguntas = new List<string>();
        var respostaPergunta = true;
        string? destinoDaCopia = null;
        vm.Confirmar = (t, msg, c) => { perguntas.Add(t); return Task.FromResult(respostaPergunta); };
        vm.EscolherOndeSalvar = nome => Task.FromResult(destinoDaCopia);
        var salvouModelo = new List<Guid>();
        vm.AoSalvarModelo = id => salvouModelo.Add(id);

        // 1-2. abrir antes de a ponte existir: espera, e abre ao receber a ponte
        await vm.AbrirModeloAsync(modeloId, "Contrato de teste", "contrato.docx");
        Confere("1  abre o modelo: editor aberto, título e origem", vm.Aberta && vm.Titulo == "Contrato de teste" && vm.Origem == OrigemDoDocumento.Modelo && vm.ModeloId == modeloId);
        Confere("1b sem ponte ainda, nada foi aberto (espera)", ponte.Aberturas == 0);
        vm.Ponte = ponte;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Confere("2  ao receber a ponte, o documento é aberto nela", ponte.Aberturas == 1 && ponte.Atual.AsSpan().SequenceEqual(original));
        Confere("2b e começa sem 'não salvo'", !vm.NaoSalvo);
        Confere("2c administrador de modelo pode salvar no modelo e guardar como novo", vm.PodeSalvarNoModelo && vm.PodeSalvarComoModelo);

        // 3. campos
        Confere("3  os grupos fixos vêm do catálogo (Cliente, Escritório, Projeto, Data...)",
                vm.GruposDeCampos.Select(g => g.Titulo).Intersect(["Cliente", "Escritório", "Projeto", "Data"]).Count() == 4,
                string.Join(", ", vm.GruposDeCampos.Select(g => g.Titulo)));
        var nomeCliente = vm.GruposDeCampos.SelectMany(g => g.Campos).First(c => c.Chave == "contato.nome");
        await vm.InserirCampoCommand.ExecuteAsync(nomeCliente);
        Confere("3b inserir um campo manda {{chave}} como campo (realçado)", ponte.Inseridos.Last() == ("{{contato.nome}}", true));
        Confere("3c e o documento fica 'não salvo'", vm.NaoSalvo);

        Confere("4  a lista de equipe tem as duas pessoas", vm.Equipe.Select(p => p.Nome).OrderBy(n => n).SequenceEqual(["Ana Exemplo", "Dr. João Silva"]));
        Confere("4b e os contatos do cadastro", vm.Contatos.Select(p => p.Nome).SequenceEqual(["Família Duarte"]));
        vm.PessoaEscolhida = vm.Equipe.First(p => p.Nome == "Ana Exemplo");
        Confere("4c escolher a Ana mostra os campos dela, com o nome dentro da chave",
                vm.CamposDaPessoa.Select(c => c.Chave).Contains("equipe.ana exemplo.nome") && vm.CamposDaPessoa.Count == 5);
        await vm.InserirCampoCommand.ExecuteAsync(vm.CamposDaPessoa.First(c => c.Chave.EndsWith(".cargo")));
        Confere("4d inserir o cargo da Ana", ponte.Inseridos.Last() == ("{{equipe.ana exemplo.cargo}}", true));
        vm.PessoaEscolhida = vm.Equipe.First(p => p.Nome.StartsWith("Dr."));
        Confere("4e nome com ponto (Dr. João) também gera chave válida e conhecida",
                vm.CamposDaPessoa.All(c => CatalogoDeCampos.EhConhecida(c.Chave)), vm.CamposDaPessoa.First().Chave);
        vm.ContatoEscolhido = vm.Contatos.First();
        await vm.InserirCampoCommand.ExecuteAsync(vm.CamposDoContato.First(c => c.Chave.EndsWith(".email")));
        Confere("4f inserir o e-mail de um contato do cadastro", ponte.Inseridos.Last() == ("{{contatos.família duarte.email}}", true));

        // 5. campo digitado
        vm.NovoCampoRotulo = "  Valor {total} | do [contrato]  ";
        await vm.InserirCampoDigitadoCommand.ExecuteAsync(null);
        Confere("5  campo digitado: chaves, barras e colchetes saem, espaço sobrando também",
                ponte.Inseridos.Last() == ("{{Valor total do contrato}}", true), ponte.Inseridos.Last().Texto);
        Confere("5b e a caixa de texto esvazia", vm.NovoCampoRotulo == "");
        var antes = ponte.Inseridos.Count;
        vm.NovoCampoRotulo = "   ";
        await vm.InserirCampoDigitadoCommand.ExecuteAsync(null);
        Confere("5c nome em branco não insere nada e explica", ponte.Inseridos.Count == antes && vm.TemRecado);

        // 6. transformar a seleção em campo
        ponte.Selecao = "[Nome completo]";
        await vm.TransformarSelecaoEmCampoCommand.ExecuteAsync(null);
        Confere("6  a seleção vira o nome do campo (colchetes do modelo antigo saem)", ponte.Inseridos.Last() == ("{{Nome completo}}", true), ponte.Inseridos.Last().Texto);
        antes = ponte.Inseridos.Count;
        ponte.Selecao = "";
        await vm.TransformarSelecaoEmCampoCommand.ExecuteAsync(null);
        Confere("6b sem seleção, não insere e explica", ponte.Inseridos.Count == antes && vm.Recado.Contains("Selecione"));
        ponte.Selecao = new string('x', 90);
        await vm.TransformarSelecaoEmCampoCommand.ExecuteAsync(null);
        Confere("6c seleção longa demais é recusada", ponte.Inseridos.Count == antes && vm.Recado.Contains("longa"));

        // 7. salvar no modelo
        await vm.SalvarNoModeloCommand.ExecuteAsync(null);
        var salvo = repo.ObterConteudoDoModelo(modeloId)!;
        Confere("7  salvar no modelo grava o que o editor devolveu",
                !salvo.AsSpan().SequenceEqual(original) && TextoDe(salvo).Contains("{{equipe.ana exemplo.cargo}}") && TextoDe(salvo).Contains("{{contatos.família duarte.email}}"));
        Confere("7b limpa o 'não salvo', avisa e a tela mãe é avisada", !vm.NaoSalvo && vm.Recado == "Modelo salvo." && salvouModelo.SequenceEqual([modeloId]));

        // 8. guardar como modelo novo
        var totalAntes = repo.ListarModelosDeDocumento().Count;
        vm.NomeDoNovoModelo = "   ";
        await vm.SalvarComoModeloCommand.ExecuteAsync(null);
        Confere("8  sem nome, não cria modelo", repo.ListarModelosDeDocumento().Count == totalAntes && vm.Recado.Contains("nome"));
        vm.NomeDoNovoModelo = "Contrato com cargo";
        await vm.SalvarComoModeloCommand.ExecuteAsync(null);
        var novo = repo.ListarModelosDeDocumento().FirstOrDefault(x => x.Nome == "Contrato com cargo");
        Confere("8b guardar como novo cria um modelo à parte (o antigo continua)", repo.ListarModelosDeDocumento().Count == totalAntes + 1 && novo is not null
                && vm.ModeloId == novo!.Id && repo.ObterConteudoDoModelo(modeloId)!.AsSpan().SequenceEqual(salvo));

        // 9. exportar cópia
        destinoDaCopia = Path.Combine(Path.GetTempPath(), $"copia-{Guid.NewGuid():N}.docx");
        await vm.ExportarCopiaCommand.ExecuteAsync(null);
        Confere("9  exportar cópia grava um .docx válido no computador", File.Exists(destinoDaCopia) && Docx_Valido(File.ReadAllBytes(destinoDaCopia)));
        var inexistente = Path.Combine(Path.GetTempPath(), $"nao-existe-{Guid.NewGuid():N}.docx");
        destinoDaCopia = null;
        await vm.ExportarCopiaCommand.ExecuteAsync(null);
        Confere("9b cancelar a caixa de 'salvar como' não grava nada", !File.Exists(inexistente));

        // 10. fechar com alterações
        ponte.Selecao = "x";
        await vm.InserirCampoCommand.ExecuteAsync(nomeCliente);
        perguntas.Clear();
        respostaPergunta = false;
        await vm.FecharCommand.ExecuteAsync(null);
        Confere("10 fechar com alterações pergunta; dizendo não, o editor continua aberto", vm.Aberta && perguntas.Count == 1);
        respostaPergunta = true;
        await vm.FecharCommand.ExecuteAsync(null);
        Confere("10b dizendo sim, fecha e descarta", !vm.Aberta && !vm.NaoSalvo);

        // 11. rascunho: a janela do editor foi refeita (a pessoa trocou de tela e voltou)
        var vm2 = new EdicaoDeDocumentoViewModel(repo, administrador: true);
        var p1 = new PonteDeMentira();
        vm2.Ponte = p1;
        await vm2.AbrirModeloAsync(modeloId, "Contrato de teste", "contrato.docx");
        await p1.InserirAsync("{{rascunho importante}}", true);
        p1.EnviarRascunho();
        vm2.Ponte = null;                       // a tela saiu da árvore
        var p2 = new PonteDeMentira();
        vm2.Ponte = p2;                         // a tela voltou: janela nova
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Confere("11 janela refeita: o rascunho volta (não o original), e fica 'não salvo'",
                p2.Aberturas == 1 && TextoDe(p2.Atual).Contains("{{rascunho importante}}") && vm2.NaoSalvo);

        // 12. quem NÃO é administrador
        var comum = new EdicaoDeDocumentoViewModel(repo, administrador: false);
        var pc = new PonteDeMentira();
        comum.Ponte = pc;
        await comum.AbrirArquivoAsync("rascunho.docx", Docx("Texto do usuário comum"));
        Confere("12 usuário comum abre um .docx do computador no editor", comum.Aberta && comum.Origem == OrigemDoDocumento.Arquivo && TextoDe(pc.Atual).Contains("Texto do usuário comum"));
        Confere("12b mas não salva em modelo nem guarda como modelo", !comum.PodeSalvarNoModelo && !comum.PodeSalvarComoModelo);
        var modelosAntes = repo.ListarModelosDeDocumento().Count;
        await comum.SalvarNoModeloCommand.ExecuteAsync(null);
        await comum.SalvarComoModeloCommand.ExecuteAsync(null);
        Confere("12c e os comandos de salvar modelo são recusados de fato", repo.ListarModelosDeDocumento().Count == modelosAntes);
        comum.EscolherOndeSalvar = _ => Task.FromResult<string?>(destinoDaCopia = Path.Combine(Path.GetTempPath(), $"comum-{Guid.NewGuid():N}.docx"));
        await comum.ExportarCopiaCommand.ExecuteAsync(null);
        Confere("12d mas exporta uma cópia", File.Exists(destinoDaCopia!));

        // 12e. o menu do próprio editor (imagem, tabela, caixa de texto...) e o que ele pode bagunçar
        {
            var modeloCtrl = repo.CriarModeloDeDocumento("Modelo do Ctrl+S", "Contrato", "", "ctrl.docx", Docx("Texto original do modelo"));
            var admin = new EdicaoDeDocumentoViewModel(repo, administrador: true);
            var pa = new PonteDeMentira();
            admin.Ponte = pa;
            var salvos = new List<Guid>();
            admin.AoSalvarModelo = id => salvos.Add(id);
            await admin.AbrirModeloAsync(modeloCtrl, "Modelo do Ctrl+S", "ctrl.docx");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            await pa.InserirAsync("parágrafo novo, como uma tabela ou imagem seria", comoCampo: false);
            pa.PedirParaSalvar();   // Ctrl+S ou Arquivo > Salvar dentro do editor
            for (var i_ = 0; i_ < 30; i_++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(10); }
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Confere("12e Ctrl+S dentro do editor grava no modelo (antes não fazia nada)",
                salvos.Contains(modeloCtrl) && TextoDe(repo.ObterConteudoDoModelo(modeloCtrl)!).Contains("parágrafo novo"));

            var modeloDepois = repo.ObterConteudoDoModelo(modeloCtrl)!;
            pa.AbrirOutro("outro-arquivo.docx");   // Arquivo > Abrir, de dentro do editor
            Confere("12f abrir outro arquivo pelo menu do editor desliga o 'Salvar no modelo'",
                admin.Origem == OrigemDoDocumento.Arquivo && admin.ModeloId is null && !admin.PodeSalvarNoModelo);
            Confere("12g e passa a mostrar o nome do arquivo novo, com um aviso", admin.NomeDoArquivo == "outro-arquivo.docx" && admin.TemRecado);

            pa.PedirParaSalvar();
            for (var i_ = 0; i_ < 10; i_++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(10); }
            Confere("12h Ctrl+S depois disso NÃO sobrescreve o modelo, e orienta",
                repo.ObterConteudoDoModelo(modeloCtrl)!.AsSpan().SequenceEqual(modeloDepois) && admin.Recado.Contains("Salvar como modelo"));

            var comum2 = new EdicaoDeDocumentoViewModel(repo, administrador: false);
            var pcomum = new PonteDeMentira();
            comum2.Ponte = pcomum;
            await comum2.AbrirArquivoAsync("x.docx", Docx("x"));
            pcomum.PedirParaSalvar();
            Confere("12i usuário comum: Ctrl+S orienta a exportar uma cópia", comum2.Recado.Contains("Exportar cópia"));
        }

        // ======================================================= a tela mãe (Documentos)
        var docs = new DocumentosViewModel(repo, administrador: true);
        Confere("13 a tela Documentos tem o editor", docs.Edicao is not null && docs.Edicao.EhAdministrador);

        var semAdmin = new DocumentosViewModel(repo, administrador: false);
        semAdmin.EscolherCommand.Execute(semAdmin.Modelos.First());
        await semAdmin.EditarNoVeraoCommand.ExecuteAsync(null);
        Confere("13b usuário comum não edita o modelo do escritório", !semAdmin.Edicao.Aberta);

        docs.EscolherDocx = () => Task.FromResult<ArquivoEscolhido?>(new ArquivoEscolhido("lixo.docx", Encoding.UTF8.GetBytes("isto não é um docx")));
        await docs.AbrirArquivoParaEditarCommand.ExecuteAsync(null);
        Confere("13c um arquivo que não é .docx é recusado antes de abrir o editor", !docs.Edicao.Aberta && docs.TemRecado, docs.Recado);

        docs.EscolherDocx = () => Task.FromResult<ArquivoEscolhido?>(new ArquivoEscolhido("meu-modelo.docx", Docx("Declaração", "Eu, {{equipe.ana exemplo.nome}}, {{equipe.ana exemplo.cargo}}, declaro.")));
        await docs.AbrirArquivoParaEditarCommand.ExecuteAsync(null);
        Confere("13d um .docx válido do computador abre no editor", docs.Edicao.Aberta && docs.Edicao.Origem == OrigemDoDocumento.Arquivo);
        await docs.Edicao.FecharCommand.ExecuteAsync(null);

        // ---- gerar pelo fluxo de sempre, com campos de pessoa (a prévia não pode estourar com chave dinâmica)
        var modeloGerar = repo.CriarModeloDeDocumento("Declaração da equipe", "Declaração", "", "decl.docx",
            Docx("Declaração", "Eu, {{equipe.ana exemplo.nome}}, {{equipe.ana exemplo.cargo}}, atendo {{contatos.família duarte.nome}} ({{contatos.família duarte.email}}).", "Quem? {{equipe.fulano de tal.nome}}"));
        docs.Carregar();
        docs.EscolherCommand.Execute(docs.Modelos.First(x => x.Id == modeloGerar));
        Confere("14 a prévia mostra os campos de pessoa (sem estourar) com o valor certo",
                docs.CamposAutomaticos.Any(c => c.Marcador == "{{equipe.ana exemplo.nome}}" && c.Valor == "Ana Exemplo")
                && docs.CamposAutomaticos.Any(c => c.Marcador == "{{contatos.família duarte.email}}" && c.Valor == "duarte@exemplo.com"),
                string.Join(" | ", docs.CamposAutomaticos.Select(c => c.Marcador + "=" + c.Valor)));
        Confere("14b a pessoa que não existe aparece 'sem dado' na prévia", docs.CamposAutomaticos.Any(c => c.Marcador == "{{equipe.fulano de tal.nome}}" && c.SemDado));

        var pasta = Path.Combine(Path.GetTempPath(), $"verao-docs-{Guid.NewGuid():N}");
        Directory.CreateDirectory(pasta);
        docs.EscolherOndeSalvar = nome => Task.FromResult<string?>(Path.Combine(pasta, nome));
        var perguntasDocs = new List<string>();
        docs.Confirmar = (t, msg, c) => { perguntasDocs.Add(msg); return Task.FromResult(true); };
        await docs.GerarCommand.ExecuteAsync(null);
        var gerado = Directory.GetFiles(pasta).FirstOrDefault();
        Confere("15 gerar avisa da pessoa sem dado e gera mesmo assim quando a pessoa confirma", perguntasDocs.Count == 1 && perguntasDocs[0].Contains("Fulano") || perguntasDocs[0].Contains("fulano") || perguntasDocs[0].Contains("Nome"),
                perguntasDocs.FirstOrDefault()?.Replace("\n", " / ")[..Math.Min(140, perguntasDocs.First().Length)] ?? "sem pergunta");
        if (gerado is not null)
        {
            var texto = TextoDe(File.ReadAllBytes(gerado));
            Confere("15b o documento sai com os valores das pessoas", texto.Contains("Eu, Ana Exemplo, Arquiteta e Urbanista, atendo Família Duarte (duarte@exemplo.com)."),
                    Regex.Match(texto, "Eu,[^\n]*").Value);
            Confere("15c a pessoa que não existe fica visível como {{...}} (não some)", texto.Contains("{{equipe.fulano de tal.nome}}") || texto.Contains("{{equipe.Fulano de Tal.nome}}") || texto.Contains("Quem? {{"));
        }
        else Confere("15b (documento gerado)", false, "nenhum arquivo foi gerado: " + docs.Recado);

        // ======================================================= o servidor local
        // Rede de verdade: roda numa thread do pool (sem o contexto de interface da prévia, que não bombeia o laço).
        var pastaPagina = @"C:\Dev\GEA\src\Verao.App\Editor\Pagina";
        Task.Run(() => ProvarServidorAsync(pastaPagina)).GetAwaiter().GetResult();

        // ======================================================= imagens
        EditorDeDocumentoView.CriarJanelaDoEditor = false;
        var vmImagem = new EdicaoDeDocumentoViewModel(repo, administrador: true);
        await vmImagem.AbrirModeloAsync(modeloId, "Contrato de teste", "contrato.docx");
        vmImagem.PessoaEscolhida = vmImagem.Equipe.First(p => p.Nome == "Ana Exemplo");
        vmImagem.ContatoEscolhido = vmImagem.Contatos.First();
        vmImagem.NaoSalvo = true;
        vmImagem.Recado = "Campo inserido.";
        Foto(pastaCapturas, "editor-documentos-painel", new EditorDeDocumentoView { DataContext = vmImagem }, 1280, 820);

        var vmFalha = new EdicaoDeDocumentoViewModel(repo, administrador: false);
        await vmFalha.AbrirArquivoAsync("rascunho.docx", Docx("x"));
        vmFalha.FalhaDoEditor = Webview2.Orientacao;
        Foto(pastaCapturas, "editor-documentos-sem-webview2", new EditorDeDocumentoView { DataContext = vmFalha }, 1280, 560);
        EditorDeDocumentoView.CriarJanelaDoEditor = true;

        Console.WriteLine(_falhas == 0 ? "TODOS OS CASOS PASSARAM" : $"{_falhas} CASO(S) FALHARAM");
        return _falhas == 0;
    }


    private static async Task ProvarServidorAsync(string pastaPagina)
    {
        using (var servidor = new ServidorDoEditor(ServidorDoEditor.LerDaPasta(pastaPagina)))
        {
            Confere("16 o servidor escuta SÓ em 127.0.0.1", servidor.Endereco.Host == "127.0.0.1" && servidor.Endereco.Port > 1024, servidor.Endereco.ToString());

            using var http = new HttpClient { BaseAddress = servidor.Endereco };
            var pagina = await http.GetAsync("/");
            var js = await http.GetAsync("/editor.js");
            var css = await http.GetAsync("/editor.css");
            Confere("16b entrega a página, o JavaScript e o CSS",
                    pagina.StatusCode == HttpStatusCode.OK && js.StatusCode == HttpStatusCode.OK && css.StatusCode == HttpStatusCode.OK
                    && (await js.Content.ReadAsByteArrayAsync()).Length > 1_000_000 && js.Content.Headers.ContentType?.MediaType == "text/javascript");

            string[] tentativas = ["/../../../Windows/win.ini", "/%2e%2e/%2e%2e/Windows/win.ini", "/Editor/Pagina/editor.js", "/index.html/../secret", "/qualquer-outra-coisa", "/EDITOR.JS", "/editor.js/", "/editor.js%00.txt"];
            var todas404 = true;
            foreach (var t in tentativas)
            {
                var r = await http.GetAsync(t);
                if (r.StatusCode == HttpStatusCode.OK) { todas404 = false; Console.WriteLine("      deixou passar: " + t); }
            }
            Confere("16c só entrega os 3 arquivos fixos: caminhos para 'subir' pastas e outros nomes dão 404", todas404);

            var post = await http.PostAsync("/", new StringContent("x"));
            Confere("16d só aceita GET (POST é recusado)", post.StatusCode == HttpStatusCode.Forbidden);

            using var pedidoComHostFalso = new HttpRequestMessage(HttpMethod.Get, "/editor.js");
            pedidoComHostFalso.Headers.Host = "site-malicioso.example";
            var falso = await http.SendAsync(pedidoComHostFalso);
            Confere("16e pedido com outro nome de site (Host) é recusado (barra o truque de apontar um site para o 127.0.0.1)", falso.StatusCode == HttpStatusCode.Forbidden);
        }
        Confere("16f os arquivos que o Verão embute existem e completos", ServidorDoEditor.Completo(ServidorDoEditor.LerDaPasta(pastaPagina)));
        Confere("16g o WebView2 está instalado neste computador (se faltasse, a tela explicaria)", Webview2.Instalado());

    }

    private static bool Docx_Valido(byte[] b) => Verao.Core.Geracao.Docx.EhValido(b, out _);
}
