namespace Verao.App.Tutoriais;

/// <summary>
/// Um passo do guia: o texto que a pessoa lê e, se houver, QUAL controle da tela ele destaca.
///
/// <paramref name="Alvo"/> diz onde olhar, pelo que a pessoa VÊ e não por onde o controle mora no código:
/// <c>botao:+ projeto</c> (um botão, caixa de marcar ou aba com esse texto), <c>campo:+ nova tarefa</c> (uma
/// caixa de texto com esse texto de sugestão) ou <c>nome:CampoMetaSemana</c> (um controle com esse
/// <c>Name</c>). Vazio = só texto, no meio da tela. Se o controle não estiver à vista naquele momento
/// (por exemplo, um botão que só aparece com algo escolhido), o passo vira só texto: nunca quebra.
/// <c>GuiaDeAlvos</c> acha o controle; a prova <c>-- tutoriais</c> confere que todo alvo citado aqui existe no código.
/// </summary>
public sealed record PassoDoTutorial(string Alvo, string Texto);

/// <summary>
/// Um tutorial de tela, em passos guiados: o Verão escurece a tela, destaca o botão do passo e explica.
///
/// <see cref="Chave"/> é o nome ESTÁVEL gravado no servidor (servidor/51): nunca mude uma chave
/// que já foi publicada, ou todos veem o tutorial de novo. <see cref="Versao"/> sobe quando o
/// conteúdo muda a ponto de valer rever: quem viu uma versão menor volta a ver o guia.
/// </summary>
public sealed record Tutorial(
    string Chave,
    int Versao,
    string Titulo,
    string Resumo,
    IReadOnlyList<PassoDoTutorial> Passos);
