using Verao.Data;
using Verao.Data.Servidor;

namespace Verao.App.ViewModels;

/// <summary>
/// O módulo Clientes › Briefing: o formulário público de precificação que o
/// cliente final preenche antes de virar proposta — cabeçalho, campos do
/// cliente, perguntas/blocos e tema visual (ver
/// claude/verao-financeiro-precificacao-base.md e o protótipo em
/// C:\Dev\Dados base\Precificador).
///
/// O catálogo de tipos de projeto — nome, fator m²/hora e as regras de preço
/// (área direta / composição de ambientes / slider) — não mora aqui: fica em
/// Financeiro › Precificação, porque é dado de preço, não de formulário. Ver
/// o comentário de <see cref="Verao.Core.Modelos.FormularioPrecificacao"/>
/// para o porquê da divisão. Quando um tipo de projeto é criado ou excluído
/// lá, <see cref="TiposDeProjetoViewModel"/> avisa este módulo pelo
/// callback passado no construtor, para o bloco "Selecionar tipo de
/// projeto" ficar com a lista certa sem precisar reabrir a tela.
/// </summary>
public sealed class BriefingViewModel : ViewModelBase
{
    public FormularioPrecificacaoViewModel Formulario { get; }

    public BriefingViewModel(Repositorio repo, Sessao? sessao = null)
    {
        Formulario = new FormularioPrecificacaoViewModel(repo, sessao);
    }
}
