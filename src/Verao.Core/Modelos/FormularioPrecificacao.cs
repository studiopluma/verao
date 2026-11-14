namespace Verao.Core.Modelos;

/// <summary>
/// A configuração do formulário público de precificação — o que o
/// escritório monta aqui dentro e o site do escritório vai ler para desenhar
/// a página que o cliente final preenche. Uma linha só por escritório,
/// gravada como JSON na tabela de configuração genérica (chave
/// "precificacao.formulario") — pequena o bastante para não precisar de
/// tabelas próprias.
///
/// O catálogo de tipos de projeto (as regras de preço em si) mora à parte,
/// em <see cref="TipoProjeto"/> — é o mesmo catálogo do Financeiro, para não
/// existir duas listas dizendo coisas diferentes.
/// </summary>
public sealed class FormularioPrecificacao
{
    public string Titulo { get; set; } = "Estúdio Pluma";
    public string Descricao { get; set; } = "Preencha os dados abaixo para receber uma estimativa de valor.";

    // Quais campos de contato aparecem no topo do formulário público.
    public bool ClienteNome { get; set; } = true;
    public bool ClienteEmail { get; set; } = true;
    public bool ClienteTelefone { get; set; } = true;
    public bool ClienteEndereco { get; set; } = true;

    /// <summary>Se os campos de contato marcados acima são de preenchimento
    /// obrigatório — um só interruptor pra seção inteira, não campo a
    /// campo. A validação de bloquear o envio sem responder fica pro módulo
    /// de publicação do formulário, que ainda não existe.</summary>
    public bool ClienteObrigatorio { get; set; }

    public TemaFormulario Tema { get; set; } = new();

    /// <summary>As perguntas e blocos do formulário, na ordem em que
    /// aparecem para o cliente final.</summary>
    public List<BlocoFormulario> Blocos { get; set; } = [];

    public PublicacaoFormulario Publicacao { get; set; } = new();
}

/// <summary>Onde e como o formulário público fica no ar. Dois jeitos de
/// hospedar, porque nem todo escritório quer (ou pode) mexer no DNS do
/// próprio domínio:
///
///   PadraoEstudio  — endereço pronto sob o domínio do Studio Pluma,
///                    ex.: manuperim.form.studiopluma.org. Não exige nada
///                    do escritório: o Subdominio é só o pedaço escolhido
///                    por eles, o resto o Verão já sabe.
///
///   DominioProprio — o escritório usa o domínio que já tem
///                    (orcamento.escritoriomanu.com.br), apontando um
///                    CNAME para a mesma hospedagem do Verão. Pede um
///                    passo a mais do lado deles (mexer no DNS), mas o
///                    endereço final é da marca do escritório, não do
///                    Studio Pluma.
///
/// Os dois caem no mesmo site multi-tenant (uma hospedagem só, servindo
/// qualquer domínio apontado para ela) — a diferença é só de quem é o
/// domínio, não de infraestrutura. Ver `verao-publicacao-briefing.md`.</summary>
public sealed class PublicacaoFormulario
{
    public ModoDominioPublicacao Modo { get; set; } = ModoDominioPublicacao.PadraoEstudio;

    /// <summary>Só em <see cref="ModoDominioPublicacao.PadraoEstudio"/>: a
    /// parte antes do domínio fixo do Studio Pluma (ex.: "manuperim", para
    /// manuperim.form.studiopluma.org).</summary>
    public string Subdominio { get; set; } = "";

    /// <summary>Só em <see cref="ModoDominioPublicacao.DominioProprio"/>: o
    /// endereço completo que o escritório já possui e vai apontar via CNAME
    /// (ex.: "orcamento.escritoriomanu.com.br").</summary>
    public string DominioProprio { get; set; } = "";

    /// <summary>Se o formulário está no ar de verdade. Falso enquanto o
    /// escritório ainda está montando as perguntas — o link não resolve
    /// (ou resolve com um aviso de "formulário ainda não publicado") até
    /// isto virar verdadeiro.</summary>
    public bool Publicado { get; set; }
}

public enum ModoDominioPublicacao
{
    PadraoEstudio,
    DominioProprio
}

/// <summary>Cor de destaque, cor de fundo, tipografia dos títulos e o quanto
/// os cantos são arredondados — sem precisar editar HTML ou CSS.</summary>
public sealed class TemaFormulario
{
    public string CorPrimaria { get; set; } = "#B5533C";
    public string CorFundo { get; set; } = "#FBF9F4";
    public string CorTexto { get; set; } = "#2B2621";

    /// <summary>Em pixels — 0 é quadrado, quanto maior mais arredondado.</summary>
    public int Raio { get; set; } = 10;

    /// <summary>Serifada para os títulos, ou a mesma fonte do resto do formulário.</summary>
    public bool FonteSerifada { get; set; } = true;
}

/// <summary>Os tipos de bloco que o formulário público sabe desenhar.</summary>
public enum TipoBloco
{
    SelecionarTipoDeProjeto,
    TipoDeObra,
    TamanhoDoProjeto,
    RespostaCurta,
    RespostaLonga,

    /// <summary>"Caixa de seleção" — por trás é rádio: marcar uma desmarca
    /// as outras, porque só existe uma resposta guardada.</summary>
    MultiplaEscolha,

    /// <summary>Idem <see cref="MultiplaEscolha"/>, com imagem em cada
    /// opção (grade de blocos quadrados na prévia/formulário final).</summary>
    MultiplaEscolhaComImagem,
    UploadDeArquivo,

