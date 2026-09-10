using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Verao.App.ViewModels;

namespace Verao.App.Views;

public partial class TempoView : UserControl
{
    public TempoView() => InitializeComponent();

    private TempoViewModel? Modelo => DataContext as TempoViewModel;

    private Window? Janela => TopLevel.GetTopLevel(this) as Window;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Modelo?.FormularioAberto == true)
        {
            Modelo.CancelarCommand.Execute(null);
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    /// <summary>A escolha de antes de mexer no campo, para poder voltar a ela.</summary>
    private OpcaoTempo? _tarefaAntes;

    /// <summary>
    /// Clicou no campo: a lista inteira abre, como numa caixa de escolha comum,
    /// e o que for digitado a partir dali filtra. Uma coisa só faz as duas —
    /// quem sabe o nome digita, quem não sabe olha.
    /// </summary>
    private void Tarefa_GotFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not AutoCompleteBox caixa || Modelo is null)
            return;

        _tarefaAntes = Modelo.TarefaEscolhida;
        Modelo.TextoTarefa = "";          // texto vazio é o filtro que deixa tudo passar
        caixa.IsDropDownOpen = true;
    }

    /// <summary>
    /// Texto solto não vira tarefa. Ao sair do campo, ele volta a mostrar a
    /// escolha que vale — a nova, se houve, ou a de antes, se o campo só foi
    /// aberto e fechado.
    /// </summary>
    private void Tarefa_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (Modelo is null)
            return;

        Modelo.TarefaEscolhida ??= _tarefaAntes;
        Modelo.ConfirmarTextoTarefa();
    }

    /// <summary>
    /// Hora apagada não volta, e ninguém confere um total que encolheu sozinho.
    /// Por isso a pergunta antes.
    /// </summary>
    private async void Excluir_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: RegistroTempoViewModel linha }
            || Modelo is null || Janela is null)
            return;

        var confirmou = await AvisoDialog.Perguntar(Janela,
            "Excluir este lançamento?",
            $"{linha.DuracaoTexto} em “{linha.Tarefa}”, {linha.DiaTexto}. Esta ação não pode ser desfeita.",
            "Excluir");

        if (confirmou)
            Modelo.Excluir(linha.Id);
    }
}
