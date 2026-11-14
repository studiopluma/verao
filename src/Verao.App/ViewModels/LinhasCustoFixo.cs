using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>
/// As três linhas dos Passos 1 a 3 da Calculadora de Custo Fixo Inicial.
/// Ficam juntas num arquivo só de propósito: são invólucros pequenos,
/// existem apenas para dar campo editável a uma linha dentro da lista do
/// <see cref="CustoFixoViewModel"/>, e nenhuma tem vida fora dele.
///
/// Cada uma recebe dois avisos do dono da lista: <c>aoMudar</c>, chamado
/// depois de qualquer campo gravado (é o gatilho que refaz o resultado
/// final), e <c>aoExcluir</c>, chamado só ao apagar — é quem tira a linha
/// da coleção, porque a linha não pode se remover de uma lista que não é
/// dela.
/// </summary>

/// <summary>Passo 1 — uma linha de custo fixo mensal.</summary>
public partial class CustoFixoLinhaViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly CustoFixoItem _item;
    private readonly Action _aoMudar;
    private readonly Action<CustoFixoLinhaViewModel> _aoExcluir;
    private bool _silencioso = true;

    public Guid Id => _item.Id;

    [ObservableProperty] public partial string Descricao { get; set; } = "";
    [ObservableProperty] public partial string ValorTexto { get; set; } = "";

    public CustoFixoLinhaViewModel(CustoFixoItem item, Repositorio repo,
        Action aoMudar, Action<CustoFixoLinhaViewModel> aoExcluir)
    {
        _item = item;
        _repo = repo;
        _aoMudar = aoMudar;
        _aoExcluir = aoExcluir;

        Descricao = item.Descricao;
        ValorTexto = Numeros.ComVirgula(item.ValorMensal, 2);

        _silencioso = false;
    }

    public void ConfirmarDescricao()
    {
        Descricao = Descricao.Trim();
        Gravar();
    }

    public void ConfirmarValor()
    {
        var valor = Numeros.Ler(ValorTexto, _item.ValorMensal);
        ValorTexto = Numeros.ComVirgula(valor, 2);
        Gravar();
    }

    [RelayCommand]
    private void Excluir()
    {
        _silencioso = true;
        _repo.ExcluirCustoFixo(_item.Id);
        _aoExcluir(this);
    }

    private void Gravar()
    {
        if (_silencioso) return;

        _item.Descricao = Descricao;
        _item.ValorMensal = Numeros.Ler(ValorTexto, _item.ValorMensal);
        _repo.SalvarCustoFixo(_item);
        _aoMudar();
    }
}

