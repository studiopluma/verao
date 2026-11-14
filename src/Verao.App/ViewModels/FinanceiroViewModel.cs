using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>
/// O módulo Financeiro: a Calculadora de Custo Fixo Inicial e o catálogo de
/// Tipos de Projeto, lado a lado como duas abas. Descrito em
/// claude/verao-financeiro-precificacao-base.md.
///
/// O Custo Fixo é dado financeiro sensível — só quem administra vê. Esta
/// classe é quem decide isso para a tela: sem sessão (o pré-visualizador do
/// editor) ou sem `EhAdministrador`, a aba nem aparece como opção. A
/// proteção de verdade mora no servidor; isto aqui só evita oferecer o que
/// seria recusado.
/// </summary>
public partial class FinanceiroViewModel : ViewModelBase
{
    private readonly Sessao? _sessao;

    public CustoFixoViewModel? CustoFixo { get; }
    public TiposDeProjetoViewModel TiposDeProjeto { get; }

    /// <summary>
    /// Ao contrário do Custo Fixo, a tela de Salário é visível a qualquer
    /// integrante — só que cada um vê a própria linha, e só administrador vê
    /// a de todo mundo. A proteção mora nas linhas mostradas, não em existir
    /// ou não a tela (ver <see cref="SalarioViewModel"/>).
    /// </summary>
    public SalarioViewModel Salario { get; }

    public bool PodeVerCustoFixo => _sessao?.EhAdministrador ?? false;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AbaTiposSelecionada))]
    public partial bool AbaCustoFixoSelecionada { get; set; }

    public bool AbaTiposSelecionada => !AbaCustoFixoSelecionada;

    public FinanceiroViewModel(Repositorio repo, Sessao? sessao = null, Action? aoCatalogoDePrecosMudar = null)
    {
        _sessao = sessao;
        TiposDeProjeto = new TiposDeProjetoViewModel(repo, aoCatalogoDePrecosMudar, sessao);
        Salario = new SalarioViewModel(repo, sessao);

        // A calculadora só é construída (e só lê o banco) para quem pode vê-la.
        // Sem sessão de administrador, os quatro passos nem chegam a existir
        // em memória — nada a esconder na tela se não houver o que esconder.
        CustoFixo = PodeVerCustoFixo ? new CustoFixoViewModel(repo) : null;

        AbaCustoFixoSelecionada = PodeVerCustoFixo;
    }

    [RelayCommand]
    private void AbrirAba(string qual)
    {
        if (qual == "custofixo" && !PodeVerCustoFixo) return;

        AbaCustoFixoSelecionada = qual == "custofixo";
    }
}
