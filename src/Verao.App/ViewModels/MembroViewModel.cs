using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core;
using Verao.Core.Modelos;
using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>Ficha de um integrante da equipe. Cada campo grava ao sair dele.</summary>
public partial class MembroViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly Membro _membro;

    /// <summary>Só existe quando há servidor: é dele que sai a promoção a administrador.</summary>
    private readonly Sessao? _sessao;

    /// <summary>
    /// Avisa a Equipe quando "Ativo" muda — é o campo que decide se esta
    /// pessoa continua na Produtividade do Custo Fixo e no Salário
    /// (ver Repositorio.SincronizarProdutividadeComEquipe). Sem isto, quem
    /// desliga alguém e sai da ficha sem clicar em "voltar" via outra tela
    /// (o sidebar, por exemplo) ainda a via lá: o "Ativo" já tinha sido
    /// gravado na hora, mas só "voltar" avisava as outras telas.
    /// </summary>
    private readonly Action? _aoAtivoMudar;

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

    // -------------------------------------------------------- administrador

    /// <summary>Tem conta neste escritório — sem ela não há perfil para promover.</summary>
    public bool TemConta => _membro.UsuarioId is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeTornarAdmin), nameof(PodeRemoverAdmin), nameof(MostrarAcesso))]
    public partial bool EhAdministrador { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeTornarAdmin), nameof(PodeRemoverAdmin), nameof(MostrarAcesso), nameof(PodeVerValorHora))]
    public partial bool ViewerPodeAdministrar { get; set; }

    /// <summary>Quem está olhando a tela: ninguém remove a si mesmo (o servidor também recusa).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeRemoverAdmin), nameof(MostrarAcesso))]
    public partial bool EhOProprioViewer { get; set; }

    /// <summary>Botão "Remover administrador": só para quem administra, sobre OUTRO administrador.</summary>
    public bool PodeRemoverAdmin => TemConta && ViewerPodeAdministrar && EhAdministrador && !EhOProprioViewer;

    /// <summary>Mostra o botão só para quem já administra, sobre quem já tem conta e ainda não é admin.</summary>
    public bool PodeTornarAdmin => TemConta && ViewerPodeAdministrar && !EhAdministrador;

    /// <summary>
    /// A coluna "ACESSO" só aparece quando tem algo para mostrar — selo ou
    /// botão. Sem isto, quem não administra via um rótulo sem nada embaixo
    /// para cada colega com conta.
    /// </summary>
    public bool MostrarAcesso => EhAdministrador || PodeTornarAdmin;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemRecadoAdmin))]
    public partial string RecadoAdmin { get; set; } = "";

    public bool TemRecadoAdmin => RecadoAdmin.Length > 0;

    // -------------------------------------------------------- valor por hora

    /// <summary>Mesma regra da promoção a admin: quem não administra não vê o campo.</summary>
    public bool PodeVerValorHora => ViewerPodeAdministrar;

    /// <summary>
    /// Só leitura — não é um campo desta ficha. O valor vem do Passo 2 da
    /// Calculadora de Custo Fixo Inicial (Financeiro), que já converte
    /// pró-labore fixo em valor por hora; duplicar o campo aqui garantiria os
    /// dois desencontrarem na próxima troca de salário.
    /// </summary>
    public string ValorHoraTexto { get; }

    /// <summary>
    /// A cor da pessoa (as dez primeiras da lista, ou uma personalizada): a das
    /// linhas do gráfico comparativo do Tempo e a do cartão da tarefa que ela
    /// está contando. A escolhida, ou a automática do identificador.
    /// </summary>
    [ObservableProperty]
    public partial int Cor { get; set; }

    [RelayCommand]
    private void DefinirCor(int cor)
    {
        if (cor == Cor) return;
        Cor = cor;
        _repo.AlterarCorDoMembro(Id, cor);
        _aoCorMudar?.Invoke();
    }

    private readonly Action? _aoCorMudar;

    public MembroViewModel(Membro membro, Repositorio repo, Sessao? sessao = null,
                           Action? aoAtivoMudar = null, Action? aoCorMudar = null)
    {
        _membro = membro;
        _repo = repo;
        _sessao = sessao;
        _aoAtivoMudar = aoAtivoMudar;
        _aoCorMudar = aoCorMudar;
        Cor = CoresDoAplicativo.Valer(repo.ObterCorDoMembro(membro.Id), membro.Id, CoresDoAplicativo.ParaCategorias);

        ValorHoraTexto = repo.ObterValorHora(membro.Id) is { } v
            ? $"{Numeros.FormatarMoeda(v)} / hora"
            : "sem valor cadastrado no Financeiro";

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

    partial void OnAtivoChanged(bool value)
    {
        Gravar();
        if (!_silencioso) _aoAtivoMudar?.Invoke();
    }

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

    /// <summary>Chamado pela Equipe depois de buscar os perfis do escritório no servidor.</summary>
    public void AplicarPerfil(IReadOnlyDictionary<Guid, PerfilDoEscritorio> perfis, bool viewerPodeAdministrar,
                              Guid? viewerId = null)
    {
        ViewerPodeAdministrar = viewerPodeAdministrar;
        EhOProprioViewer = viewerId is { } v && _membro.UsuarioId == v;
        if (_membro.UsuarioId is { } id && perfis.TryGetValue(id, out var perfil))
            EhAdministrador = perfil.Admin;
    }

    public async Task TornarAdministradorAsync()
    {
        if (_sessao is null || _membro.UsuarioId is not { } perfilId) return;

        RecadoAdmin = "";
        try
        {
            await _sessao.TornarAdministradorAsync(perfilId);
            EhAdministrador = true;
        }
        catch (ErroServidor e)
        {
            RecadoAdmin = e.Message;
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("MembroViewModel", ex_);
            RecadoAdmin = "Não consegui falar com o servidor. Verifique a conexão.";
        }
    }

    public async Task RemoverAdministradorAsync()
    {
        if (_sessao is null || _membro.UsuarioId is not { } perfilId) return;

        RecadoAdmin = "";
        try
        {
            await _sessao.RemoverAdministradorAsync(perfilId);
            EhAdministrador = false;
        }
        catch (ErroServidor e)
        {
            RecadoAdmin = e.Message;
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("MembroViewModel", ex_);
            RecadoAdmin = "Não consegui falar com o servidor. Verifique a conexão.";
        }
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
