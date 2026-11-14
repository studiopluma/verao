using System.Globalization;
using System.Text;
using Avalonia.Media.Imaging;
using QRCoder;

namespace Verao.App;

/// <summary>
/// Monta o BR Code (payload EMV de PIX estático) e o QR code correspondente,
/// para a tela de Salário. Sem rede: nasce e é lido pelo aplicativo de banco
/// de quem vai pagar, direto da câmera — nenhum dado sai da máquina.
///
/// O formato é o do "Manual de Padrões para Iniciação do Pix" do Banco
/// Central: uma sequência de campos "identificador + tamanho + valor" (TLV),
/// fechada por um CRC16 dos próprios caracteres. Não existe meio-termo aqui —
/// um caractere fora do padrão, ou o CRC calculado errado, faz o aplicativo
/// de banco recusar o código sem dizer por quê. Isto não foi testado num
/// leitor de verdade; confira escaneando antes de confiar num pagamento real.
/// </summary>
public static class Pix
{
    /// <summary>As quatro opções que a tela de Salário oferece — os mesmos rótulos entram no banco.</summary>
    public static readonly string[] TiposDeChave = ["CPF/CNPJ", "E-mail", "Celular", "Aleatória"];

    public static string GerarPayload(string chavePix, string tipoChave, string nomeRecebedor, string cidade, double valor)
    {
        var chave = NormalizarChave(chavePix, tipoChave);

        var nome = Sanitizar(nomeRecebedor, 25);
        if (nome.Length == 0) nome = "RECEBEDOR";

        var cidadeSanitizada = Sanitizar(cidade, 15);
        if (cidadeSanitizada.Length == 0) cidadeSanitizada = "BRASIL";

        var contaPix = Campo("00", "br.gov.bcb.pix") + Campo("01", chave);
        var dadosAdicionais = Campo("05", "***");   // "***" = sem txid específico, aceito por qualquer banco

        var semCrc =
            Campo("00", "01") +      // formato do payload
            Campo("26", contaPix) +  // informação da conta PIX (GUI + chave)
            Campo("52", "0000") +    // categoria do comerciante: não classificado
            Campo("53", "986") +     // moeda: real (ISO 4217)
            Campo("54", valor.ToString("F2", CultureInfo.InvariantCulture)) +
            Campo("58", "BR") +
            Campo("59", nome) +
            Campo("60", cidadeSanitizada) +
            Campo("62", dadosAdicionais) +
            "6304";                  // identificador + tamanho do campo do CRC, sem o valor ainda

        return semCrc + Crc16(semCrc);
    }

    /// <summary>
    /// A chave crua, do jeito que a pessoa digitou, quase nunca é a chave
    /// válida — e cada tipo tem uma regra diferente:
    ///
    /// CPF e celular têm o mesmo tanto de dígitos (11), e não dá pra
    /// adivinhar qual é qual só olhando os números — foi exatamente esse
    /// buraco que fez celular não funcionar antes de existir esta escolha
    /// explícita: sem saber que era celular, o "+55" nunca era acrescentado.
    /// </summary>
    private static string NormalizarChave(string chavePix, string tipoChave)
    {
        var t = chavePix.Trim();
        if (t.Length == 0) return t;

        return tipoChave switch
        {
            "E-mail" => t,
            "Aleatória" => t.ToLowerInvariant(),
            "Celular" => NormalizarCelular(t),
            _ => new string(t.Where(char.IsDigit).ToArray())   // CPF/CNPJ: só os dígitos
        };
    }

    /// <summary>
    /// A chave de celular no PIX é sempre "+55" + DDD + número, sem nenhuma
    /// pontuação — nunca só o número local. Aceita a pessoa ter digitado com
    /// ou sem o "+55": o que importa é devolver sempre completo.
    /// </summary>
    private static string NormalizarCelular(string texto)
    {
        var digitos = new string(texto.Where(char.IsDigit).ToArray());

        if (digitos.Length == 13 && digitos.StartsWith("55"))
            return "+" + digitos;

        return digitos.Length is 10 or 11 ? "+55" + digitos : "+" + digitos;
    }

    public static Bitmap GerarQrCode(string payload)
    {
        var gerador = new QRCodeGenerator();
        var dados = gerador.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var bytes = new PngByteQRCode(dados).GetGraphic(12);
        return new Bitmap(new MemoryStream(bytes));
    }

    private static string Campo(string id, string valor) => $"{id}{valor.Length:D2}{valor}";

    /// <summary>
    /// CRC16-CCITT (polinômio 0x1021, início 0xFFFF) — o mesmo usado em todo
    /// BR Code de PIX. Calculado sobre o payload inteiro, incluindo o
    /// identificador e o tamanho do próprio campo do CRC ("6304").
    /// </summary>
    private static string Crc16(string dado)
    {
        ushort crc = 0xFFFF;
        foreach (var caractere in dado)
        {
            crc ^= (ushort)(caractere << 8);
            for (var i = 0; i < 8; i++)
                crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1);
        }
        return crc.ToString("X4");
    }

    /// <summary>
    /// O padrão EMV só aceita ASCII maiúsculo, dígitos e espaço. Acento vira a
    /// letra sem acento em vez de sumir ou virar símbolo — "José" não pode
    /// virar "JOS" nem "JOS?".
    /// </summary>
    private static string Sanitizar(string texto, int tamanhoMaximo)
    {
        var semAcento = new string(texto.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .ToArray()).ToUpperInvariant();

        var filtrado = new string(semAcento
            .Where(c => c is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or ' ')
            .ToArray()).Trim();

        return filtrado.Length > tamanhoMaximo ? filtrado[..tamanhoMaximo] : filtrado;
    }
}
