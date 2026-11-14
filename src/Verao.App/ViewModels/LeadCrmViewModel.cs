using CommunityToolkit.Mvvm.ComponentModel;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>Um cartão do quadro de Acompanhamento — mesma ideia de
/// <see cref="TarefaViewModel"/>, mas para um lead do Briefing.</summary>
public partial class LeadCrmViewModel : ViewModelBase
{
    public Guid Id { get; }
    public string Nome { get; }
    public string CriadoEmTexto { get; }

    /// <summary>Nulo quando nenhuma pergunta geradora de flag foi respondida
    /// ainda — "sem temperatura", não "frio" (ver <see cref="TemperaturaLead"/>).</summary>
    public string? TemperaturaNome { get; }
    public bool TemTemperatura => TemperaturaNome is not null;

    /// <summary>Usadas só para escolher a cor do selo (ver as classes
    /// "temp*" em Shell.axaml).</summary>
    private readonly NivelTemperatura? _temperatura;
    public bool TemperaturaMuitoFria => _temperatura?.MuitoFria ?? false;
    public bool TemperaturaFria => _temperatura?.Fria ?? false;
    public bool TemperaturaQuente => _temperatura?.Quente ?? false;
    public bool TemperaturaMuitoQuente => _temperatura?.MuitoQuente ?? false;

    [ObservableProperty]
    public partial Guid? ColunaId { get; set; }

    public LeadCrmViewModel(Repositorio.LeadNoQuadro dados, FormularioPrecificacao formulario)
    {
        Id = dados.Lead.Id;
        ColunaId = dados.Lead.ColunaId;
        Nome = string.IsNullOrWhiteSpace(dados.Resposta.Nome) ? "(sem nome)" : dados.Resposta.Nome;
        CriadoEmTexto = dados.Resposta.CriadoEm.ToString("dd/MM");

        // A manual, quando definida, vale por cima do cálculo — ver
        // servidor/26_temperatura_manual_lead.sql.
        _temperatura = dados.Lead.TemperaturaManual is { } manual
            ? TemperaturaLead.Niveis.First(n => n.Valor == manual)
            : CalculadorTemperaturaBriefing.Calcular(formulario, dados.Resposta.RespostasJson);
        TemperaturaNome = _temperatura?.Nome;
    }
}
