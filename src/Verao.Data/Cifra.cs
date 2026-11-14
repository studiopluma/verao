using Microsoft.Data.Sqlite;

namespace Verao.Data;

/// <summary>
/// A cifra do arquivo do banco, e a conversão do que já existe aberto.
/// </summary>
internal static class Cifra
{
    public static string TextoDeConexao(string caminho, string? chave) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = caminho,
            Mode = SqliteOpenMode.ReadWriteCreate,
            // O construtor escapa o valor. Montar o texto na mão abriria a
            // porta para o mesmo tipo de injeção que existe em SQL.
            Password = chave ?? ""
        }.ToString();

    /// <summary>
    /// Converte um espelho aberto em cifrado, uma vez, preservando o conteúdo.
    ///
    /// **Por que não apagar e baixar de novo.** O espelho parece ser só cópia
    /// do servidor, mas não é: ele carrega a fila do que ainda não subiu. Quem
    /// trabalhou sem internet e fechou o aplicativo tem alterações que existem
    /// só ali. Apagar seria perder o trabalho dessa pessoa — em silêncio, e
    /// justamente na atualização que promete cuidar melhor dos dados.
    ///
    /// **Como funciona.** O SQLCipher não converte um arquivo aberto no lugar:
    /// `PRAGMA rekey` só troca chave de banco já cifrado. O caminho é abrir o
    /// arquivo aberto, anexar um banco novo já com chave, e mandar o próprio
    /// SQLCipher copiar tudo com `sqlcipher_export`. Depois o novo toma o
    /// lugar do antigo.
    ///
    /// **A troca é feita para trás.** O original vira `.aberto.bak` antes de
    /// o cifrado assumir o nome. Se a energia cair no meio, existe um arquivo
    /// íntegro dos dois lados — nunca um vazio no lugar certo.
    /// </summary>
    public static void ConverterSePreciso(string caminho, string chave)
    {
        if (!File.Exists(caminho) || EstaCifrado(caminho)) return;

        var novo = caminho + ".cifrado.tmp";
        var velho = caminho + ".aberto.bak";

        try
        {
            File.Delete(novo);

            using (var con = new SqliteConnection(TextoDeConexao(caminho, null)))
            {
                con.Open();

                using var cmd = con.CreateCommand();
                cmd.CommandText = "SELECT quote($caminho), quote($chave);";
                cmd.Parameters.AddWithValue("$caminho", novo);
                cmd.Parameters.AddWithValue("$chave", chave);

                string cam, cha;
                using (var r = cmd.ExecuteReader())
                {
                    r.Read();
                    cam = r.GetString(0);
                    cha = r.GetString(1);
                }

                cmd.Parameters.Clear();
                cmd.CommandText = $"ATTACH DATABASE {cam} AS cifrado KEY {cha};";
                cmd.ExecuteNonQuery();

                cmd.CommandText = "SELECT sqlcipher_export('cifrado');";
                cmd.ExecuteNonQuery();

                cmd.CommandText = "DETACH DATABASE cifrado;";
                cmd.ExecuteNonQuery();
            }

            // Sem isto o arquivo segue preso e o File.Move falha no Windows.
            SqliteConnection.ClearAllPools();

            File.Delete(velho);
            File.Move(caminho, velho);
            File.Move(novo, caminho);
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("Cifra", ex_);
            // Deu errado: o arquivo original continua onde estava e o
            // aplicativo abre como abria antes. Melhor seguir sem cifra do que
            // não abrir — a próxima execução tenta de novo.
            try { File.Delete(novo); } catch { /* segue */ }
        }
    }

    /// <summary>
    /// Todo SQLite aberto começa com "SQLite format 3". Num arquivo cifrado
    /// esses bytes também estão embaralhados, então a ausência da assinatura
    /// é o que distingue os dois — é assim que o próprio SQLCipher recomenda
    /// reconhecer.
    /// </summary>
    private static bool EstaCifrado(string caminho)
    {
        try
        {
            using var f = File.OpenRead(caminho);
            var cabecalho = new byte[16];

            if (f.Read(cabecalho, 0, 16) < 16) return false;

            return !"SQLite format 3\0"u8.SequenceEqual(cabecalho);
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("Cifra", ex_);
            return true;   // não deu para ler: não mexe
        }
    }
}
