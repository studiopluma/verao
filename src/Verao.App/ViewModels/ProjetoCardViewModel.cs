using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>Um projeto na grade da tela de Projetos.</summary>
public sealed class ProjetoCardViewModel : ViewModelBase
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

    public ProjetoCardViewModel(Repositorio.ProjetoNoPainel dados)
    {
        var p = dados.Projeto;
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
