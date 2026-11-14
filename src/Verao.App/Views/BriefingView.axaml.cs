using System;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Verao.App.ViewModels;
using Verao.Data.Servidor;

namespace Verao.App.Views;

public partial class BriefingView : UserControl
{
    public BriefingView() => InitializeComponent();

    // ------------------------------------------------------------ cabeçalho e tema do formulário

    private void FormTitulo_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is FormularioPrecificacaoViewModel f)
            f.ConfirmarTitulo();
    }

    private void FormDescricao_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is FormularioPrecificacaoViewModel f)
            f.ConfirmarDescricao();
    }

    private void Subdominio_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is FormularioPrecificacaoViewModel f)
            f.ConfirmarSubdominio();
    }

    private void DominioProprio_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is FormularioPrecificacaoViewModel f)
            f.ConfirmarDominioProprio();
    }

    private void CampoFormulario_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;

        if ((sender as Control)?.DataContext is FormularioPrecificacaoViewModel f)
        {
            f.ConfirmarTitulo();
            f.ConfirmarDescricao();
            f.ConfirmarSubdominio();
            f.ConfirmarDominioProprio();
        }

        Focus();
        e.Handled = true;
    }

    // ------------------------------------------------------------ blocos do formulário

    private void BlocoRotulo_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is BlocoFormularioViewModel bloco)
            bloco.ConfirmarRotulo();
    }

    private void Bloco_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;

        if ((sender as Control)?.DataContext is BlocoFormularioViewModel bloco)
            bloco.ConfirmarRotulo();

        Focus();
        e.Handled = true;
    }

    // ------------------------------------------------------------ opções de um bloco

    private void OpcaoRotulo_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is OpcaoBlocoViewModel opcao)
            opcao.ConfirmarRotulo();
    }

    private void OpcaoMultiplicador_LostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is OpcaoBlocoViewModel opcao)
            opcao.ConfirmarMultiplicador();
    }

    private void Opcao_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;

        if ((sender as Control)?.DataContext is OpcaoBlocoViewModel opcao)
        {
            opcao.ConfirmarRotulo();
            opcao.ConfirmarMultiplicador();
        }

        Focus();
        e.Handled = true;
    }

    /// <summary>Escolhe a imagem de uma opção "múltipla escolha com imagem"
    /// direto do computador e envia pro Supabase Storage (ver
    /// <see cref="OpcaoBlocoViewModel.EnviarImagemAsync"/>) — é preciso um
    /// endereço alcançável pela internet, porque quem exibe essa imagem
    /// depois é o navegador de um cliente final em outro computador, não
    /// este aqui. Se a imagem não for quadrada, abre o recortador antes de
    /// enviar. Recusa arquivos maiores que <see cref="OpcaoBlocoViewModel.TamanhoMaximoImagemBytes"/>
    /// já aqui, sem nem tentar o envio.</summary>
    private async void EscolherImagemOpcao_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not OpcaoBlocoViewModel opcao) return;

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null) return;

        var arquivos = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Escolher imagem",
            AllowMultiple = false,
            FileTypeFilter = [FilePickerFileTypes.ImageAll]
        });

        var arquivo = arquivos.FirstOrDefault();
        if (arquivo?.TryGetLocalPath() is not { } caminho) return;

        if (topLevel is Window janela)
        {
            var recortada = await RecortarImagemWindow.Recortar(janela, caminho);
            if (recortada is not null)
                caminho = recortada;
        }

        var tamanho = new FileInfo(caminho).Length;
        if (tamanho > OpcaoBlocoViewModel.TamanhoMaximoImagemBytes)
        {
            if (topLevel is Window donaDoAviso)
                await AvisoDialog.Informar(donaDoAviso, "Imagem muito grande",
                    "Essa imagem passa de 5 MB. Escolha uma imagem menor, ou reduza o tamanho dela antes de enviar.");
            return;
        }

        var extensao = Path.GetExtension(caminho).TrimStart('.').ToLowerInvariant();
        var tipoConteudo = extensao switch
        {
            "jpg" or "jpeg" => "image/jpeg",
            "png" => "image/png",
            "webp" => "image/webp",
            "gif" => "image/gif",
            _ => "application/octet-stream"
        };

        byte[] conteudo;
        try
        {
            conteudo = await File.ReadAllBytesAsync(caminho);
        }
        catch (IOException)
        {
            if (topLevel is Window donaDoErro)
                await AvisoDialog.Informar(donaDoErro, "Não foi possível ler a imagem",
                    "Não consegui abrir o arquivo escolhido. Tente escolher a imagem de novo.");
            return;
        }

        try
        {
            var enviou = await opcao.EnviarImagemAsync(conteudo, extensao, tipoConteudo);
            if (!enviou && topLevel is Window donaDoAviso2)
                await AvisoDialog.Informar(donaDoAviso2, "Não foi possível enviar a imagem",
                    "Não há uma sessão de servidor ativa agora, então a imagem não pôde ser enviada. Tente de novo depois de entrar no aplicativo normalmente.");
        }
        catch (ErroServidor erro)
        {
            if (topLevel is Window donaDoErro)
                await AvisoDialog.Informar(donaDoErro, "Não foi possível enviar a imagem", erro.Message);
        }
    }

    /// <summary>Upload de arquivo na prévia: escolhe um ou mais arquivos do
    /// computador de quem está testando o formulário — não grava nada, é só
    /// pra simular como o cliente final vai anexar os dele. Clicar de novo
    /// ACRESCENTA à lista em vez de substituir — é assim que se testa
    /// "vários arquivos" quando o seletor do sistema só deixa marcar um de
    /// cada vez, ou quando a pessoa lembra de mais um depois. O destino de
    /// verdade dos arquivos enviados fica pro módulo de arquivos.</summary>
    private async void EscolherArquivosPrevia_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not BlocoFormularioViewModel bloco) return;

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null) return;

        var arquivos = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Escolher arquivos",
            AllowMultiple = true
        });

        foreach (var arquivo in arquivos)
            if (arquivo.TryGetLocalPath() is { } caminho && !bloco.ArquivosPreviaSelecionados.Contains(caminho))
                bloco.ArquivosPreviaSelecionados.Add(caminho);
    }

    /// <summary>Remove um arquivo da lista simulada de upload da prévia —
    /// contraparte do "+ escolher arquivos" acima, já que agora a lista
    /// acumula em vez de ser substituída a cada clique. O bloco dono chega
    /// pelo Tag do botão (ver BriefingView.axaml — o item da lista só tem o
    /// caminho como DataContext, não o bloco).</summary>
    private void RemoverArquivoPrevia_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control botao) return;
        if (botao.DataContext is not string caminho) return;
        if (botao.Tag is not BlocoFormularioViewModel bloco) return;

        bloco.ArquivosPreviaSelecionados.Remove(caminho);
    }
}
