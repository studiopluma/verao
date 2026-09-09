using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Verao.Core.Modelos;

namespace Verao.Data;

/// <summary>
/// Levar modelos para dentro e para fora do Verão.
///
/// Dois formatos, por dois motivos diferentes:
///
/// O <b>CSV de etapa, tarefa e item</b> é o que o escritório já tinha em outra
/// ferramenta. Ele não sabe de duração nem de dependência — traz a lista de
/// trabalho, que é a parte difícil de escrever.
///
/// O <b>JSON</b> é o formato do próprio Verão, e guarda tudo: duração, folga,
/// corrente de dependências, prioridade e checklist. É o que serve para mandar
/// um modelo pronto a outro escritório.
/// </summary>
public static class ModelosEmArquivo
{
    // ------------------------------------------------------------------- CSV

    /// <summary>Uma linha do arquivo, já separada.</summary>
    private sealed record LinhaCsv(string Etapa, string Tarefa, string Item);

    /// <summary>Quantas etapas, tarefas e itens entraram.</summary>
    public readonly record struct ResumoImportado(
        Guid ModeloId, int Etapas, int Tarefas, int Itens);

    /// <summary>
    /// Lê um CSV com as colunas Etapa, Tarefa e Item do Checklist — uma linha
    /// por item — e cria o modelo correspondente.
    ///
    /// As tarefas nascem com um dia de duração e sem dependência: o arquivo não
    /// diz nada sobre prazos, e inventar uma corrente seria dar como certo algo
    /// que ninguém escreveu. A tela de modelos existe para isso.
    /// </summary>
    public static ResumoImportado ImportarCsv(Repositorio repo, string caminho,
                                              string? nome = null)
    {
        var linhas = LerCsv(File.ReadAllLines(caminho, DetectarCodificacao(caminho)));

        if (linhas.Count == 0)
            throw new InvalidOperationException(
                "O arquivo não tem nenhuma linha de dados. Confira se ele tem as colunas "
                + "Etapa, Tarefa e Item do Checklist.");

        var modeloId = repo.CriarModelo(nome ?? NomeDoArquivo(caminho));

        // Preserva a ordem em que as coisas aparecem no arquivo: é a ordem em
        // que o escritório pensa o trabalho, e vira a ordem do cronograma.
        var etapas = new List<string>();
        var tarefas = new Dictionary<(string, string), Guid>();
        var itens = 0;

        foreach (var l in linhas)
        {
            if (!etapas.Contains(l.Etapa)) etapas.Add(l.Etapa);

            var chave = (l.Etapa, l.Tarefa);
            if (!tarefas.TryGetValue(chave, out var tarefaId))
            {
                tarefaId = repo.CriarTarefaDoModelo(modeloId, l.Tarefa, l.Etapa);
                tarefas[chave] = tarefaId;
            }

            if (l.Item.Length == 0) continue;

            repo.AdicionarItemDoModelo(tarefaId, l.Item);
            itens++;
        }

        return new ResumoImportado(modeloId, etapas.Count, tarefas.Count, itens);
    }

    /// <summary>
    /// Separa o arquivo. Aceita ponto e vírgula ou vírgula como separador, e
    /// aspas em volta do texto — os dois aparecem conforme quem exportou.
    /// </summary>
    private static List<LinhaCsv> LerCsv(string[] linhas)
    {
        var resultado = new List<LinhaCsv>();
        if (linhas.Length == 0) return resultado;

        var separador = linhas[0].Count(c => c == ';') >= linhas[0].Count(c => c == ',')
            ? ';'
            : ',';

        // A primeira linha é o cabeçalho quando fala de etapa e tarefa.
        var primeira = linhas[0].ToLowerInvariant();
        var comeco = primeira.Contains("etapa") && primeira.Contains("tarefa") ? 1 : 0;

        for (var i = comeco; i < linhas.Length; i++)
        {
            var campos = Separar(linhas[i], separador);
            if (campos.Count == 0 || campos.All(c => c.Length == 0)) continue;

            resultado.Add(new LinhaCsv(
                campos.Count > 0 ? campos[0] : "",
                campos.Count > 1 ? campos[1] : "",
                campos.Count > 2 ? campos[2] : ""));
        }

        return resultado;
    }

    private static List<string> Separar(string linha, char separador)
    {
        var campos = new List<string>();
        var atual = new StringBuilder();
        var dentroDeAspas = false;

        for (var i = 0; i < linha.Length; i++)
        {
            var c = linha[i];

            if (c == '"')
            {
                // Duas aspas seguidas dentro do texto valem uma aspa literal.
                if (dentroDeAspas && i + 1 < linha.Length && linha[i + 1] == '"')
                {
                    atual.Append('"');
                    i++;
                }
                else dentroDeAspas = !dentroDeAspas;
            }
            else if (c == separador && !dentroDeAspas)
            {
                campos.Add(atual.ToString().Trim());
                atual.Clear();
            }
            else atual.Append(c);
        }

        campos.Add(atual.ToString().Trim());
        return campos;
    }

