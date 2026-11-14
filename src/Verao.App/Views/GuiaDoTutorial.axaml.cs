using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Verao.App.Tutoriais;
using Verao.App.ViewModels;

namespace Verao.App.Views;

/// <summary>
/// Posiciona o guia do tutorial: escurece a área, abre a janela de luz em volta do controle do passo e
/// põe o balão do lado que tiver espaço (embaixo, senão em cima, senão no meio). Se o controle não estiver
/// à vista, o passo vira só texto, no meio da tela.
///
/// O controle é procurado dentro do CONTEÚDO da tela (o irmão que vem antes deste painel), nunca no menu.
/// </summary>
public partial class GuiaDoTutorial : UserControl
{
    private const double Folga = 6;     // quanto a luz passa do controle
    private const double Distancia = 12; // entre o controle e o balão
    private const double Margem = 14;    // do balão até a borda da área

    private MainViewModel? _modelo;

    public GuiaDoTutorial()
    {
        InitializeComponent();

        DataContextChanged += (_, _) => Ligar();
        SizeChanged += (_, _) => Reposicionar();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && IsVisible) Agendar();
    }

    private void Ligar()
    {
        if (_modelo is not null) _modelo.PropertyChanged -= AoMudar;
        _modelo = DataContext as MainViewModel;
        if (_modelo is not null) _modelo.PropertyChanged += AoMudar;
    }

    private void AoMudar(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.PassoIndice) or nameof(MainViewModel.PassoAlvo)
            or nameof(MainViewModel.TutorialAberto) or nameof(MainViewModel.TutorialDaTela))
            Agendar();
    }

    /// <summary>
    /// Espera o desenho acontecer para medir (o controle do passo pode ter acabado de aparecer) e repete
    /// uma vez mais logo depois: a lista pode rolar até o controle e uma tela pode terminar de montar.
    /// </summary>
    private void Agendar()
    {
        Dispatcher.UIThread.Post(Reposicionar, DispatcherPriority.Loaded);
        DispatcherTimer.RunOnce(Reposicionar, TimeSpan.FromMilliseconds(180));
    }

    /// <summary>O conteúdo da tela que está aberta: o primeiro filho do painel onde este guia está.</summary>
    private Visual? AreaDaTela() =>
        this.GetVisualParent() is Panel painel ? painel.Children.FirstOrDefault(c => !ReferenceEquals(c, this)) : null;

    public void Reposicionar()
    {
        if (!IsVisible || Bounds.Width <= 0 || Bounds.Height <= 0) return;

        var area = AreaDaTela();
        var alvo = _modelo is { PassoAlvo.Length: > 0 } m && area is not null ? GuiaDeAlvos.Achar(area, m.PassoAlvo) : null;
        alvo?.BringIntoView();

        Rect? buraco = null;
        if (alvo is not null && alvo.TranslatePoint(new Point(0, 0), this) is { } origem)
            buraco = new Rect(origem, alvo.Bounds.Size).Inflate(Folga);

        var total = new Rect(0, 0, Bounds.Width, Bounds.Height);
        var cheio = new RectangleGeometry(total);
        Escuro.Data = buraco is { } b
            ? new CombinedGeometry(GeometryCombineMode.Exclude, cheio, new RectangleGeometry(b, 10, 10))
            : cheio;

        Destaque.IsVisible = buraco is not null;
        if (buraco is { } luz)
        {
            Destaque.Margin = new Thickness(luz.X, luz.Y, 0, 0);
            Destaque.Width = luz.Width;
            Destaque.Height = luz.Height;
        }

        // O balão: mede o tamanho que ele pede e escolhe onde cabe.
        Balao.Measure(new Size(Math.Max(0, Bounds.Width - 2 * Margem), Math.Max(0, Bounds.Height - 2 * Margem)));
        var tamanho = Balao.DesiredSize;

        double x, y;
        if (buraco is { } r)
        {
            x = Math.Clamp(r.X, Margem, Math.Max(Margem, Bounds.Width - tamanho.Width - Margem));

            var embaixo = r.Bottom + Distancia;
            var emCima = r.Y - Distancia - tamanho.Height;
            if (embaixo + tamanho.Height <= Bounds.Height - Margem) y = embaixo;
            else if (emCima >= Margem) y = emCima;
            else
            {
                // Sem espaço em cima nem embaixo (controle grande): ao lado, ou no meio como último recurso.
                var direita = r.Right + Distancia;
                var esquerda = r.X - Distancia - tamanho.Width;
                if (direita + tamanho.Width <= Bounds.Width - Margem) { x = direita; y = Math.Clamp(r.Y, Margem, Math.Max(Margem, Bounds.Height - tamanho.Height - Margem)); }
                else if (esquerda >= Margem) { x = esquerda; y = Math.Clamp(r.Y, Margem, Math.Max(Margem, Bounds.Height - tamanho.Height - Margem)); }
                else { x = (Bounds.Width - tamanho.Width) / 2; y = (Bounds.Height - tamanho.Height) / 2; }
            }
        }
        else
        {
            x = (Bounds.Width - tamanho.Width) / 2;
            y = (Bounds.Height - tamanho.Height) / 2;
        }

        Balao.Margin = new Thickness(Math.Max(0, x), Math.Max(0, y), 0, 0);
    }
}
