namespace Verao.Core.Modelos;

/// <summary>
/// Quem executa o trabalho. É a tabela que o responsável da tarefa aponta,
/// separada de Contato de propósito: contato é gente de fora do escritório,
/// membro é gente de dentro.
/// </summary>
public sealed class Membro
{
    public Guid Id { get; set; }
    public string Nome { get; set; } = "";

    /// <summary>Texto livre: arquiteto, estagiário, administrativo, o que for.</summary>
    public string Cargo { get; set; } = "";

    /// <summary>Duas letras mostradas no cartão da tarefa.</summary>
    public string Iniciais { get; set; } = "";

    public string Email { get; set; } = "";
    public string Telefone { get; set; } = "";
    public string Documento { get; set; } = "";

    public string Cep { get; set; } = "";
    public string Logradouro { get; set; } = "";
    public string Numero { get; set; } = "";
    public string Complemento { get; set; } = "";
    public string Bairro { get; set; } = "";
    public string Cidade { get; set; } = "";
    public string Uf { get; set; } = "";

    public string Observacoes { get; set; } = "";

    /// <summary>Desligado some das listas de escolha, sem perder o histórico.</summary>
    public bool Ativo { get; set; } = true;

    public DateTime CriadoEm { get; set; } = DateTime.Now;

    /// <summary>
    /// Perfil do servidor, quando este integrante já entrou no escritório
    /// (criou a conta ou aceitou convite). Nulo para quem só existe como
    /// ficha, sem login — esse não tem como virar administrador.
    /// </summary>
    public Guid? UsuarioId { get; set; }
}
