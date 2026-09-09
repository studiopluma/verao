using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Verao.App.ViewModels;

namespace Verao.App.Views;

/// <summary>
/// O gráfico de Gantt e os gestos sobre ele. Não sabe se as barras são tarefas
/// de um projeto ou a simulação de um template: quem decide o que cada gesto
/// grava é o <see cref="GanttViewModel"/> que estiver no contexto.
/// </summary>
public partial class Gantt : UserControl
{
    /// <summary>Dia sobre o qual o menu de contexto foi aberto.</summary>
    private DiaViewModel? _diaDoMenu;

    /// <summary>Barra sobre a qual o menu de contexto foi aberto.</summary>
    private BarraViewModel? _barraDoMenu;

    /// <summary>Barra sendo manipulada e a última data já aplicada na tela.</summary>
    private BarraViewModel? _emArrasto;
    private DateOnly _ultimaData;

    /// <summary>Distância entre o ponteiro e o começo da barra, ao pegar.</summary>
    private double _agarreX;

    private enum Modo { Nenhum, Fim, Inicio, Corpo }
    private Modo _modo = Modo.Nenhum;

    /// <summary>Só vira arrasto depois de andar um pouco, para não matar o clique.</summary>
    private const double LimiarArrasto = 4;
    private Point _pontoInicial;
    private bool _passouDoLimiar;

    public Gantt() => InitializeComponent();

    private GanttViewModel? Modelo => DataContext as GanttViewModel;

    /// <summary>A largura livre define quantos pixels cabe cada dia.</summary>
    private void Rolagem_SizeChanged(object? sender, SizeChangedEventArgs e) =>
        Modelo?.DefinirLarguraDisponivel(e.NewSize.Width - 40);

    // ------------------------------------------------------- dias sem trabalho

