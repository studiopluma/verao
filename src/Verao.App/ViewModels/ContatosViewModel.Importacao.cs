using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core;
using Verao.Core.Importacao;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>Uma linha da conferência: o contato que seria criado, com a caixa de marcar.</summary>
public sealed partial class LinhaDaImportacaoItem : ObservableObject
{
    private readonly Action _aoMarcar;

    public LinhaDaImportacaoItem(LinhaImportada linha, Action aoMarcar)
    {
        Linha = linha;
        _aoMarcar = aoMarcar;
        Marcada = linha.Marcada;
    }

    public LinhaImportada Linha { get; }

    public int NumeroNaPlanilha => Linha.LinhaNaPlanilha;
    public string Nome => Linha.Contato.Nome.Length > 0 ? Linha.Contato.Nome : "(sem nome)";

    /// <summary>"CPF 123.456.789-09 · (28) 99999-0000 · maria@x.com" — o que identifica o contato, numa linha.</summary>
    public string Detalhe
    {
        get
        {
            var c = Linha.Contato;
            var partes = new List<string>();
            if (c.Documento.Length > 0) partes.Add((c.Documento.Length > 11 ? "CNPJ " : "CPF ") + Documentos.FormatarDocumento(c.Documento));
            if (c.Telefone.Length > 0) partes.Add(Documentos.FormatarTelefone(c.Telefone));
            if (c.Email.Length > 0) partes.Add(c.Email);
            return string.Join(" · ", partes);
        }
    }

    public string SituacaoTexto => Linha.Situacao switch
    {
        SituacaoDaLinha.Novo => "Novo",
        SituacaoDaLinha.Atencao => "Conferir",
        SituacaoDaLinha.Revisar => "Revisar",
        _ => "Já existe"
    };

    public bool EhRevisar => Linha.Situacao is SituacaoDaLinha.Revisar;
    public bool EhDuplicado => Linha.Situacao is SituacaoDaLinha.Duplicado;
    public bool EhAtencao => Linha.Situacao is SituacaoDaLinha.Atencao;

    public string AvisosTexto => string.Join("  ·  ", Linha.Avisos);
    public bool TemAvisos => Linha.Avisos.Count > 0;

    [ObservableProperty] public partial bool Marcada { get; set; }

    partial void OnMarcadaChanged(bool value)
    {
        Linha.Marcada = value;
        _aoMarcar();
    }
}

public partial class ContatosViewModel
{
    /// <summary>Abre a caixa de escolha de arquivo; quem liga é a tela.</summary>
    public Func<Task<ArquivoEscolhido?>>? EscolherPlanilha { get; set; }

