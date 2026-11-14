namespace Verao.App.Tutoriais;

/// <summary>
/// O texto de cada tutorial, por tela, em passos que destacam os botões. É RASCUNHO do que o aplicativo faz
/// hoje: quem sabe como o escritório trabalha (o dono) revisa. Ao mudar o sentido de um texto, suba a <c>Versao</c> dele.
///
/// A tela é identificada pelo título da seção do menu (<c>NavSection.Title</c>). Só existem as
/// seções que a pessoa enxerga, então o tutorial de uma tela de administrador nunca aparece para
/// quem não administra.
///
/// O alvo de cada passo (ver <see cref="PassoDoTutorial"/>) é o texto que a pessoa vê no botão. Se alguém
/// renomear um botão, a prova <c>-- tutoriais</c> acusa: sem isso o destaque sumiria em silêncio.
/// </summary>
public static class Catalogo
{
    /// <summary>
    /// Liga os tutoriais no aplicativo. DESLIGADO por decisão do dono (14/11/2026): os textos ainda precisam de
    /// ajustes. Desligado, nenhuma tela abre guia sozinha e o botão "? Como usar esta tela" some; o código e o
    /// catálogo ficam intactos. Para religar, basta trocar para <c>true</c> (e subir a <c>Versao</c> dos que mudarem).
    /// A prova <c>-- tutoriais</c> liga por conta própria.
    /// </summary>
    public static bool Ligado { get; set; } = false;

    private static readonly Dictionary<string, Tutorial> PorTitulo = Montar();

    public static Tutorial? Da(string tituloDaSecao) =>
        PorTitulo.TryGetValue(tituloDaSecao, out var t) ? t : null;

    public static IEnumerable<Tutorial> Todos => PorTitulo.Values;

    private static PassoDoTutorial P(string alvo, string texto) => new(alvo, texto);

