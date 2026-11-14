namespace Verao.App.Tutoriais;

/// <summary>
/// Um tutorial de tela: o que ela faz e algumas coisas que a pessoa pode fazer ali.
///
/// <see cref="Chave"/> é o nome ESTÁVEL gravado no servidor (servidor/51): nunca mude uma chave
/// que já foi publicada, ou todos veem o tutorial de novo. <see cref="Versao"/> sobe quando o
/// conteúdo muda a ponto de valer rever: quem viu uma versão menor volta a ver o cartão.
/// </summary>
public sealed record Tutorial(
    string Chave,
    int Versao,
    string Titulo,
    string Resumo,
    IReadOnlyList<string> Passos);
