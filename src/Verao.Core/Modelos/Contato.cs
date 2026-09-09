namespace Verao.Core.Modelos;

public sealed class Contato
{
    public Guid Id { get; set; }

    public string Nome { get; set; } = "";
    public TipoPessoa Tipo { get; set; } = TipoPessoa.Fisica;
    public PapelContato Papel { get; set; } = PapelContato.Cliente;

    /// <summary>CPF ou CNPJ, guardado só com dígitos.</summary>
    public string Documento { get; set; } = "";

    public string Email { get; set; } = "";
    public string Telefone { get; set; } = "";

    public string Cep { get; set; } = "";
    public string Logradouro { get; set; } = "";
    public string Numero { get; set; } = "";
    public string Complemento { get; set; } = "";
    public string Bairro { get; set; } = "";
    public string Cidade { get; set; } = "";
    public string Uf { get; set; } = "";

    public string Observacoes { get; set; } = "";

    public DateTime CriadoEm { get; set; } = DateTime.Now;
}
