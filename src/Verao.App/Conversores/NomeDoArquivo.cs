using System.Globalization;
using System.IO;
using Avalonia.Data.Converters;

namespace Verao.App.Conversores;

/// <summary>
/// Mostra só o nome do arquivo de um caminho completo, pros campos de
/// imagem/arquivo do Briefing não precisarem exibir "C:\Usuários\...\foto.jpg"
/// inteiro ao lado do botão de procurar. Caminho vazio vira um aviso, não
/// texto em branco.
/// </summary>
public sealed class NomeDoArquivo : IValueConverter
{
    public static readonly NomeDoArquivo Instancia = new();

    public object Convert(object? valor, Type destino, object? parametro, CultureInfo cultura)
    {
        if (valor is not string caminho || string.IsNullOrWhiteSpace(caminho))
            return "nenhuma imagem escolhida";

        try
        {
            return Path.GetFileName(caminho);
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("NomeDoArquivo", ex_);
            return caminho;
        }
    }

    public object ConvertBack(object? valor, Type destino, object? parametro, CultureInfo cultura) =>
        throw new NotSupportedException();
}
