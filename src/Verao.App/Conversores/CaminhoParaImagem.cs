using System.Globalization;
using System.IO;
using System.Net.Http;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;

namespace Verao.App.Conversores;

/// <summary>
/// Carrega a miniatura de uma opção "múltipla escolha com imagem" pra prévia
/// — aceita tanto um caminho local antigo (opção criada antes do envio pro
/// Supabase Storage) quanto a URL pública de verdade que
/// <see cref="Verao.App.ViewModels.OpcaoBlocoViewModel.EnviarImagemAsync"/>
/// grava hoje em <c>Imagem</c>. Caminho vazio, arquivo apagado/movido, URL
/// fora do ar, ou algo que não é imagem: sem miniatura, sem derrubar a tela.
///
/// Guarda um cache em memória por valor de <c>Imagem</c> — sem isso, toda
/// vez que o WPF/Avalonia re-avalia o binding (o que acontece com uma certa
/// frequência numa lista) a miniatura remota seria baixada de novo.
/// </summary>
public sealed class CaminhoParaImagem : IValueConverter
{
    public static readonly CaminhoParaImagem Instancia = new();

    private static readonly HttpClient Http = new();
    private static readonly Dictionary<string, Bitmap?> Cache = [];

    public object? Convert(object? valor, Type destino, object? parametro, CultureInfo cultura)
    {
        if (valor is not string caminho || string.IsNullOrWhiteSpace(caminho))
            return null;

        if (Cache.TryGetValue(caminho, out var emCache))
            return emCache;

        var bitmap = CarregarBitmap(caminho);
        Cache[caminho] = bitmap;
        return bitmap;
    }

    /// <summary>Esquece a miniatura em cache de um caminho/URL — precisa ser
    /// chamado depois de reenviar uma imagem pro mesmo lugar (o Storage usa
    /// "x-upsert", então a URL não muda quando a opção troca de imagem), ou
    /// a prévia continuaria mostrando a versão antiga pelo resto da sessão
    /// do aplicativo.</summary>
    public static void Invalidar(string? caminho)
    {
        if (!string.IsNullOrWhiteSpace(caminho))
            Cache.Remove(caminho);
    }

    private static Bitmap? CarregarBitmap(string caminho)
    {
        try
        {
            if (caminho.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || caminho.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                // Síncrono de propósito: IValueConverter não tem uma
                // variante assíncrona, e o arquivo é pequeno (limite de
                // 5 MB imposto no envio) — custo parecido com o que já
                // existia lendo do disco antes de existir o Storage.
                var bytes = Http.GetByteArrayAsync(caminho).GetAwaiter().GetResult();
                using var fluxo = new MemoryStream(bytes);
                return new Bitmap(fluxo);
            }

            return File.Exists(caminho) ? new Bitmap(caminho) : null;
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("CaminhoParaImagem", ex_);
            return null;
        }
    }

    public object ConvertBack(object? valor, Type destino, object? parametro, CultureInfo cultura) =>
        throw new NotSupportedException();
}
