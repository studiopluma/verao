using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>
/// A tela de Arquivos: navega pela pasta de projetos do escritório e abre o
/// que encontrar.
///
/// Sem login, sem token, sem API do Google: a pasta é lida direto do disco,
/// como qualquer outra pasta do Windows. Isso só funciona porque o Google
/// Drive para Computador já está instalado e sincronizando — ele é quem
/// mantém essa pasta local igual à da nuvem, nos dois sentidos, sozinho. O
/// Verão só lê e escreve nela, do mesmo jeito que o Explorador de Arquivos
/// faria; quem sobe e desce da nuvem é o Google, em segundo plano.
///
/// Essa troca (de chamar a API do Google para só ler uma pasta local) foi
/// decisão do dono: a API, sem o aplicativo passar pela revisão pública do
/// Google, exigia reconectar a cada 7 dias e cadastrar à mão cada e-mail que
/// fosse usar — instável demais para uma tela do dia a dia.
/// </summary>
public sealed partial class ArquivosViewModel : ViewModelBase
{
    // Onde fica o arquivo de configuração desta máquina — cada máquina aponta
    // para o próprio caminho (a letra do Drive pode variar de pessoa para
    // pessoa), por isso é um arquivo local, e não algo em "config" (que
    // sincroniza para o escritório inteiro).
    //
    // Não é "readonly" de propósito: a .previa troca esta pasta por reflexão
    // antes de testar, para nunca escrever por cima da escolha de verdade de
    // quem estiver rodando o aplicativo nesta máquina — mesma razão pela qual
    // o banco de prévia nunca é o espelho do escritório.
    private static string PastaConfiguracao = PastaDoAplicativo.Raiz();

    /// <summary>
    /// Um arquivo por escritório, não um só — mesmo padrão de
    /// "espelho-{id}.db" (ver <see cref="Banco.CaminhoDoEspelho"/>). Sem
    /// isto, trocar de conta na mesma máquina (outro escritório, outro
    /// login) reaproveitaria a pasta de quem usou o Verão ali antes: os
    /// arquivos de um escritório iriam parar na pasta do outro.
    /// </summary>
    private static string ArquivoDaEmpresa(Guid empresaId) =>
        Path.Combine(PastaConfiguracao, $"arquivos-raiz-{empresaId:N}.txt");

    private readonly Repositorio _repo;
    private readonly Guid _empresaId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemRaizLocal))]
    public partial string? RaizLocal { get; set; }

    public bool TemRaizLocal => RaizLocal is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemRecado))]
    public partial string Recado { get; set; } = "";

    public bool TemRecado => Recado.Length > 0;

    [ObservableProperty] public partial bool SemItens { get; set; } = true;

    public ObservableCollection<ItemArquivoViewModel> Itens { get; } = [];

    /// <summary>A trilha até a pasta atual, a raiz incluída — cada elemento
    /// é onde clicar para voltar até ali.</summary>
    public ObservableCollection<TrilhaArquivoViewModel> Trilha { get; } = [];

    private string? _pastaAtual;

    public ArquivosViewModel(Repositorio repo, Sessao? sessao = null)
    {
        _repo = repo;
        _empresaId = sessao?.EmpresaId ?? Guid.Empty;

        RaizLocal = LerRaizLocal(_empresaId);
        if (RaizLocal is not null) AbrirPasta(RaizLocal);
    }

    /// <summary>Pública: <see cref="EdicaoProjetoViewModel"/> e
    /// <see cref="ViewModels.AcompanhamentoBriefingViewModel.ProcessarLeadsAutomaticamenteAsync"/>
    /// usam para achar a pasta de projetos sem precisar desta tela ter sido
    /// aberta antes.</summary>
    public static string? LerRaizLocal(Guid empresaId)
    {
        try
        {
            var arquivo = ArquivoDaEmpresa(empresaId);
            if (!File.Exists(arquivo)) return null;
            var caminho = File.ReadAllText(arquivo).Trim();
            return caminho.Length > 0 && Directory.Exists(caminho) ? caminho : null;
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("ArquivosViewModel", ex_);
            return null;
        }
    }

    /// <summary>Chamada pela tela depois do seletor nativo de pasta do
    /// Windows escolher onde os projetos ficam.</summary>
    public void DefinirRaizLocal(string caminho)
    {
        RaizLocal = caminho;
        try { File.WriteAllText(ArquivoDaEmpresa(_empresaId), caminho); } catch { /* tenta de novo na próxima escolha */ }

        AbrirPasta(caminho);
    }

    // -------------------------------------------------------------- navegação

    public void AbrirPasta(string caminho)
    {
        Recado = "";
        try
        {
            _pastaAtual = caminho;

            var pastas = Directory.EnumerateDirectories(caminho)
                .OrderBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase)
                .Select(p => new ItemArquivoViewModel(p, ehPasta: true));

            var arquivos = Directory.EnumerateFiles(caminho)
                .OrderBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase)
                .Select(a => new ItemArquivoViewModel(a, ehPasta: false));

            Itens.Clear();
            foreach (var i in pastas) Itens.Add(i);
            foreach (var i in arquivos) Itens.Add(i);
            SemItens = Itens.Count == 0;

            MontarTrilha(caminho);
        }
        catch (Exception e)
        {
            // Alvo comum: a pasta sumiu (Drive ainda sincronizando, ou
            // alguém apagou do outro lado) ou o Drive nem está aberto agora.
            Recado = "Não consegui abrir essa pasta: " + e.Message;
        }
    }

    public void AbrirItem(ItemArquivoViewModel item)
    {
        if (item.EhPasta)
        {
            AbrirPasta(item.Caminho);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(item.Caminho) { UseShellExecute = true });
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("ArquivosViewModel", ex_);
            Recado = "Não consegui abrir esse arquivo. Verifique se há um aplicativo instalado para esse tipo.";
        }
    }

    private void MontarTrilha(string caminho)
    {
        Trilha.Clear();
        if (RaizLocal is null) return;

        Trilha.Add(new TrilhaArquivoViewModel(RaizLocal, NomeDaPasta(RaizLocal)));

        var relativo = Path.GetRelativePath(RaizLocal, caminho);
        if (relativo == ".") return;

        var atual = RaizLocal;
        foreach (var segmento in relativo.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            atual = Path.Combine(atual, segmento);
            Trilha.Add(new TrilhaArquivoViewModel(atual, segmento));
        }
    }

    private static string NomeDaPasta(string caminho) =>
        Path.GetFileName(caminho.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) is { Length: > 0 } nome
            ? nome
            : caminho;   // uma raiz de disco (ex. "G:\") não tem nome de pasta — mostra o caminho mesmo
}

/// <summary>Uma pasta ou um arquivo da lista — pronto para o XAML.</summary>
public sealed class ItemArquivoViewModel(string caminho, bool ehPasta)
{
    public string Caminho { get; } = caminho;
    public string Nome { get; } = Path.GetFileName(caminho);
    public bool EhPasta { get; } = ehPasta;
}

/// <summary>Um degrau da trilha de navegação.</summary>
public sealed record TrilhaArquivoViewModel(string Caminho, string Nome);
