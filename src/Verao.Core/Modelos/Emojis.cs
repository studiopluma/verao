using System.Globalization;
using System.Text;

namespace Verao.Core.Modelos;

/// <summary>Um emoji do seletor: o desenho, o nome (que aparece ao apontar) e palavras que também o acham na busca.</summary>
public sealed record EmojiDoSeletor(string Emoji, string Nome, string Palavras);

public sealed record CategoriaDeEmojis(string Titulo, IReadOnlyList<EmojiDoSeletor> Itens);

/// <summary>
/// Os emojis do seletor da conversa: uma lista CURTA e escolhida a dedo (o que um escritório de arquitetura realmente usa),
/// com o nome em português para a busca ("coração", "obra", "prazo"). Pura e sem pacote: o desenho vem da fonte de emoji do
/// próprio Windows (provado por imagem em <c>-- emoji-vista</c>).
///
/// Duas regras que nasceram de armadilhas:
///  * <b>Sem bandeiras.</b> O Windows não desenha bandeira como emoji (sai "BR" em letras), então elas não entram.
///  * <b>Emoji que nasceu como símbolo precisa do seletor de variação (U+FE0F)</b> para sair colorido: sem ele o coração
///    "❤" vira um coração preto de texto. <see cref="Normalizar"/> acrescenta onde falta, para a lista poder ser escrita
///    sem pensar nisso.
///
/// Não há tons de pele nem sequências com junção (família, profissões): o seletor próprio do Windows (tecla Windows + ponto)
/// funciona dentro da caixa de texto e cobre o resto.
/// </summary>
public static class Emojis
{
    // Símbolos de um só ponto de código que o Unicode trata como TEXTO por padrão: pedem U+FE0F para virar emoji.
    private static readonly HashSet<int> PedemVariacao =
    [
        0x2764, 0x2600, 0x2601, 0x26A0, 0x270F, 0x2714, 0x2699, 0x2744, 0x260E, 0x2709, 0x27A1, 0x2B05, 0x2B06, 0x2B07,
        0x267B, 0x270C, 0x261D, 0x270D, 0x1F5A5, 0x1F5A8, 0x1F5D3, 0x1F58A, 0x1F58D, 0x1F58C, 0x1F5BC, 0x1F5FA, 0x1F6E0,
        0x1F6CB, 0x1F6CF, 0x1F3D7, 0x1F3DB, 0x1F324, 0x1F327, 0x26C8, 0x1F5C2, 0x1F4E8, 0x1F56F,
    ];

    /// <summary>Acrescenta o seletor de variação nos emojis que o pedem e ainda não o têm.</summary>
    public static string Normalizar(string emoji)
    {
        if (emoji.Contains('️')) return emoji;
        var pontos = emoji.EnumerateRunes().ToList();
        return pontos.Count == 1 && PedemVariacao.Contains(pontos[0].Value) ? emoji + "️" : emoji;
    }

    private static EmojiDoSeletor E(string emoji, string nome, string palavras = "") =>
        new(Normalizar(emoji), nome, palavras);

