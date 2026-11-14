using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>
/// O texto da pergunta "excluir esta tarefa?". Existe separado porque três
/// telas perguntam (cartão, painel da tarefa e apagar em lote) e as três
/// precisam dizer a mesma coisa sobre as horas.
///
/// Por que isto importa: apagar a tarefa apaga, no servidor, todas as horas
/// registradas nela — inclusive as de outras pessoas. Sem este aviso, quem
/// limpa o quadro de tarefas que "ninguém está fazendo" pode destruir o
/// registro de trabalho de alguém sem ver nada na tela. Foi o que aconteceu
/// com as horas de uma pessoa da equipe, em outubro de 2026.
/// </summary>
public static class AvisoDeExclusao
{
    public static string Texto(Repositorio repo, IReadOnlyCollection<Guid> tarefaIds)
    {
        var plural = tarefaIds.Count != 1;
        var basico = plural
            ? "As tarefas e todos os itens do checklist delas serão removidos. "
            : "A tarefa e todos os itens do checklist dela serão removidos. ";

        var (registros, pessoas, total) = repo.TempoDasTarefas(tarefaIds);

        if (registros == 0)
            return basico + "Esta ação não pode ser desfeita.";

        var de = pessoas switch
        {
            0 => "",
            1 => " de 1 pessoa",
            _ => $" de {pessoas} pessoas"
        };

        var horas = registros == 1 ? "1 registro de hora" : $"{registros} registros de hora";

        return basico
            + $"ATENÇÃO: {(plural ? "elas têm" : "ela tem")} {horas}{de} ({RegistroTempo.Formatar(total)}) "
            + "que também serão apagados, e as pessoas não conseguirão recuperá-los. "
            + "Esta ação não pode ser desfeita.";
    }
}