    /// <summary>Igual a <see cref="MultiplaEscolha"/> (mesma lista de
    /// <see cref="BlocoFormulario.Opcoes"/>), só que aparece pro cliente
    /// final como lista suspensa em vez de caixas de seleção — para quando
    /// a lista de opções é longa e não vale a pena ocupar tanto espaço.</summary>
    ListaSuspensa,

    /// <summary>"Caixa de seleção múltipla" — ao contrário de
    /// <see cref="MultiplaEscolha"/>, marcar uma opção não desmarca as
    /// outras: guarda quantas respostas a pessoa quiser marcar. Por isso não
    /// serve de condição de outra pergunta (não tem "uma resposta" única
    /// pra comparar).</summary>
    CaixaSelecaoMultipla,

    /// <summary>Idem <see cref="CaixaSelecaoMultipla"/>, com imagem em cada
    /// opção.</summary>
    CaixaSelecaoMultiplaComImagem
}

/// <summary>Uma pergunta ou bloco do formulário. Nem todo campo se aplica a
/// todo <see cref="Tipo"/> — ver os comentários de cada um.</summary>
public sealed class BlocoFormulario
{
    public string Id { get; set; } = Guid.NewGuid().ToString("n");
    public TipoBloco Tipo { get; set; } = TipoBloco.RespostaCurta;
    public string Rotulo { get; set; } = "";

    /// <summary>Se a resposta é obrigatória — a prévia e o formulário final
    /// marcam a pergunta com um indicador; a validação de verdade (impedir o
    /// envio sem responder) fica pro módulo de publicação do formulário.</summary>
    public bool Obrigatorio { get; set; }

    /// <summary>Só em <see cref="TipoBloco.SelecionarTipoDeProjeto"/>: quais
    /// tipos de <see cref="TipoProjeto"/> entram na lista. Vazio = todos.</summary>
    public List<Guid> IncluirTipoIds { get; set; } = [];

    /// <summary>Opções de <see cref="TipoBloco.TipoDeObra"/>,
    /// <see cref="TipoBloco.MultiplaEscolha"/>,
    /// <see cref="TipoBloco.MultiplaEscolhaComImagem"/> e
    /// <see cref="TipoBloco.ListaSuspensa"/>.</summary>
    public List<OpcaoBloco> Opcoes { get; set; } = [];

    /// <summary>
    /// Só faz sentido para perguntas com opções de verdade (as mesmas de
    /// <see cref="Opcoes"/>) — dados do cliente, tipo de projeto, tamanho do
    /// projeto e upload de arquivo nunca geram flag, porque não têm uma
    /// resposta marcável fixa. Quando ligado, cada <see cref="OpcaoBloco"/>
    /// ganha uma temperatura (<see cref="OpcaoBloco.TemperaturaValor"/>): a
    /// resposta que o lead marcar entra na média que decide a temperatura
    /// dele no Acompanhamento — ver <see cref="TemperaturaLead"/>.
    /// </summary>
    public bool GeraFlag { get; set; }

    /// <summary>Se preenchido, este bloco só aparece para o cliente final
    /// quando a opção de <see cref="CondicaoOpcaoId"/>, dentro do bloco de
    /// <see cref="CondicaoBlocoId"/>, estiver marcada. Os dois nulos (o caso
    /// normal) quer dizer "sempre aparece". Só faz sentido apontar para um
    /// bloco anterior na lista, e um bloco com opções de verdade — ver
    /// <see cref="TipoBloco.TipoDeObra"/>, <see cref="TipoBloco.MultiplaEscolha"/>
    /// e <see cref="TipoBloco.MultiplaEscolhaComImagem"/>.</summary>
    public string? CondicaoBlocoId { get; set; }
    public string? CondicaoOpcaoId { get; set; }

    /// <summary>Só em <see cref="TipoBloco.UploadDeArquivo"/>: o nome da
    /// subpasta que a pasta do projeto ganha para os arquivos que chegarem
    /// por esta pergunta — ex. "Plantas", "Documentos do terreno". Mostrado
    /// junto da pergunta no formulário público, para o cliente final saber
    /// que tipo de arquivo esperar ali.</summary>
    public string SubpastaUpload { get; set; } = "";
}

/// <summary>Uma opção dentro de um bloco de múltipla escolha.</summary>
public sealed class OpcaoBloco
{
    public string Id { get; set; } = Guid.NewGuid().ToString("n");
    public string Rotulo { get; set; } = "";

    /// <summary>Só em "Tipo de obra": ajusta o preço final por este fator
    /// (1 = preço cheio, 0.6 = 40% de desconto, e assim por diante).</summary>
    public double Multiplicador { get; set; } = 1;

    /// <summary>Só em "Múltipla escolha com imagem": caminho do arquivo de
    /// imagem enviado pelo escritório.</summary>
    public string Imagem { get; set; } = "";

    /// <summary>
    /// A temperatura que esta resposta indica, só quando
    /// <see cref="BlocoFormulario.GeraFlag"/> está ligado no bloco dono — um
    /// dos valores de <see cref="TemperaturaLead.Niveis"/> (1 a 5). Nulo
    /// enquanto o administrador não escolheu nenhum: uma opção sem
    /// temperatura marcada não entra na média de ninguém.
    /// </summary>
    public int? TemperaturaValor { get; set; }
}
