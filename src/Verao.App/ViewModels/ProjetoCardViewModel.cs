using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>Um projeto na grade da tela de Projetos.</summary>
public sealed partial class ProjetoCardViewModel : ViewModelBase
{
    public Guid Id { get; }
    public string Nome { get; }
    public string Codigo { get; }
    public string Cliente { get; }
    public SituacaoProjeto Situacao { get; }
    public int TarefasAbertas { get; }
    public int TarefasConcluidas { get; }
    public bool Atrasado { get; }
    public string EntregaTexto { get; }

    /// <param name="cor">A cor guardada do projeto (0 = ninguém escolheu).</param>
    /// <param name="gravarCor">Quem grava a cor escolhida na etiqueta do cartão.</param>
    public ProjetoCardViewModel(Repositorio.ProjetoNoPainel dados, int cor = 0, Action<Guid, int>? gravarCor = null)
    {
        var p = dados.Projeto;
        _gravarCor = gravarCor;
        Cor = CoresDoAplicativo.Valer(cor, p.Id);
        var hoje = DateOnly.FromDateTime(DateTime.Today);

        Id = p.Id;
        Nome = p.Nome;
        Codigo = p.Codigo;
        Cliente = p.Cliente;
        Situacao = p.Situacao;
        TarefasAbertas = dados.TarefasAbertas;
        TarefasConcluidas = dados.TarefasConcluidas;
        Atrasado = p.EstaAtrasado(hoje);
        EntregaTexto = FormatarEntrega(p.Entrega, hoje);
    }

    private readonly Action<Guid, int>? _gravarCor;

    // ------------------------------------------------- resumo do acompanhamento

    /// <summary>Propostas de layout deste projeto (nulo se ninguém registrou nada).</summary>
    public Verao.Core.Modelos.AcompanhamentoProjeto? Acompanhamento { get; init; }

    public int Reunioes { get; init; }

    /// <summary>
    /// Em que ponto o cliente está, num relance: "Propostas 3 de 4 · 2 reuniões". Vazio enquanto
    /// não há nada registrado (um cartão sem número não ganha uma linha de "zero").
    /// </summary>
    public string AcompanhamentoTexto
    {
        get
        {
            var partes = new List<string>();

            if (Acompanhamento is { } a && (a.PropostasEnviadas > 0 || a.TemLimite))
                partes.Add(a.TemLimite
                    ? $"Propostas {a.PropostasEnviadas} de {a.PropostasContratadas}"
                    : $"Propostas {a.PropostasEnviadas}");

            if (Reunioes > 0)
                partes.Add(Reunioes == 1 ? "1 reunião" : $"{Reunioes} reuniões");

            return string.Join(" · ", partes);
        }
    }

    public bool TemAcompanhamento => AcompanhamentoTexto.Length > 0;

    /// <summary>Passou do limite de propostas: o texto do cartão ganha o tom de aviso.</summary>
    public bool PropostasAlemDoLimite => Acompanhamento?.PassouDoLimite == true;

    /// <summary>A cor da etiqueta do cartão: a escolhida, ou a automática do identificador.</summary>
    [ObservableProperty]
    public partial int Cor { get; set; }

    [RelayCommand]
    private void DefinirCor(int cor)
    {
        if (cor == Cor) return;
        Cor = cor;
        _gravarCor?.Invoke(Id, cor);
    }

    public bool TemCodigo => !string.IsNullOrWhiteSpace(Codigo);
    public bool TemCliente => !string.IsNullOrWhiteSpace(Cliente);
    public bool TemEntrega => !string.IsNullOrEmpty(EntregaTexto);

    public string SituacaoTexto => Situacao switch
    {
        SituacaoProjeto.Ativo => "Ativo",
        SituacaoProjeto.Pausado => "Pausado",
        SituacaoProjeto.Concluido => "Concluído",
        _ => "Arquivado"
    };

    public bool Ativo => Situacao == SituacaoProjeto.Ativo;
    public bool Pausado => Situacao == SituacaoProjeto.Pausado;
    public bool Concluido => Situacao == SituacaoProjeto.Concluido;
    public bool Arquivado => Situacao == SituacaoProjeto.Arquivado;

    public int TotalTarefas => TarefasAbertas + TarefasConcluidas;
    public bool TemTarefas => TotalTarefas > 0;
    public string TarefasTexto => $"{TarefasConcluidas}/{TotalTarefas}";
    public double TarefasFracao => TotalTarefas == 0 ? 0 : (double)TarefasConcluidas / TotalTarefas;

    private static string FormatarEntrega(DateOnly? entrega, DateOnly hoje)
    {
        if (entrega is not { } e) return "";

        var dias = e.DayNumber - hoje.DayNumber;
        return dias switch
        {
            0 => "entrega hoje",
            1 => "entrega amanhã",
            < 0 => $"venceu há {-dias} " + (-dias == 1 ? "dia" : "dias"),
            <= 30 => $"entrega em {dias} dias",
            _ => "entrega " + e.ToString("dd MMM yyyy")
        };
    }
}