    /// <summary>
    /// Arquivo salvo no Excel brasileiro costuma vir em Windows-1252, e o
    /// exportado por ferramenta web vem em UTF-8. Ler no formato errado
    /// transforma "Anteprojeto" em "AnteproÃ§eto" — nada quebra, e todo o
    /// texto fica sujo.
    /// </summary>
    private static Encoding DetectarCodificacao(string caminho)
    {
        var bytes = File.ReadAllBytes(caminho);

        // Marca de UTF-8 no começo do arquivo não deixa dúvida.
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return new UTF8Encoding(true);

        try
        {
            // Sequência inválida em UTF-8 levanta erro em vez de virar "?".
            new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
            return new UTF8Encoding(false);
        }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(1252);
        }
    }

    private static string NomeDoArquivo(string caminho)
    {
        var bruto = Path.GetFileNameWithoutExtension(caminho)
                        .Replace('_', ' ')
                        .Replace('-', ' ')
                        .Trim();

        // "checklist_projeto_interiores" vira "Projeto interiores".
        if (bruto.StartsWith("checklist ", StringComparison.OrdinalIgnoreCase))
            bruto = bruto[10..];

        return bruto.Length == 0
            ? "Modelo importado"
            : char.ToUpperInvariant(bruto[0]) + bruto[1..];
    }

    // ------------------------------------------------------------------ JSON

    private sealed class ArquivoModelo
    {
        public string Formato { get; set; } = "gea.modelo";
        public int Versao { get; set; } = 1;
        public string Nome { get; set; } = "";
        public string Descricao { get; set; } = "";
        public List<TarefaExportada> Tarefas { get; set; } = [];
    }

    private sealed class TarefaExportada
    {
        public string Etapa { get; set; } = "";
        public string Titulo { get; set; } = "";
        public string Descricao { get; set; } = "";
        public int Prioridade { get; set; } = 1;
        public int DuracaoDias { get; set; } = 1;
        public int FolgaDias { get; set; }

        /// <summary>
        /// Posição da tarefa anterior nesta mesma lista, ou nulo. Guardar a
        /// posição em vez do identificador é o que permite importar o arquivo
        /// noutro escritório: identificador de lá não existe aqui.
        /// </summary>
        public int? DependeDe { get; set; }

        public List<string> Checklist { get; set; } = [];
    }

    private static readonly JsonSerializerOptions Formatacao = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static void ExportarJson(Repositorio repo, Guid modeloId, string caminho)
    {
        var modelo = repo.ObterModelo(modeloId)
            ?? throw new InvalidOperationException("Modelo não encontrado.");

        var tarefas = repo.ListarTarefasDoModelo(modeloId);
        var posicao = tarefas.Select((t, i) => (t.Id, i)).ToDictionary(x => x.Id, x => x.i);

        var arquivo = new ArquivoModelo
        {
            Nome = modelo.Nome,
            Descricao = modelo.Descricao,
            Tarefas = [.. tarefas.Select(t => new TarefaExportada
            {
                Etapa = t.Etapa,
                Titulo = t.Titulo,
                Descricao = t.Descricao,
                Prioridade = (int)t.Prioridade,
                DuracaoDias = t.DuracaoDias,
                FolgaDias = t.FolgaDias,
                DependeDe = t.DependeDe is { } d && posicao.TryGetValue(d, out var p) ? p : null,
                Checklist = [.. repo.ListarItensDoModelo(t.Id).Select(i => i.Texto)]
            })]
        };

        File.WriteAllText(caminho, JsonSerializer.Serialize(arquivo, Formatacao),
                          new UTF8Encoding(false));
    }

    public static ResumoImportado ImportarJson(Repositorio repo, string caminho,
                                               string? nome = null)
    {
        ArquivoModelo? arquivo;
        try
        {
            arquivo = JsonSerializer.Deserialize<ArquivoModelo>(
                File.ReadAllText(caminho),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException)
        {
            throw new InvalidOperationException(
                "Este arquivo não é um modelo do Verão. Se ele veio de outra ferramenta, "
                + "use a importação de CSV.");
        }

        if (arquivo is null || arquivo.Tarefas.Count == 0)
            throw new InvalidOperationException("O arquivo não tem nenhuma tarefa.");

        var modeloId = repo.CriarModelo(nome ?? arquivo.Nome, arquivo.Descricao);

        var criadas = new List<Guid>();
        foreach (var t in arquivo.Tarefas)
        {
            var id = repo.CriarTarefaDoModelo(modeloId, t.Titulo, t.Etapa);
            criadas.Add(id);

            foreach (var item in t.Checklist)
                repo.AdicionarItemDoModelo(id, item);
        }

        // Segunda volta, quando todas já existem e a corrente pode ser ligada.
        for (var i = 0; i < arquivo.Tarefas.Count; i++)
        {
            var t = arquivo.Tarefas[i];

            repo.SalvarTarefaDoModelo(new ModeloTarefa
            {
                Id = criadas[i],
                ModeloId = modeloId,
                Etapa = t.Etapa,
                Titulo = t.Titulo,
                Descricao = t.Descricao,
                Prioridade = (Prioridade)t.Prioridade,
                DuracaoDias = Math.Max(1, t.DuracaoDias),
                FolgaDias = Math.Max(0, t.FolgaDias),

                // Aponta para si mesma ou para fora da lista: trata como sem
                // anterior. Arquivo de fora não é confiável por natureza.
                DependeDe = t.DependeDe is { } d && d >= 0 && d < criadas.Count && d != i
                    ? criadas[d]
                    : null,
                Ordem = i
            });
        }

        return new ResumoImportado(
            modeloId,
            arquivo.Tarefas.Select(t => t.Etapa).Distinct().Count(),
            arquivo.Tarefas.Count,
            arquivo.Tarefas.Sum(t => t.Checklist.Count));
    }
}
