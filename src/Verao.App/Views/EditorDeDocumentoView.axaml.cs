using System.ComponentModel;
using Avalonia.Controls;
using Verao.App.Editor;
using Verao.App.ViewModels;

namespace Verao.App.Views;

/// <summary>
/// A janela do editor de documentos. O navegador embutido (<see cref="NativeWebView"/>) só é criado quando a
/// pessoa abre o primeiro documento: quem nunca usa o editor não paga o custo de subir o WebView2.
/// </summary>
public partial class EditorDeDocumentoView : UserControl
{
    /// <summary>As prévias (sem tela de verdade) desligam isto: o navegador nativo não existe nelas.</summary>
    public static bool CriarJanelaDoEditor { get; set; } = true;

    // O servidor local do editor é UM por execução do aplicativo (a página é a mesma para todas as janelas).
    private static ServidorDoEditor? _servidor;
    private static readonly object Trava = new();

    private NativeWebView? _web;

    public EditorDeDocumentoView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Ligar();
        DetachedFromVisualTree += (_, _) => Soltar();
        AttachedToVisualTree += (_, _) => GarantirEditor();
    }

    private EdicaoDeDocumentoViewModel? Modelo => DataContext as EdicaoDeDocumentoViewModel;

    private void Ligar()
    {
        if (Modelo is not { } m) return;
        m.PropertyChanged -= AoMudar;
        m.PropertyChanged += AoMudar;
        GarantirEditor();
    }

    private void AoMudar(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EdicaoDeDocumentoViewModel.Aberta)) GarantirEditor();
    }

    /// <summary>
    /// Cria o navegador embutido e a ponte quando há documento aberto e ainda não há navegador. Se a tela foi
    /// refeita (a pessoa trocou de seção do menu e voltou), é aqui que nasce o navegador novo, e o modelo
    /// devolve o rascunho do que estava sendo editado.
    /// </summary>
    private void GarantirEditor()
    {
        if (Modelo is not { Aberta: true } m || _web is not null || !CriarJanelaDoEditor) return;

        if (!Webview2.Instalado())
        {
            m.FalhaDoEditor = Webview2.Orientacao;
            return;
        }

        try
        {
            lock (Trava)
                _servidor ??= new ServidorDoEditor(ServidorDoEditor.LerDosRecursos);

            _web = new NativeWebView();
            LugarDoEditor.Children.Insert(0, _web);

            var ponte = new PonteDoEditor(_web);
            ponte.Iniciar(_servidor.Endereco);
            m.Ponte = ponte;   // ao receber a ponte, o modelo abre o documento (ou o rascunho)
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("EditorDeDocumentoView", ex_);
            m.FalhaDoEditor = "Não consegui abrir o editor: " + ex_.Message;
            Soltar();
        }
    }

    /// <summary>A tela saiu da árvore (outra seção do menu): solta o navegador; o rascunho já está no modelo.</summary>
    private void Soltar()
    {
        if (Modelo is { } m) m.Ponte = null;

        if (_web is { } web)
        {
            LugarDoEditor.Children.Remove(web);
            _web = null;
        }
    }
}
