using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Verao.App.Views;

/// <summary>
/// Recorta uma imagem escolhida pra virar quadrada antes de entrar como opção
/// de "caixa de seleção com imagem" no Briefing. A imagem original nunca é
/// tocada — o recorte vira um arquivo novo, do lado do original, na pasta do
/// próprio computador de quem está montando o formulário. Isso mantém a regra
/// de que o app nunca guarda imagem nenhuma pra si: só lê do disco pra exibir,
/// e aqui só escreve de volta no disco da pessoa, nunca dentro do app.
/// </summary>
public partial class RecortarImagemWindow : Window
{
    private Bitmap? _origem;
    private double _escala; // pixels da imagem original por pixel exibido no palco
    private bool _arrastando;
    private Point _pontoInicial;
    private double _selecaoXInicial;
    private double _selecaoYInicial;
    private string? _caminhoOriginal;

    public RecortarImagemWindow() => InitializeComponent();

    private void Carregar(string caminho)
    {
        _caminhoOriginal = caminho;
        _origem = new Bitmap(caminho);

        const double palco = 440;
        var largura = _origem.PixelSize.Width;
        var altura = _origem.PixelSize.Height;
        var escalaExibicao = Math.Min(palco / largura, palco / altura);
        var exibidaLargura = largura * escalaExibicao;
        var exibidaAltura = altura * escalaExibicao;

        _escala = 1 / escalaExibicao; // pixels originais por pixel exibido

        ImagemFonte.Source = _origem;
        ImagemFonte.Width = exibidaLargura;
        ImagemFonte.Height = exibidaAltura;
        Canvas.SetLeft(ImagemFonte, 0);
        Canvas.SetTop(ImagemFonte, 0);
        Palco.Width = exibidaLargura;
        Palco.Height = exibidaAltura;

        var ladoExibido = Math.Min(exibidaLargura, exibidaAltura);
        SliderTamanho.Maximum = ladoExibido;
        SliderTamanho.Value = ladoExibido;

        PosicionarSelecao(ladoExibido, (exibidaLargura - ladoExibido) / 2, (exibidaAltura - ladoExibido) / 2);
    }

    private void PosicionarSelecao(double tamanho, double x, double y)
    {
        Selecao.Width = tamanho;
        Selecao.Height = tamanho;
        Canvas.SetLeft(Selecao, x);
        Canvas.SetTop(Selecao, y);
    }

    private void SliderTamanho_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_origem is null) return;

        var tamanho = e.NewValue;
        var x = Math.Clamp(Canvas.GetLeft(Selecao), 0, Math.Max(0, Palco.Width - tamanho));
        var y = Math.Clamp(Canvas.GetTop(Selecao), 0, Math.Max(0, Palco.Height - tamanho));
        PosicionarSelecao(tamanho, x, y);
    }

    private void Selecao_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _arrastando = true;
        _pontoInicial = e.GetPosition(Palco);
        _selecaoXInicial = Canvas.GetLeft(Selecao);
        _selecaoYInicial = Canvas.GetTop(Selecao);
        e.Pointer.Capture(Selecao);
    }

    private void Selecao_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_arrastando) return;

        var ponto = e.GetPosition(Palco);
        var dx = ponto.X - _pontoInicial.X;
        var dy = ponto.Y - _pontoInicial.Y;
        var tamanho = Selecao.Width;

        var x = Math.Clamp(_selecaoXInicial + dx, 0, Math.Max(0, Palco.Width - tamanho));
        var y = Math.Clamp(_selecaoYInicial + dy, 0, Math.Max(0, Palco.Height - tamanho));
        Canvas.SetLeft(Selecao, x);
        Canvas.SetTop(Selecao, y);
    }

    private void Selecao_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _arrastando = false;
        e.Pointer.Capture(null);
    }

    private void Cancelar_Click(object? sender, RoutedEventArgs e) => Close(null);

    private void Confirmar_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var resultado = SalvarRecorte();
            Close(resultado);
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("RecortarImagemWindow.axaml", ex_);
            Close(null);
        }
    }

    private string SalvarRecorte()
    {
        if (_origem is null || _caminhoOriginal is null) throw new InvalidOperationException();

        var tamanhoExibido = Selecao.Width;
        var xExibido = Canvas.GetLeft(Selecao);
        var yExibido = Canvas.GetTop(Selecao);

        var tamanhoOriginal = (int)Math.Round(tamanhoExibido * _escala);
        var xOriginal = (int)Math.Round(xExibido * _escala);
        var yOriginal = (int)Math.Round(yExibido * _escala);

        // Clamps de segurança contra arredondamento passando do limite da imagem.
        xOriginal = Math.Clamp(xOriginal, 0, Math.Max(0, _origem.PixelSize.Width - 1));
        yOriginal = Math.Clamp(yOriginal, 0, Math.Max(0, _origem.PixelSize.Height - 1));
        tamanhoOriginal = Math.Min(tamanhoOriginal,
            Math.Min(_origem.PixelSize.Width - xOriginal, _origem.PixelSize.Height - yOriginal));
        tamanhoOriginal = Math.Max(tamanhoOriginal, 1);

        using var recorte = new WriteableBitmap(
            new PixelSize(tamanhoOriginal, tamanhoOriginal), _origem.Dpi, _origem.Format, _origem.AlphaFormat);

        using (var buffer = recorte.Lock())
        {
            _origem.CopyPixels(
                new PixelRect(xOriginal, yOriginal, tamanhoOriginal, tamanhoOriginal),
                buffer.Address, buffer.RowBytes * tamanhoOriginal, buffer.RowBytes);
        }

        var pasta = Path.GetDirectoryName(_caminhoOriginal);
        if (string.IsNullOrEmpty(pasta)) pasta = Path.GetTempPath();

        var nomeBase = Path.GetFileNameWithoutExtension(_caminhoOriginal);
        var extensao = Path.GetExtension(_caminhoOriginal);
        if (string.IsNullOrWhiteSpace(extensao)) extensao = ".png";

        var destino = Path.Combine(pasta, $"{nomeBase}_recorte{extensao}");
        var contador = 1;
        while (File.Exists(destino))
            destino = Path.Combine(pasta, $"{nomeBase}_recorte{contador++}{extensao}");

        // O overload de Save(string) sem qualidade explícita ainda resolve pro
        // Save(string, int? quality) marcado obsoleto nesta versão do Avalonia
        // — não muda o comportamento (PNG não usa "quality"), só o aviso do
        // compilador. Suprimido aqui de propósito em vez de adivinhar a
        // assinatura nova sem poder compilar pra conferir.
#pragma warning disable CS0618
        try
        {
            recorte.Save(destino);
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("RecortarImagemWindow.axaml", ex_);
            // Pasta do original pode estar protegida contra escrita — tenta a
            // pasta temporária do usuário como saída de reserva.
            destino = Path.Combine(Path.GetTempPath(), $"{nomeBase}_recorte{Guid.NewGuid():N}{extensao}");
            recorte.Save(destino);
        }
#pragma warning restore CS0618

        return destino;
    }

    /// <summary>Abre o recortador para o arquivo indicado. Devolve o caminho do
    /// arquivo recortado, ou null se a pessoa cancelou.</summary>
    public static async Task<string?> Recortar(Window dono, string caminhoImagem)
    {
        var janela = new RecortarImagemWindow();
        janela.Carregar(caminhoImagem);
        return await janela.ShowDialog<string?>(dono);
    }
}