/// <summary>
/// Passo 2 — uma linha de produtividade da equipe.
///
/// Quem aparece aqui é decidido pela Equipe, não por esta tela: o nome
/// vem sempre do cadastro (<see cref="RepositorioFinanceiro.SincronizarProdutividadeComEquipe"/>
/// cria a linha ao entrar e apaga ao sair), e por isso não é mais um campo
/// editável — só jornada, dias e produtividade continuam sendo desta tela.
/// </summary>
public partial class ProdutividadeLinhaViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly LinhaProdutividade _linha;
    private readonly Action _aoMudar;
    private readonly Action<ProdutividadeLinhaViewModel> _aoExcluir;
    private bool _silencioso = true;

    public Guid Id => _linha.Id;

    /// <summary>Vem do cadastro de Equipe — não se edita por aqui.</summary>
    public string Nome => _linha.Nome;

    /// <summary>
    /// Só uma linha solta (sem vínculo a um membro) pode ser apagada por
    /// aqui. Quem tem vínculo é decidido pela Equipe, não por um botão desta
    /// tela — mas uma linha que perdeu o vínculo (a pessoa saiu antes desta
    /// versão existir, ou um lançamento solto que ninguém mais quer) fica
    /// travada para sempre sem uma saída manual: o sincronismo nunca apaga
    /// uma linha sem membro_id de propósito, porque não dá para distinguir
    /// "sobrou de uma saída" de "foi criada solta assim mesmo".
    /// </summary>
    public bool PodeExcluir => _linha.MembroId is null;

    [ObservableProperty] public partial string JornadaTexto { get; set; } = "";
    [ObservableProperty] public partial string DiasTexto { get; set; } = "";
    [ObservableProperty] public partial string ProdutividadeTexto { get; set; } = "";

    /// <summary>Só usado no modo Fixo/mês (pró-labore).</summary>
    [ObservableProperty] public partial string ValorRemuneracaoTexto { get; set; } = "";

    /// <summary>
    /// Só usados no modo Por hora — dois valores porque o local muda quanto
    /// a hora vale (ver servidor/24_hora_extra_local_trabalho.sql).
    /// </summary>
    [ObservableProperty] public partial string ValorRemotoTexto { get; set; } = "";
    [ObservableProperty] public partial string ValorPresencialTexto { get; set; } = "";

    /// <summary>1 = nenhum acréscimo. Multiplica o valor do local que estava
    /// valendo na hora, não é um terceiro valor à parte.</summary>
    [ObservableProperty] public partial string MultiplicadorTexto { get; set; } = "";

    /// <summary>Mostrado ao lado, só para conferência — não é campo.</summary>
    public string HorasProdutivasTexto => Numeros.FormatarHoras(_linha.HorasProdutivasMes) + "/mês";

    /// <summary>Os dois botões de Fixo/Por hora, marcados a partir do mesmo valor.</summary>
    public bool EhFixo => !_linha.RemuneracaoPorHora;
    public bool EhPorHora => _linha.RemuneracaoPorHora;

    /// <summary>
    /// Nome do grupo dos dois radiobutões desta linha. Tem de ser por
    /// pessoa: com um nome de grupo só para a tela inteira, marcar "por
    /// hora" numa pessoa desmarcaria o botão de outra.
    /// </summary>
    public string GrupoRemuneracao => _linha.Id.ToString();

    public ProdutividadeLinhaViewModel(LinhaProdutividade linha, Repositorio repo, Action aoMudar,
        Action<ProdutividadeLinhaViewModel> aoExcluir)
    {
        _linha = linha;
        _repo = repo;
        _aoMudar = aoMudar;
        _aoExcluir = aoExcluir;

        JornadaTexto = Numeros.ComVirgula(linha.JornadaHorasDia, 1);
        DiasTexto = linha.DiasSemana.ToString();
        ProdutividadeTexto = Numeros.ComVirgula(linha.ProdutividadePct, 0);
        ValorRemuneracaoTexto = Numeros.ComVirgula(linha.ValorRemuneracao, 2);
        ValorRemotoTexto = Numeros.ComVirgula(linha.ValorHoraRemoto, 2);
        ValorPresencialTexto = Numeros.ComVirgula(linha.ValorHoraPresencial, 2);
        MultiplicadorTexto = Numeros.ComVirgula(linha.MultiplicadorHoraExtra, 2);

        _silencioso = false;
    }

    [RelayCommand]
    private void Excluir()
    {
        if (!PodeExcluir) return;

        _silencioso = true;
        _repo.ExcluirLinhaProdutividade(_linha.Id);
        _aoExcluir(this);
    }

    [RelayCommand]
    private void DefinirRemuneracao(string qual)
    {
        _linha.RemuneracaoPorHora = qual == "hora";
        OnPropertyChanged(nameof(EhFixo));
        OnPropertyChanged(nameof(EhPorHora));
        Gravar();
    }

    public void ConfirmarValorRemuneracao()
    {
        var v = Numeros.Ler(ValorRemuneracaoTexto, _linha.ValorRemuneracao);
        ValorRemuneracaoTexto = Numeros.ComVirgula(v, 2);
        Gravar();
    }

    public void ConfirmarValorRemoto()
    {
        var v = Numeros.Ler(ValorRemotoTexto, _linha.ValorHoraRemoto);
        ValorRemotoTexto = Numeros.ComVirgula(v, 2);
        Gravar();
    }

    public void ConfirmarValorPresencial()
    {
        var v = Numeros.Ler(ValorPresencialTexto, _linha.ValorHoraPresencial);
        ValorPresencialTexto = Numeros.ComVirgula(v, 2);
        Gravar();
    }

    public void ConfirmarMultiplicador()
    {
        var v = Numeros.Ler(MultiplicadorTexto, _linha.MultiplicadorHoraExtra);
        if (v <= 0) v = 1;
        MultiplicadorTexto = Numeros.ComVirgula(v, 2);
        Gravar();
    }

    public void ConfirmarJornada()
    {
        var v = Numeros.Ler(JornadaTexto, _linha.JornadaHorasDia);
        JornadaTexto = Numeros.ComVirgula(v, 1);
        Gravar();
    }

    public void ConfirmarDias()
    {
        var v = (int)Numeros.Ler(DiasTexto, _linha.DiasSemana);
        v = Math.Clamp(v, 0, 7);
        DiasTexto = v.ToString();
        Gravar();
    }

    public void ConfirmarProdutividade()
    {
        var v = Numeros.Ler(ProdutividadeTexto, _linha.ProdutividadePct);
        v = Math.Clamp(v, 0, 100);
        ProdutividadeTexto = Numeros.ComVirgula(v, 0);
        Gravar();
    }

    private void Gravar()
    {
        if (_silencioso) return;

        _linha.JornadaHorasDia = Numeros.Ler(JornadaTexto, _linha.JornadaHorasDia);
        _linha.DiasSemana = (int)Numeros.Ler(DiasTexto, _linha.DiasSemana);
        _linha.ProdutividadePct = Numeros.Ler(ProdutividadeTexto, _linha.ProdutividadePct);
        _linha.ValorRemuneracao = Numeros.Ler(ValorRemuneracaoTexto, _linha.ValorRemuneracao);
        _linha.ValorHoraRemoto = Numeros.Ler(ValorRemotoTexto, _linha.ValorHoraRemoto);
        _linha.ValorHoraPresencial = Numeros.Ler(ValorPresencialTexto, _linha.ValorHoraPresencial);
        _linha.MultiplicadorHoraExtra = Numeros.Ler(MultiplicadorTexto, _linha.MultiplicadorHoraExtra);
        _repo.SalvarLinhaProdutividade(_linha);
        OnPropertyChanged(nameof(HorasProdutivasTexto));
        _aoMudar();
    }
}