    public ObservableCollection<LinhaDaImportacaoItem> LinhasDaImportacao { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrandoLista))]
    public partial bool ImportacaoAberta { get; set; }

    [ObservableProperty] public partial string ArquivoDaImportacao { get; set; } = "";
    [ObservableProperty] public partial string ColunasDaImportacao { get; set; } = "";
    [ObservableProperty] public partial string AvisosGeraisDaImportacao { get; set; } = "";
    [ObservableProperty] public partial string ResumoDaImportacao { get; set; } = "";
    [ObservableProperty] public partial string TextoDoBotaoImportar { get; set; } = "Importar";
    [ObservableProperty] public partial bool PodeImportar { get; set; }

    /// <summary>O que aconteceu na última importação ou tentativa: aparece sobre a lista.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemRecadoDaImportacao))]
    public partial string RecadoDaImportacao { get; set; } = "";

    public bool TemRecadoDaImportacao => RecadoDaImportacao.Length > 0;
    public bool TemAvisosGerais => AvisosGeraisDaImportacao.Length > 0;

    partial void OnAvisosGeraisDaImportacaoChanged(string value) => OnPropertyChanged(nameof(TemAvisosGerais));

    /// <summary>
    /// Escolhe uma planilha (.xlsx), lê, e abre a conferência. Nada é gravado
    /// aqui: o que for importar é decidido na tela, linha a linha.
    /// </summary>
    [RelayCommand]
    private async Task ImportarPlanilhaAsync()
    {
        RecadoDaImportacao = "";
        if (EscolherPlanilha is null) return;

        var arquivo = await EscolherPlanilha();
        if (arquivo is null) return;

        AnaliseDaPlanilha analise;
        try
        {
            var linhas = Planilha.LerPrimeiraAba(arquivo.Bytes);
            analise = ImportacaoDeContatos.Analisar([.. linhas.Select(l => (IReadOnlyList<string>)l)], _repo.ListarContatos());
        }
        catch (InvalidDataException e)
        {
            RecadoDaImportacao = e.Message;
            return;
        }
        catch (Exception e)
        {
            Registro.Erro("Contatos: ler planilha", e);
            RecadoDaImportacao = "Não consegui ler a planilha: " + e.Message;
            return;
        }

        if (analise.Erro is not null)
        {
            RecadoDaImportacao = analise.Erro;
            return;
        }

        if (analise.Linhas.Count == 0)
        {
            RecadoDaImportacao = "A planilha não tem nenhuma linha de cliente abaixo dos títulos.";
            return;
        }

        LinhasDaImportacao.Clear();
        foreach (var l in analise.Linhas)
            LinhasDaImportacao.Add(new LinhaDaImportacaoItem(l, AtualizarResumoDaImportacao));

        ArquivoDaImportacao = arquivo.Nome;
        ColunasDaImportacao = "Colunas entendidas: " + string.Join(", ", analise.ColunasReconhecidas);
        AvisosGeraisDaImportacao = string.Join("\n", analise.AvisosGerais);
        AtualizarResumoDaImportacao();
        ImportacaoAberta = true;
    }

    private void AtualizarResumoDaImportacao()
    {
        var total = LinhasDaImportacao.Count;
        var marcadas = LinhasDaImportacao.Count(l => l.Marcada);
        var revisar = LinhasDaImportacao.Count(l => l.EhRevisar);
        var duplicados = LinhasDaImportacao.Count(l => l.EhDuplicado);

        ResumoDaImportacao = $"{total} linhas na planilha · {marcadas} marcadas para importar";
        if (revisar > 0) ResumoDaImportacao += $" · {revisar} para revisar";
        if (duplicados > 0) ResumoDaImportacao += $" · {duplicados} já existem";

        PodeImportar = marcadas > 0;
        TextoDoBotaoImportar = marcadas == 1 ? "Importar 1 contato" : $"Importar {marcadas} contatos";
    }

    [RelayCommand]
    private void MarcarTodasAsDaImportacao()
    {
        // Só as que não são duplicadas: importar de novo quem já existe cria um
        // segundo cadastro igual, que é justamente o que se quer evitar.
        foreach (var l in LinhasDaImportacao.Where(l => !l.EhDuplicado)) l.Marcada = true;
    }

    [RelayCommand]
    private void DesmarcarTodasAsDaImportacao()
    {
        foreach (var l in LinhasDaImportacao) l.Marcada = false;
    }

    [RelayCommand]
    private void CancelarImportacao()
    {
        ImportacaoAberta = false;
        LinhasDaImportacao.Clear();
    }

    [RelayCommand]
    private void ConfirmarImportacao()
    {
        var escolhidas = LinhasDaImportacao.Where(l => l.Marcada).Select(l => l.Linha.Contato).ToList();
        if (escolhidas.Count == 0) return;

        try
        {
            _repo.ImportarContatos(escolhidas);
        }
        catch (Exception e)
        {
            Registro.Erro("Contatos: importar planilha", e);
            RecadoDaImportacao = "Não consegui importar; nenhum contato foi criado. " + e.Message;
            return;
        }

        var conferir = LinhasDaImportacao.Count(l => l.Marcada && l.EhAtencao);

        ImportacaoAberta = false;
        LinhasDaImportacao.Clear();
        Carregar();

        RecadoDaImportacao = escolhidas.Count == 1
            ? "1 contato importado."
            : $"{escolhidas.Count} contatos importados.";
        if (conferir > 0)
            RecadoDaImportacao += $" {conferir} deles têm algo a conferir (endereço em texto livre, por exemplo): abra o contato e complete.";
    }
}
