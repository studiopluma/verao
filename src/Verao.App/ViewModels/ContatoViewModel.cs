using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>
/// Uma linha da lista de contatos. Diferente dos outros módulos, aqui não há
/// painel: cada campo é editado na própria linha e grava ao sair dele.
/// </summary>
public partial class ContatoViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly Contato _contato;

    private bool _silencioso = true;

    public Guid Id => _contato.Id;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Iniciais))]
    public partial string Nome { get; set; } = "";
    [ObservableProperty] public partial string Documento { get; set; } = "";
    [ObservableProperty] public partial string Email { get; set; } = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TelefoneNaLista))]
    public partial string Telefone { get; set; } = "";
    [ObservableProperty] public partial string Cep { get; set; } = "";
    [ObservableProperty] public partial string Logradouro { get; set; } = "";
    [ObservableProperty] public partial string Numero { get; set; } = "";
    [ObservableProperty] public partial string Complemento { get; set; } = "";
    [ObservableProperty] public partial string Bairro { get; set; } = "";
    [ObservableProperty] public partial string Cidade { get; set; } = "";
    [ObservableProperty] public partial string Uf { get; set; } = "";
    [ObservableProperty] public partial string Observacoes { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EhFisica), nameof(EhJuridica),
                              nameof(RotuloDocumento), nameof(RotuloNome))]
    public partial TipoPessoa Tipo { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EhCliente), nameof(EhFornecedor),
                              nameof(EhColaborador), nameof(EhOutro),
                              nameof(PapelTexto))]
    public partial PapelContato Papel { get; set; }

    /// <summary>Falso quando o documento foi preenchido mas não fecha a conta.</summary>
    [ObservableProperty]
    public partial bool DocumentoOk { get; set; } = true;

    public ContatoViewModel(Contato contato, Repositorio repo)
    {
        _contato = contato;
        _repo = repo;

        Nome = contato.Nome;
        Tipo = contato.Tipo;
        Papel = contato.Papel;
        Documento = Documentos.FormatarDocumento(contato.Documento);
        Email = contato.Email;
        Telefone = Documentos.FormatarTelefone(contato.Telefone);
        Cep = Documentos.FormatarCep(contato.Cep);
        Logradouro = contato.Logradouro;
        Numero = contato.Numero;
        Complemento = contato.Complemento;
        Bairro = contato.Bairro;
        Cidade = contato.Cidade;
        Uf = contato.Uf;
        Observacoes = contato.Observacoes;

        AtualizarValidade();
        _silencioso = false;
    }

    // ------------------------------------------------------------- rótulos

    public bool EhFisica => Tipo == TipoPessoa.Fisica;
    public bool EhJuridica => Tipo == TipoPessoa.Juridica;

    public string RotuloNome => EhJuridica ? "RAZÃO SOCIAL" : "NOME";
    public string RotuloDocumento => EhJuridica ? "CNPJ" : "CPF";

    public bool EhCliente => Papel == PapelContato.Cliente;
    public bool EhFornecedor => Papel == PapelContato.Fornecedor;
    public bool EhColaborador => Papel == PapelContato.Colaborador;
    public bool EhOutro => Papel == PapelContato.Outro;

    public string Iniciais => Repositorio.Iniciais(Nome);

    /// <summary>Traço quando não há telefone, para a coluna não ficar vazia.</summary>
    public string TelefoneNaLista => string.IsNullOrWhiteSpace(Telefone) ? "—" : Telefone;

    public string PapelTexto => Papel switch
    {
        PapelContato.Cliente => "Cliente",
        PapelContato.Fornecedor => "Fornecedor",
        PapelContato.Colaborador => "Colaborador",
        _ => "Outro"
    };

    [RelayCommand]
    private void DefinirTipo(string qual)
    {
        Tipo = qual == "juridica" ? TipoPessoa.Juridica : TipoPessoa.Fisica;
    }

    [RelayCommand]
    private void DefinirPapel(string qual)
    {
        Papel = qual switch
        {
            "fornecedor" => PapelContato.Fornecedor,
            "colaborador" => PapelContato.Colaborador,
            "outro" => PapelContato.Outro,
            _ => PapelContato.Cliente
        };
    }

    partial void OnTipoChanged(TipoPessoa value)
    {
        AtualizarValidade();
        Gravar();
    }

    partial void OnPapelChanged(PapelContato value) => Gravar();

    // ------------------------------------------ campos, ao sair do foco

    public void ConfirmarNome()
    {
        var texto = Nome.Trim();
        Nome = string.IsNullOrEmpty(texto) ? _contato.Nome : texto;
        OnPropertyChanged(nameof(Iniciais));
        Gravar();
    }

    public void ConfirmarDocumento()
    {
        Documento = Documentos.FormatarDocumento(Documento);
        AtualizarValidade();
        Gravar();
    }

    public void ConfirmarTelefone()
    {
        Telefone = Documentos.FormatarTelefone(Telefone);
        Gravar();
    }

    public void ConfirmarCep()
    {
        Cep = Documentos.FormatarCep(Cep);
        Gravar();
    }

    public void ConfirmarUf()
    {
        Uf = Uf.Trim().ToUpperInvariant();
        if (Uf.Length > 2) Uf = Uf[..2];
        Gravar();
    }

    /// <summary>Campos sem tratamento especial: só aparam espaços e gravam.</summary>
    public void ConfirmarTexto()
    {
        Email = Email.Trim();
        Logradouro = Logradouro.Trim();
        Numero = Numero.Trim();
        Complemento = Complemento.Trim();
        Bairro = Bairro.Trim();
        Cidade = Cidade.Trim();
        Gravar();
    }

    public void ConfirmarTudo()
    {
        if (_silencioso) return;

        ConfirmarNome();
        ConfirmarDocumento();
        ConfirmarTelefone();
        ConfirmarCep();
        ConfirmarUf();
        ConfirmarTexto();
    }

    private void AtualizarValidade() =>
        DocumentoOk = Documentos.DocumentoValido(Documento, EhJuridica);

    private void Gravar()
    {
        if (_silencioso) return;

        _contato.Nome = Nome;
        _contato.Tipo = Tipo;
        _contato.Papel = Papel;
        _contato.Documento = Documentos.SoDigitos(Documento);
        _contato.Email = Email;
        _contato.Telefone = Documentos.SoDigitos(Telefone);
        _contato.Cep = Documentos.SoDigitos(Cep);
        _contato.Logradouro = Logradouro;
        _contato.Numero = Numero;
        _contato.Complemento = Complemento;
        _contato.Bairro = Bairro;
        _contato.Cidade = Cidade;
        _contato.Uf = Uf;
        _contato.Observacoes = Observacoes;

        _repo.SalvarContato(_contato);
    }
}
