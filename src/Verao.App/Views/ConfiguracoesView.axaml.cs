using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Verao.App.ViewModels;

namespace Verao.App.Views;

public partial class ConfiguracoesView : UserControl
{
    public ConfiguracoesView()
    {
        InitializeComponent();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private ConfiguracoesViewModel? Vm => DataContext as ConfiguracoesViewModel;

    /// <summary>Relê ao aparecer: os dados podem ter mudado por outra máquina.</summary>
    protected override async void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (Vm is not null) await Vm.CarregarAsync();
    }

    private async void Salvar_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm is not null) await Vm.SalvarAsync();
    }

    private void Sair_Click(object? sender, RoutedEventArgs e) => Vm?.Sair();
}
