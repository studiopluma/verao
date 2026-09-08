using CommunityToolkit.Mvvm.ComponentModel;
using Verao.Core;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>Ficha de um integrante da equipe. Cada campo grava ao sair dele.</summary>
public partial class MembroViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly Membro _membro;

    private bool _silencioso = true;

    public Guid Id => _membro.Id;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Iniciais))]
    public partial string Nome { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CargoNaLista))]
    public partial string Cargo { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TelefoneNaLista))]
    public partial string Telefone { get; set; } = "";

    [ObservableProperty] public partial string Email { get; set; } = "";
    [ObservableProperty] public partial string Documento { get; set; } = "";
    [ObservableProperty] public partial string Cep { get; set; } = "";
    [ObservableProperty] public partial string Logradouro { get; set; } = "";
    [ObservableProperty] public partial string Numero { get; set; } = "";
    [ObservableProperty] public partial string Complemento { get; set; } = "";
    [ObservableProperty] public partial string Bairro { get; set; } = "";
    [ObservableProperty] public partial string Cidade { get; set; } = "";
    [ObservableProperty] public partial string Uf { get; set; } = "";
    [ObservableProperty] public partial string Observacoes { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SituacaoTexto))]
    public partial bool Ativo { get; set; } = true;

    [ObservableProperty]
    public partial bool DocumentoOk { get; set; } = true;

    public MembroViewModel(Membro membro, Repositorio repo)
    {
        _membro = membro;
        _repo = repo;

        Nome = membro.Nome;
        Cargo = membro.Cargo;
        Email = membro.Email;
        Telefone = Documentos.FormatarTelefone(membro.Telefone);
        Documento = Documentos.FormatarDocumento(membro.Documento);
        Cep = Documentos.FormatarCep(membro.Cep);
        Logradouro = membro.Logradouro;
        Numero = membro.Numero;
        Complemento = membro.Complemento;
        Bairro = membro.Bairro;
        Cidade = membro.Cidade;
        Uf = membro.Uf;
        Observacoes = membro.Observacoes;
        Ativo = membro.Ativo;

        AtualizarValidade();
        _silencioso = false;
    }

    public string Iniciais => Repositorio.Iniciais(Nome);
    public string TelefoneNaLista => string.IsNullOrWhiteSpace(Telefone) ? "—" : Telefone;
    public string CargoNaLista => string.IsNullOrWhiteSpace(Cargo) ? "—" : Cargo;
    public string SituacaoTexto => Ativo ? "Ativo" : "Desligado";

    partial void OnAtivoChanged(bool value) => Gravar();

    // -------------------------------------------- campos, ao sair do foco

    public void ConfirmarNome()
    {
        var texto = Nome.Trim();
        Nome = string.IsNullOrEmpty(texto) ? _membro.Nome : texto;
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

    public void ConfirmarTexto()
    {
        Cargo = Cargo.Trim();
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

    /// <summary>Só CPF: um integrante é sempre pessoa física.</summary>
    private void AtualizarValidade() =>
        DocumentoOk = Documentos.DocumentoValido(Documento, juridica: false);

    private void Gravar()
    {
        if (_silencioso) return;

        _membro.Nome = Nome;
        _membro.Cargo = Cargo;
        _membro.Iniciais = Repositorio.Iniciais(Nome);
        _membro.Email = Email;
        _membro.Telefone = Documentos.SoDigitos(Telefone);
        _membro.Documento = Documentos.SoDigitos(Documento);
        _membro.Cep = Documentos.SoDigitos(Cep);
        _membro.Logradouro = Logradouro;
        _membro.Numero = Numero;
        _membro.Complemento = Complemento;
        _membro.Bairro = Bairro;
        _membro.Cidade = Cidade;
        _membro.Uf = Uf;
        _membro.Observacoes = Observacoes;
        _membro.Ativo = Ativo;

        _repo.SalvarMembro(_membro);
    }
}
