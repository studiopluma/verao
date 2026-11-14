using System.Text.Json;
using Avalonia.Media;
using Avalonia.Platform;

namespace Verao.App.Tema;

/// <summary>
/// As silhuetas da andorinha, lidas uma vez de <c>Assets/andorinhas.json</c>.
///
/// Nenhum ponto foi desenhado à mão: o arquivo saiu de uma malha 3D de
/// <i>Hirundo rustica</i> projetada em catorze atitudes de voo × dez fases da
/// batida de asa, rasterizada e contornada. É por isso que as pontas da asa e
/// as duas serpentinas da cauda estão onde a geometria as colocou, e é por
/// isso que a ave continua parecendo andorinha com trinta pixels de altura.
///
/// Os quadros de voo apontam para a ESQUERDA. Quem viaja para a direita é
/// espelhado na hora de desenhar.
/// </summary>
internal static class Andorinhas
{
    public const int Atitudes = 14;
    public const int Batidas = 10;

    private static Geometry[,]? _voo;
    private static Geometry? _retrato;

    public static Geometry[,] Voo => _voo ??= Carregar();
    public static Geometry Retrato => _retrato ?? Voo[0, 0];

    private static Geometry[,] Carregar()
    {
        var g = new Geometry[Atitudes, Batidas];
        try
        {
            using var fluxo = AssetLoader.Open(new Uri("avares://Verao/Assets/andorinhas.json"));
            using var doc = JsonDocument.Parse(fluxo);
            var raiz = doc.RootElement;

            _retrato = Geometry.Parse(raiz.GetProperty("retrato").GetProperty("d").GetString()!);

            var quadros = raiz.GetProperty("voo").GetProperty("quadros");
            for (var a = 0; a < Atitudes; a++)
            {
                var linha = quadros[a];
                for (var b = 0; b < Batidas; b++)
                    g[a, b] = Geometry.Parse(linha[b].GetString()!);
            }
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("Andorinhas", ex_);
            // Sem as silhuetas o céu continua: fica sem revoada, não sem app.
            var vazio = new PathGeometry();
            for (var a = 0; a < Atitudes; a++)
                for (var b = 0; b < Batidas; b++)
                    g[a, b] ??= vazio;
        }
        return g;
    }
}
