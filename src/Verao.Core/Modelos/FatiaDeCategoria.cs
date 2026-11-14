namespace Verao.Core.Modelos;

/// <summary>
/// Quanto de um recorte de saídas coube a uma categoria. <see cref="Cor"/> é a
/// posição na paleta (1 a 8); zero é "sem categoria", que não tem cor própria
/// na paleta de categorias e usa um cinza neutro.
/// </summary>
public readonly record struct FatiaDeCategoria(string Nome, int Cor, double Valor, double Percentual);

public static class SaidasPorCategoria
{
    public const string NomeSemCategoria = "Sem categoria";

    /// <summary>
    /// Soma as saídas por categoria, da maior para a menor — é a ordem em que
    /// a pizza e a legenda se leem. Saída sem categoria, ou de uma categoria
    /// que já não existe, cai em "Sem categoria".
    /// </summary>
    public static List<FatiaDeCategoria> Somar(
        IEnumerable<(Guid? CategoriaId, double Valor)> saidas,
        IReadOnlyDictionary<Guid, CategoriaLancamento> categorias)
    {
        var porCategoria = new Dictionary<Guid, double>();
        var semCategoria = 0.0;

        foreach (var (id, valor) in saidas)
        {
            if (valor <= 0) continue;

            if (id is { } g && categorias.ContainsKey(g))
                porCategoria[g] = porCategoria.GetValueOrDefault(g) + valor;
            else
                semCategoria += valor;
        }

        var total = porCategoria.Values.Sum() + semCategoria;
        if (total <= 0) return [];

        var fatias = porCategoria
            .Select(p => new FatiaDeCategoria(categorias[p.Key].Nome, categorias[p.Key].Cor, p.Value, p.Value / total))
            .ToList();

        if (semCategoria > 0)
            fatias.Add(new FatiaDeCategoria(NomeSemCategoria, 0, semCategoria, semCategoria / total));

        return [.. fatias.OrderByDescending(f => f.Valor)];
    }
}