    public static IReadOnlyList<CategoriaDeEmojis> Categorias { get; } =
    [
        new("Rostos",
        [
            E("😀", "sorriso", "feliz alegre"), E("😄", "sorriso aberto", "feliz"), E("😁", "sorriso largo", "feliz dentes"),
            E("😆", "rindo", "risada"), E("😅", "alívio", "suor ufa nervoso"), E("😂", "chorando de rir", "risada kkk"),
            E("🤣", "rolando de rir", "risada kkk"), E("🙂", "sorrisinho", "ok"), E("😉", "piscadinha", "brincando"),
            E("😊", "feliz", "sorriso corado"), E("😇", "anjo", "inocente"), E("🥰", "apaixonado", "amor carinho"),
            E("😍", "olhos de coração", "amei adorei"), E("😘", "beijo", "carinho"), E("😋", "delícia", "gostoso"),
            E("😜", "língua de fora", "brincadeira"), E("🤪", "maluco", "doido"), E("🤔", "pensando", "dúvida hmm"),
            E("🤨", "desconfiado", "sobrancelha"), E("😐", "neutro", "sem graça"), E("🙄", "revirando os olhos", "tédio"),
            E("😏", "malandro", "sorriso de lado"), E("😴", "dormindo", "sono cansado"), E("😌", "aliviado", "tranquilo"),
            E("😎", "óculos escuros", "estiloso legal"), E("🤓", "nerd", "estudioso"), E("🧐", "analisando", "monóculo"),
            E("😕", "confuso", "sem entender"), E("🙁", "triste", "chateado"), E("😮", "surpreso", "uau"),
            E("😳", "envergonhado", "vergonha"), E("🥺", "pedindo", "por favor fofo"), E("😢", "chorando", "triste"),
            E("😭", "chorando muito", "desespero"), E("😤", "bufando", "irritado"), E("😠", "bravo", "raiva"),
            E("🤯", "mente explodindo", "chocado"), E("😱", "assustado", "susto medo"), E("😰", "ansioso", "preocupado"),
            E("🤗", "abraço", "carinho"), E("🤭", "risinho", "segredo"), E("🤫", "silêncio", "psiu segredo"),
            E("🥳", "festa", "comemorar aniversário"), E("🤩", "deslumbrado", "estrelas incrível"), E("😬", "constrangido", "ops"),
            E("🤒", "doente", "febre"), E("🥵", "calor", "quente"), E("🥶", "frio", "gelado"), E("😷", "máscara", "doente"),
        ]),
        new("Gestos",
        [
            E("👍", "joinha", "positivo ok aprovado sim"), E("👎", "negativo", "não reprovado"), E("👏", "palmas", "parabéns"),
            E("🙌", "comemorar", "mãos para cima viva"), E("🙏", "obrigado", "por favor agradecer rezar"),
            E("👌", "ok", "perfeito certo"), E("✌️", "paz", "vitória"), E("🤞", "dedos cruzados", "sorte torcer"),
            E("💪", "força", "músculo trabalho duro"), E("👀", "olhando", "olhos ver"), E("👋", "oi", "tchau aceno"),
            E("🤝", "acordo", "aperto de mão fechado negócio"), E("👉", "apontando", "direita"), E("👈", "apontando esquerda", ""),
            E("👆", "apontando para cima", ""), E("👇", "apontando para baixo", ""), E("☝️", "atenção", "um dedo"),
            E("✍️", "escrevendo", "assinar"), E("🤷", "sei lá", "não sei ombros"), E("🤦", "desânimo", "facepalm vergonha"),
        ]),
        new("Trabalho",
        [
            E("📅", "calendário", "data prazo agenda"), E("🗓️", "agenda", "calendário reunião"), E("⏰", "despertador", "hora alarme"),
            E("⏳", "ampulheta", "prazo esperando"), E("⌛", "tempo", "prazo"), E("🕒", "relógio", "horas"),
            E("📌", "fixado", "importante alfinete"), E("📍", "local", "endereço obra pino"), E("📎", "anexo", "clipe"),
            E("📁", "pasta", "arquivo"), E("📂", "pasta aberta", "arquivos"), E("📄", "documento", "página contrato"),
            E("📝", "anotação", "nota escrever ata"), E("📋", "prancheta", "lista checklist"), E("🧾", "recibo", "nota fiscal comprovante"),
            E("📊", "gráfico", "números relatório"), E("📈", "subindo", "crescimento"), E("📉", "caindo", "queda"),
            E("💼", "maleta", "trabalho negócio"), E("💻", "notebook", "computador"), E("🖥️", "computador", "tela"),
            E("🖨️", "impressora", "imprimir"), E("📱", "celular", "telefone whatsapp"), E("☎️", "telefone", "ligar"),
            E("📞", "ligação", "telefone"), E("📧", "e-mail", "email mensagem"), E("✉️", "carta", "envelope"),
            E("📤", "enviado", "saída"), E("📥", "recebido", "entrada"), E("🔍", "lupa", "buscar procurar"),
            E("🔑", "chave", "acesso"), E("🔒", "cadeado", "trancado seguro"), E("🔓", "destrancado", "aberto"),
            E("💡", "ideia", "lâmpada"), E("🎯", "alvo", "meta objetivo"), E("🚀", "foguete", "lançamento rápido"),
            E("💰", "dinheiro", "pagamento"), E("💵", "nota de dinheiro", "pagamento"), E("💳", "cartão", "pagamento"),
            E("🏦", "banco", "financeiro"), E("🧮", "ábaco", "conta cálculo"),
        ]),
        new("Obra e projeto",
        [
            E("🏗️", "obra", "construção guindaste canteiro"), E("🏠", "casa", "residência"), E("🏡", "casa com jardim", "residência"),
            E("🏢", "prédio", "edifício comercial"), E("🏛️", "edifício clássico", "fórum"), E("🧱", "tijolo", "parede alvenaria"),
            E("🪟", "janela", "esquadria vidro"), E("🚪", "porta", "entrada"), E("🛋️", "sofá", "sala móvel"),
            E("🪑", "cadeira", "móvel"), E("🛏️", "cama", "quarto"), E("🚿", "chuveiro", "banheiro"),
            E("🪴", "planta", "vaso paisagismo"), E("🌳", "árvore", "paisagismo"), E("📐", "esquadro", "projeto desenho régua"),
            E("📏", "régua", "medida medir"), E("✏️", "lápis", "desenho rascunho"), E("🖊️", "caneta", "escrever"),
            E("🖍️", "giz de cera", "colorir"), E("🖌️", "pincel", "pintura"), E("🎨", "paleta", "cores pintura acabamento"),
            E("🔨", "martelo", "obra"), E("🔧", "chave inglesa", "ferramenta"), E("🛠️", "ferramentas", "manutenção"),
            E("🧰", "caixa de ferramentas", "obra"), E("⚙️", "engrenagem", "configuração"), E("🧭", "bússola", "norte orientação"),
            E("🗺️", "mapa", "terreno localização"), E("📷", "foto", "câmera registro"), E("🖼️", "quadro", "imagem render"),
        ]),
        new("Símbolos",
        [
            E("✅", "feito", "ok concluído certo pronto"), E("❌", "erro", "não cancelar"), E("⚠️", "atenção", "cuidado aviso"),
            E("❗", "importante", "exclamação"), E("❓", "dúvida", "pergunta interrogação"), E("✔️", "confirmado", "certo visto"),
            E("➕", "mais", "adicionar"), E("➖", "menos", "remover"), E("➡️", "seta", "direita próximo"),
            E("⬅️", "seta esquerda", "voltar"), E("⬆️", "seta para cima", "subir"), E("⬇️", "seta para baixo", "descer"),
            E("🔄", "atualizar", "repetir ciclo"), E("♻️", "reciclar", "reaproveitar"), E("🔔", "sino", "aviso notificação"),
            E("🔕", "sino mudo", "silenciar"), E("📣", "megafone", "aviso comunicado"), E("💬", "balão de fala", "conversa comentário"),
            E("💭", "pensamento", "balão"), E("🆕", "novo", "novidade"), E("🆗", "ok", "tudo certo"),
            E("🔴", "círculo vermelho", "atrasado urgente"), E("🟡", "círculo amarelo", "atenção em andamento"),
            E("🟢", "círculo verde", "ok concluído"), E("🔵", "círculo azul", "informação"),
            E("❤️", "coração", "amor"), E("🧡", "coração laranja", ""), E("💛", "coração amarelo", ""),
            E("💚", "coração verde", ""), E("💙", "coração azul", ""), E("💜", "coração roxo", ""),
            E("🖤", "coração preto", ""), E("🤍", "coração branco", ""), E("💔", "coração partido", "tristeza"),
            E("⭐", "estrela", "favorito"), E("✨", "brilho", "novo mágico"), E("🔥", "fogo", "urgente incrível quente"),
            E("🎉", "festa", "parabéns comemorar"), E("🎊", "confete", "comemorar"), E("🏆", "troféu", "conquista vitória"),
            E("🥇", "medalha de ouro", "primeiro"), E("💯", "cem", "perfeito nota"),
        ]),
        new("Natureza e comida",
        [
            E("☀️", "sol", "dia calor"), E("🌤️", "sol com nuvens", ""), E("⛅", "nublado", ""), E("☁️", "nuvem", ""),
            E("🌧️", "chuva", "obra parada"), E("⛈️", "tempestade", "raio"), E("🌈", "arco-íris", ""), E("❄️", "neve", "frio"),
            E("🌙", "lua", "noite"), E("🌸", "flor", ""), E("🌻", "girassol", ""), E("🌹", "rosa", ""),
            E("🌱", "broto", "planta crescer"), E("🍀", "trevo", "sorte"), E("🐶", "cachorro", "pet"), E("🐱", "gato", "pet"),
            E("☕", "café", "pausa"), E("🍵", "chá", ""), E("🍕", "pizza", "almoço"), E("🍔", "hambúrguer", "almoço"),
            E("🍰", "bolo", "aniversário"), E("🍫", "chocolate", ""), E("🍎", "maçã", ""), E("🍌", "banana", ""),
            E("🍉", "melancia", ""), E("🥐", "croissant", "café da manhã"), E("🍺", "cerveja", "happy hour"),
            E("🍷", "vinho", ""), E("🥂", "brinde", "comemorar"), E("🍻", "brinde de cerveja", "happy hour"),
        ]),
    ];

    /// <summary>Todos os emojis, numa lista só (a busca procura em todas as categorias).</summary>
    public static IEnumerable<EmojiDoSeletor> Todos => Categorias.SelectMany(c => c.Itens);

    /// <summary>Minúsculas e sem acento: "Coração" e "coracao" são a mesma busca.</summary>
    public static string SemAcento(string texto)
    {
        var decomposto = texto.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposto.Length);
        foreach (var c in decomposto)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// Os emojis cujo nome ou palavras têm TODAS as palavras da busca (sem acento, em qualquer ordem). Busca vazia: nenhum
    /// (quem chama mostra a categoria). O nome vale mais que a palavra-chave: aparece antes.
    /// </summary>
    public static IReadOnlyList<EmojiDoSeletor> Buscar(string busca)
    {
        var termos = SemAcento(busca).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (termos.Length == 0) return [];

        return Todos
            .Select(e => (e, nome: SemAcento(e.Nome), tudo: SemAcento(e.Nome + " " + e.Palavras)))
            .Where(x => termos.All(t => x.tudo.Contains(t)))
            .OrderBy(x => termos.All(t => x.nome.Contains(t)) ? 0 : 1)
            .Select(x => x.e)
            .ToList();
    }
}