    private static Dictionary<string, Tutorial> Montar()
    {
        var lista = new (string Titulo, Tutorial T)[]
        {
            ("Projetos", new("projetos", 3, "Projetos",
                "Aqui ficam os trabalhos do escritório. Vou mostrar onde clicar.",
                [
                    P("botao:+ projeto", "“+ projeto” cria um projeto novo."),
                    P("botao:Ativos", "Ativos, Pausados, Concluídos e Arquivados: marque o que quer ver na lista."),
                    P("", "Clique num projeto para abrir a ficha. Ela abre grande, com abas à esquerda: Dados, Templates, Acompanhamento e Documentos."),
                    P("", "Em Dados, a pasta do projeto pode ser criada na hora ou ligada a uma pasta que já existe."),
                    P("", "Em Acompanhamento ficam os dados do cliente (vindos de Contatos), as reuniões numeradas, as propostas de layout enviadas e o e-mail mensal para copiar."),
                    P("", "Em Documentos você escolhe um modelo e ele abre já preenchido com o cliente e os dados do projeto."),
                ])),

            ("Tarefas", new("tarefas", 2, "Tarefas",
                "O quadro de tarefas, em colunas, como um quadro de cartões.",
                [
                    P("campo:+ nova tarefa", "Escreva aqui o nome e tecle Enter para criar um cartão. Duplo clique no cartão para editar."),
                    P("", "Arraste o cartão entre as colunas para mudar a etapa dele."),
                    P("", "O botão de play no cartão começa a contar o seu tempo naquela tarefa; o mesmo botão para a contagem."),
                    P("botao:Selecionar", "“Selecionar” marca vários cartões para apagar de uma vez."),
                    P("botao:+ coluna", "“+ coluna” cria uma etapa nova."),
                ])),

            ("Cronograma", new("cronograma", 2, "Cronograma",
                "A linha do tempo das tarefas do projeto.",
                [
                    P("", "As tarefas aparecem pelo início e pela duração que você deu a elas."),
                    P("botao:Semana", "Alterne entre Semana, Mês, Ano e Projeto inteiro para aproximar ou afastar."),
                    P("", "Uma tarefa que depende de outra empurra a cadeia quando atrasa."),
                ])),

            ("Templates", new("templates", 3, "Templates",
                "Listas de tarefas prontas, para não começar todo projeto do zero.",
                [
                    P("botao:+ template", "“+ template” cria um modelo com etapas, tarefas e itens de checklist."),
                    P("botao:+ fase", "“+ fase” cria um grupo de templates (Estudo, Anteprojeto, Executivo). Abra um template e escolha a fase dele na caixa do topo."),
                    P("", "No projeto, aba Templates, você marca quais fases o cliente contratou: só os templates das fases contratadas podem ser aplicados."),
                    P("", "Ao aplicar um template num projeto, as tarefas dele viram cartões no quadro."),
                    P("", "Fazer cada tarefa depender da anterior encadeia a lista na ordem em que está."),
                    P("botao:importar", "Dá para importar um CSV, ou um modelo do Verão, para aproveitar o que você já tem."),
                ])),

            ("Equipe", new("equipe", 2, "Equipe",
                "Quem executa o trabalho no escritório.",
                [
                    P("botao:+ integrante", "“+ integrante” cadastra uma pessoa; clique nela para ver e editar os dados."),
                    P("botao:convidar", "“convidar” cria um código para a pessoa entrar no escritório com a conta dela."),
                    P("", "Administrador pode dar ou tirar o acesso de administrador na ficha de cada pessoa."),
                    P("", "“Desligado” tira a pessoa das listas sem apagar o histórico de horas dela."),
                ])),

            ("Tempo", new("tempo", 3, "Tempo",
                "As horas de cada pessoa, por dia e por semana.",
                [
                    P("botao:Iniciar", "Escolha a tarefa e aperte Iniciar: o cronômetro conta até você parar. Também dá para começar pelo play do cartão, em Tarefas."),
                    P("nome:CampoMetaSemana", "Aqui você define a SUA meta da semana, direto na caixa. Ela só vale para esta semana e só aparece para você: não muda o seu salário."),
                    P("", "A meta sugerida é a jornada do dia vezes os dias de trabalho. Você pode subir até o que ficou devendo nas semanas anteriores do mês."),
                    P("", "A hora extra não é por semana: o banco de horas é mensal, e só no fim do mês as horas acima da meta do mês viram extra."),
                    P("botao:Semana", "Alterne entre Semana, Mês e Ano para ver as horas de cada período."),
                    P("", "Só administrador corrige início e fim de uma hora. Quem precisa corrigir pede em Solicitações."),
                    P("", "Cada pessoa vê as próprias horas; o administrador vê as de todos."),
                ])),

            ("Solicitações", new("solicitacoes", 2, "Solicitações",
                "Pedidos de correção de horário: quem pede e quem decide.",
                [
                    P("", "Quem errou um horário pede a correção; o pedido mostra o horário que tinha e o que a pessoa quer."),
                    P("botao:Aprovar", "O administrador aprova ou recusa. Enquanto isso, a hora continua como estava."),
                    P("", "Aprovar aplica o novo horário na hora; recusar mantém o original."),
                ])),

            ("Briefing", new("briefing", 2, "Briefing",
                "O formulário que o cliente preenche, com a cara do escritório.",
                [
                    P("botao:+ nova pergunta", "“+ nova pergunta” e “+ opção” montam o formulário; dá para mostrar uma pergunta só sob uma condição."),
                    P("", "Algumas respostas geram a temperatura do lead (quão perto o cliente está de fechar)."),
                    P("", "Cores, cabeçalho e endereço mudam como o formulário aparece para o cliente final."),
                    P("", "As respostas chegam sozinhas em Acompanhamento, como leads."),
                ])),

            ("Acompanhamento", new("acompanhamento", 2, "Acompanhamento",
                "Cada pessoa que respondeu o Briefing, num quadro de etapas.",
                [
                    P("", "Arraste o cartão do cliente entre as colunas: isso muda a etapa dele no funil."),
                    P("", "A temperatura mostra o quão quente o lead está. Ela é calculada pelas respostas, mas você pode definir à mão (e voltar ao cálculo automático)."),
                    P("botao:Criar projeto com este nome", "“Criar projeto com este nome” transforma o lead num projeto e copia os arquivos recebidos para a pasta dele."),
                    P("", "“+ etapa” cria uma coluna nova; duplo clique no nome da coluna para renomear."),
                ])),

            ("Custos Fixo", new("custo-fixo", 2, "Custo Fixo",
                "O custo para alçar voo em qualquer projeto, já com a margem aplicada.",
                [
                    P("", "1. Custos fixos: o que o escritório gasta por mês, mesmo sem projeto."),
                    P("", "2. Equipe: o ritmo de cada pessoa (horas por dia, dias, produtividade) e quanto ela custa."),
                    P("", "3. Pedágio: as horas que todo projeto consome antes de render, valorizadas pela hora do escritório."),
                    P("", "O markup multiplica o custo seco e dá o Piso de Venda."),
                ])),

            ("Salário", new("salario", 2, "Salário",
                "Quanto você tem a receber desde o último pagamento.",
                [
                    P("", "O valor vem das horas que você registrou, vezes o valor da sua hora. A hora extra só entra quando o mês fecha."),
                    P("", "“Sua chave PIX” guarda onde você recebe; o administrador usa para pagar."),
                    P("botao:Pagar só uma parte", "O administrador registra o pagamento (inteiro ou só uma parte) e a contagem recomeça."),
                ])),

            ("Precificação", new("precificacao", 2, "Precificação",
                "O fator m²/hora de cada tipo de projeto, que alimenta a estimativa do Briefing.",
                [
                    P("botao:+ tipo de projeto", "Cada tipo de projeto tem um fator de metros quadrados por hora."),
                    P("botao:recalcular preços", "Recalcular preços usa o Piso de Venda do Custo Fixo para atualizar o preço por m²."),
                    P("", "A estimativa que o cliente vê no Briefing sai daqui."),
                ])),

            ("Entradas/Saídas", new("entradas-saidas", 2, "Entradas/Saídas",
                "O fluxo de caixa do escritório.",
                [
                    P("", "Lançamentos chegam pelo WhatsApp (marcados como “Lido do WhatsApp”) ou você digita aqui mesmo."),
                    P("", "Cada lançamento pode ser entrada, saída, ou uma delas prevista."),
                    P("botao:Categorias", "Categorias organizam e colorem; o gráfico mostra o fluxo de caixa por dia."),
                    P("botao:Atualizar", "“Atualizar” busca lançamentos novos agora, sem esperar."),
                ])),

            ("Contatos", new("contatos", 2, "Contatos",
                "Clientes, fornecedores e colaboradores.",
                [
                    P("botao:+ contato", "“+ contato” cadastra; a busca acha por nome, e-mail, cidade, bairro, documento ou telefone."),
                    P("botao:Clientes", "Use os filtros Clientes, Fornecedores e Colaboradores para separar a lista."),
                    P("botao:Importar planilha", "“Importar planilha” traz vários de uma vez."),
                ])),

            ("Documentos", new("documentos", 3, "Documentos",
                "Contrato, proposta, recibo e memorial de partida, gerados a partir dos dados do projeto.",
                [
                    P("", "Escolha um modelo e um projeto: o cliente e os campos do modelo (nome do cliente, valor, datas) entram sozinhos. Também dá para começar pela aba Documentos, dentro do projeto."),
                    P("botao:Gerar documento (.docx)", "“Gerar documento” cria o arquivo preenchido, na pasta do projeto."),
                    P("botao:Editar aqui", "“Editar aqui” abre o modelo num editor dentro do Verão (só administrador). No painel Campos, você insere dados do cliente, do escritório, do projeto, da data, de qualquer pessoa ou contato; e “Salvar como modelo” guarda uma versão nova."),
                    P("botao:Abrir .docx para editar", "“Abrir .docx para editar” serve para qualquer pessoa: abre um arquivo do seu computador e exporta uma cópia editada."),
                    P("", "“Gerados” guarda o que já foi feito; “Abrir pasta” mostra onde o arquivo ficou."),
                ])),

            ("Arquivos", new("arquivos", 2, "Arquivos",
                "Os arquivos das pastas de projetos, sem sair do Verão.",
                [
                    P("botao:Escolher pasta", "“Escolher pasta” aponta a pasta onde ficam os seus projetos neste computador."),
                    P("", "A escolha vale só para este computador: cada pessoa aponta a sua."),
                ])),

            ("Configurações", new("configuracoes", 2, "Configurações",
                "Dados do escritório e da sua conta, e o jeito do Verão na sua tela.",
                [
                    P("", "Os dados do escritório (nome, CNPJ, endereço) entram nos documentos que o Verão gera."),
                    P("botao:Seguir o relógio", "Aparência muda o tema: seguir o relógio, ou travar em manhã, tarde, anoitecer ou noite."),
                    P("botao:Tocar sons", "Os sons do Verão podem ser desligados aqui."),
                    P("botao:Mostrar o contador", "“Contador de dinheiro” mostra ou esconde o contador na tela."),
                ])),

            ("Sugestões", new("sugestoes", 2, "Sugestões",
                "Ideias de todo mundo que usa o Verão: escreva a sua e vote nas dos outros.",
                [
                    P("botao:Enviar sugestão", "“Enviar sugestão” registra o que o Verão podia ter. É anônima: não escreva nomes de clientes."),
                    P("botao:Mais votadas", "Curti e Não curti mostram o que mais interessa; ordene por Mais votadas ou Mais recentes."),
                ])),
        };

        return lista.ToDictionary(x => x.Titulo, x => x.T);
    }
}