/// <summary>Passo 3 — uma linha de pedágio (hora inflexível).</summary>
public partial class PedagioLinhaViewModel : ViewModelBase
{
    private readonly Repositorio _repo;
    private readonly PedagioItem _item;
    private readonly Action _aoMudar;
    private readonly Action<PedagioLinhaViewModel> _aoExcluir;
    private bool _silencioso = true;

    public Guid Id => _item.Id;

    [ObservableProperty] public partial string Nome { get; set; } = "";
    [ObservableProperty] public partial string HorasTexto { get; set; } = "";

    public PedagioLinhaViewModel(PedagioItem item, Repositorio repo,
        Action aoMudar, Action<PedagioLinhaViewModel> aoExcluir)
    {
        _item = item;
        _repo = repo;
        _aoMudar = aoMudar;
        _aoExcluir = aoExcluir;

        Nome = item.Nome;
        HorasTexto = Numeros.ComVirgula(item.Horas, 1);

        _silencioso = false;
    }

    public void ConfirmarNome()
    {
        Nome = Nome.Trim();
        Gravar();
    }

    public void ConfirmarHoras()
    {
        var v = Numeros.Ler(HorasTexto, _item.Horas);
        HorasTexto = Numeros.ComVirgula(v, 1);
        Gravar();
    }

    [RelayCommand]
    private void Excluir()
    {
        _silencioso = true;
        _repo.ExcluirPedagio(_item.Id);
        _aoExcluir(this);
    }

    private void Gravar()
    {
        if (_silencioso) return;

        _item.Nome = Nome;
        _item.Horas = Numeros.Ler(HorasTexto, _item.Horas);
        _repo.SalvarPedagio(_item);
        _aoMudar();
    }
}