    private void Dia_ContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is Border { DataContext: DiaViewModel dia })
            _diaDoMenu = dia;
    }

    /// <summary>
    /// No template o dia não vira folga: a folga é do escritório inteiro. O menu
    /// é barrado aqui, e não escondido item a item, porque um menu vazio abrindo
    /// é pior que menu nenhum.
    /// </summary>
    private void MenuDia_Opening(object? sender, CancelEventArgs e)
    {
        if (Modelo?.PodeMarcarDiaSemTrabalho != true)
            e.Cancel = true;
    }

    private void AlternarDia_Click(object? sender, RoutedEventArgs e)
    {
        if (_diaDoMenu is { } dia)
            Modelo?.AlternarDiaSemTrabalho(dia);
    }

    // ------------------------------------------------------- menu da barra

    private void Barra_ContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is Border { DataContext: BarraViewModel barra })
            _barraDoMenu = barra;
    }

    private void MenuEditar_Click(object? sender, RoutedEventArgs e)
    {
        if (_barraDoMenu is { } barra)
            Modelo?.AbrirTarefa(barra.Id);
    }

    private void MenuExcluir_Click(object? sender, RoutedEventArgs e)
    {
        if (_barraDoMenu is { } barra)
            Modelo?.ExcluirTarefa(barra.Id);
    }

    // ------------------------------------------------------- esticar pelo fim

    private void Pega_PointerPressed(object? sender, PointerPressedEventArgs e) =>
        Comecar(sender, e, Modo.Fim);

    private void Pega_PointerMoved(object? sender, PointerEventArgs e) => Mover(e);

    private void Pega_PointerReleased(object? sender, PointerReleasedEventArgs e) => Soltar(e);

    // ----------------------------------------------------- esticar pelo começo

    private void PegaInicio_PointerPressed(object? sender, PointerPressedEventArgs e) =>
        Comecar(sender, e, Modo.Inicio);

    private void PegaInicio_PointerMoved(object? sender, PointerEventArgs e) => Mover(e);

    private void PegaInicio_PointerReleased(object? sender, PointerReleasedEventArgs e) => Soltar(e);

    // ------------------------------------------------------- mover a barra

    private void Barra_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (sender is not Border { DataContext: BarraViewModel barra })
            return;

        _agarreX = e.GetPosition(Grade).X - barra.X;
        Comecar(sender, e, Modo.Corpo);
    }

    private void Barra_PointerMoved(object? sender, PointerEventArgs e) => Mover(e);

    private void Barra_PointerReleased(object? sender, PointerReleasedEventArgs e) => Soltar(e);

    // ------------------------------------------------------------ o mecanismo

    private void Comecar(object? sender, PointerPressedEventArgs e, Modo modo)
    {
        if (sender is not Border { DataContext: BarraViewModel barra } alvo)
            return;

        _emArrasto = barra;
        _modo = modo;
        _pontoInicial = e.GetPosition(this);
        _passouDoLimiar = false;
        _ultimaData = modo == Modo.Inicio ? barra.Inicio : barra.Fim;

        e.Pointer.Capture(alvo);
        e.Handled = true;
    }

    /// <summary>
    /// Durante o arrasto nada é gravado: só a tela se mexe. Recarregar a cada
    /// movimento destruiria o elemento sendo arrastado e o arrasto morreria.
    /// </summary>
    private void Mover(PointerEventArgs e)
    {
        if (_emArrasto is null || Modelo is null || _modo == Modo.Nenhum)
            return;

        var ponto = e.GetPosition(this);

        if (!_passouDoLimiar)
        {
            var andou = Math.Abs(ponto.X - _pontoInicial.X) + Math.Abs(ponto.Y - _pontoInicial.Y);
            if (andou < LimiarArrasto)
                return;

            _passouDoLimiar = true;
            _emArrasto.Arrastando = true;
        }

        var x = e.GetPosition(Grade).X;

        switch (_modo)
        {
            case Modo.Fim:
            {
                var data = Modelo.DataEm(x);
                if (data < _emArrasto.Inicio) data = _emArrasto.Inicio;
                if (data == _ultimaData) return;

                _ultimaData = data;
                _emArrasto.Largura = (data.DayNumber - _emArrasto.Inicio.DayNumber + 1) * Modelo.LarguraDia;
                break;
            }

            case Modo.Inicio:
            {
                var data = Modelo.DataEm(x);
                if (data > _emArrasto.Fim) data = _emArrasto.Fim;
                if (data == _ultimaData) return;

                _ultimaData = data;
                var deslocamento = (data.DayNumber - _emArrasto.Inicio.DayNumber) * Modelo.LarguraDia;
                _emArrasto.DeslocamentoFantasma = deslocamento;
                _emArrasto.LarguraFantasma = _emArrasto.Largura - deslocamento;
                break;
            }

            case Modo.Corpo:
            {
                var data = Modelo.DataEm(x - _agarreX);
                if (data == _ultimaData) return;

                _ultimaData = data;
                _emArrasto.DeslocamentoFantasma =
                    (data.DayNumber - _emArrasto.Inicio.DayNumber) * Modelo.LarguraDia;
                _emArrasto.LarguraFantasma = _emArrasto.Largura;
                break;
            }
        }

        e.Handled = true;
    }

    private void Soltar(PointerEventArgs e)
    {
        var barra = _emArrasto;
        var modo = _modo;
        var data = _ultimaData;
        var arrastou = _passouDoLimiar;

        _emArrasto = null;
        _modo = Modo.Nenhum;
        _passouDoLimiar = false;
        e.Pointer.Capture(null);

        if (barra is null || Modelo is null)
            return;

        barra.Arrastando = false;
        barra.DeslocamentoFantasma = 0;
        barra.LarguraFantasma = 0;

        if (!arrastou)
            return;

        switch (modo)
        {
            case Modo.Fim when data != barra.Fim:
                Modelo.RedimensionarAte(barra.Id, data);
                break;

            case Modo.Inicio when data != barra.Inicio:
                Modelo.MoverInicioPara(barra.Id, data);
                break;

            case Modo.Corpo when data != barra.Inicio:
                Modelo.MoverPara(barra.Id, data);
                break;
        }
    }
}
