namespace Verao.App.Tutoriais;

/// <summary>
/// O texto de cada tutorial, por tela. É RASCUNHO do que o aplicativo faz hoje: quem sabe como o
/// escritório trabalha (o dono) revisa. Ao mudar o sentido de um texto, suba a <c>Versao</c> dele.
///
/// A tela é identificada pelo título da seção do menu (<c>NavSection.Title</c>). Só existem as
/// seções que a pessoa enxerga, então o tutorial de uma tela de administrador nunca aparece para
/// quem não administra.
/// </summary>
public static class Catalogo
{
    private static readonly Dictionary<string, Tutorial> PorTitulo = Montar();

    public static Tutorial? Da(string tituloDaSecao) =>
        PorTitulo.TryGetValue(tituloDaSecao, out var t) ? t : null;

    public static IEnumerable<Tutorial> Todos => PorTitulo.Values;

    private static Dictionary<string, Tutorial> Montar()
    {
        var lista = new (string Titulo, Tutorial T)[]
        {
            ("Projetos", new("projetos", 2, "Projetos",
                "Aqui ficam os trabalhos do escritório. Clique num projeto para abrir a ficha dele.",
                [
                    "“+ projeto” cria um projeto novo. Use Ativos, Pausados, Concluídos e Arquivados para ver só o que importa agora.",
                    "A ficha abre grande, com abas à esquerda: Dados (nome, cliente, datas, pasta), Templates e Acompanhamento.",
                    "Em Dados, a pasta do projeto pode ser criada na hora ou ligada a uma pasta que já existe.",
                    "Em Acompanhamento ficam os dados do cliente (vindos de Contatos), as reuniões numeradas, as propostas de layout enviadas e o e-mail mensal para copiar.",
                ])),

            ("Tarefas", new("tarefas", 1, "Tarefas",
                "O quadro de tarefas, em colunas, como um quadro de cartões.",
                [
                    "“+ nova tarefa” cria um cartão; duplo clique no cartão para editar.",
                    "Arraste o cartão entre as colunas para mudar a etapa dele.",
                    "O botão de play no cartão começa a contar o seu tempo naquela tarefa; o mesmo botão para a contagem.",
                    "“Selecionar” marca vários cartões para apagar de uma vez. “+ coluna” cria uma etapa nova.",
                ])),

            ("Cronograma", new("cronograma", 1, "Cronograma",
                "A linha do tempo das tarefas do projeto.",
                [
                    "As tarefas aparecem pelo início e pela duração que você deu a elas.",
                    "Alterne entre Semana, Mês e Projeto inteiro para aproximar ou afastar.",
                    "Uma tarefa que depende de outra empurra a cadeia quando atrasa.",
                ])),

            ("Templates", new("templates", 2, "Templates",
                "Listas de tarefas prontas, para não começar todo projeto do zero.",
                [
                    "“+ template” cria um modelo com etapas, tarefas e itens de checklist.",
                    "“+ fase” cria um grupo de templates (Estudo, Anteprojeto, Executivo). Abra um template e escolha a fase dele na caixa do topo.",
                    "No projeto, aba Templates, você marca quais fases o cliente contratou: só os templates das fases contratadas podem ser aplicados.",
                    "Ao aplicar um template num projeto, as tarefas dele viram cartões no quadro.",
                    "Fazer cada tarefa depender da anterior encadeia a lista na ordem em que está.",
                    "Dá para importar um CSV, ou um modelo do Verão, para aproveitar o que você já tem.",
                ])),

            ("Equipe", new("equipe", 1, "Equipe",
                "Quem executa o trabalho no escritório.",
                [
                    "“+ integrante” cadastra uma pessoa; clique nela para ver e editar os dados.",
                    "“Gerar convite” cria um código para a pessoa entrar no escritório com a conta dela.",
                    "Administrador pode dar ou tirar o acesso de administrador na ficha de cada pessoa.",
                    "“Desligado” tira a pessoa das listas sem apagar o histórico de horas dela.",
                ])),

            ("Tempo", new("tempo", 2, "Tempo",
                "As horas de cada pessoa, por dia e por semana.",
                [
                    "O cronômetro começa no cartão da tarefa, em Tarefas, e conta até você parar.",
                    "Em “Horas da semana” você define a sua meta da semana, direto na caixa. Ela só vale para esta semana e só aparece para você: não muda o seu salário.",
                    "A meta sugerida é a jornada do dia vezes os dias de trabalho. Você pode subir até o que ficou devendo nas semanas anteriores do mês.",
                    "A hora extra não é por semana: o banco de horas é mensal, e só no fim do mês as horas acima da meta do mês viram extra.",
                    "Só administrador corrige início e fim de uma hora. Quem precisa corrigir pede em Solicitações.",
                    "Cada pessoa vê as próprias horas; o administrador vê as de todos.",
                ])),

            ("Solicitações", new("solicitacoes", 1, "Solicitações",
                "Pedidos de correção de horário: quem pede e quem decide.",
                [
                    "Quem errou um horário pede a correção; o pedido mostra o horário que tinha e o que a pessoa quer.",
                    "O administrador aprova ou recusa. Enquanto isso, a hora continua como estava.",
                    "Aprovar aplica o novo horário na hora; recusar mantém o original.",
                ])),

            ("Briefing", new("briefing", 1, "Briefing",
                "O formulário que o cliente preenche, com a cara do escritório.",
                [
                    "“+ nova pergunta” e “+ opção” montam o formulário; dá para mostrar uma pergunta só sob uma condição.",
                    "Algumas respostas geram a temperatura do lead (quão perto o cliente está de fechar).",
                    "Cores, cabeçalho e endereço mudam como o formulário aparece para o cliente final.",
                    "As respostas chegam sozinhas em Acompanhamento, como leads.",
                ])),

            ("Acompanhamento", new("acompanhamento", 1, "Acompanhamento",
                "Cada pessoa que respondeu o Briefing, num quadro de etapas.",
                [
                    "Arraste o cartão do cliente entre as colunas: isso muda a etapa dele no funil.",
                    "A temperatura mostra o quão quente o lead está. Ela é calculada pelas respostas, mas você pode definir à mão (e voltar ao cálculo automático).",
                    "“Criar projeto com este nome” transforma o lead num projeto e copia os arquivos recebidos para a pasta dele.",
                    "“+ etapa” cria uma coluna nova; duplo clique no nome da coluna para renomear.",
                ])),

            ("Custos Fixo", new("custo-fixo", 1, "Custo Fixo",
                "O custo para alçar voo em qualquer projeto, já com a margem aplicada.",
                [
                    "1. Custos fixos: o que o escritório gasta por mês, mesmo sem projeto.",
                    "2. Equipe: o ritmo de cada pessoa (horas por dia, dias, produtividade) e quanto ela custa.",
                    "3. Pedágio: as horas que todo projeto consome antes de render, valorizadas pela hora do escritório.",
                    "O markup multiplica o custo seco e dá o Piso de Venda.",
                ])),

            ("Salário", new("salario", 1, "Salário",
                "Quanto você tem a receber desde o último pagamento.",
                [
                    "O valor vem das horas que você registrou, vezes o valor da sua hora.",
                    "“Sua chave PIX” guarda onde você recebe; o administrador usa para pagar.",
                    "O administrador registra o pagamento (inteiro ou só uma parte) e a contagem recomeça.",
                ])),

            ("Precificação", new("precificacao", 1, "Precificação",
                "O fator m²/hora de cada tipo de projeto, que alimenta a estimativa do Briefing.",
                [
                    "Cada tipo de projeto tem um fator de metros quadrados por hora.",
                    "Recalcular preços usa o Piso de Venda do Custo Fixo para atualizar o preço por m².",
                    "A estimativa que o cliente vê no Briefing sai daqui.",
                ])),

            ("Entradas/Saídas", new("entradas-saidas", 1, "Entradas/Saídas",
                "O fluxo de caixa do escritório.",
                [
                    "Lançamentos chegam pelo WhatsApp (marcados como “Lido do WhatsApp”) ou você digita aqui mesmo.",
                    "Cada lançamento pode ser entrada, saída, ou uma delas prevista.",
                    "Categorias organizam e colorem; o gráfico mostra o fluxo de caixa por dia.",
                    "“Atualizar” busca lançamentos novos agora, sem esperar.",
                ])),

            ("Contatos", new("contatos", 1, "Contatos",
                "Clientes, fornecedores e colaboradores.",
                [
                    "“+ contato” cadastra; a busca acha por nome, e-mail, cidade, bairro, documento ou telefone.",
                    "Use os filtros Clientes, Fornecedores e Colaboradores para separar a lista.",
                    "“Importar planilha” traz vários de uma vez.",
                ])),

            ("Documentos", new("documentos", 2, "Documentos",
                "Contrato, proposta, recibo e memorial de partida, gerados a partir dos dados do projeto.",
                [
                    "Escolha um modelo e um cliente; “Gerar documento” cria o arquivo preenchido.",
                    "Os campos do modelo (nome do cliente, valor, datas) são preenchidos sozinhos.",
                    "“Editar aqui” abre o modelo num editor dentro do Verão (só administrador). Dá para mudar qualquer coisa do texto, como no Word.",
                    "No editor, o painel Campos insere dados do cliente, do escritório, do projeto, da data, de qualquer pessoa da equipe ou de qualquer contato do cadastro. Também dá para criar um campo que se digita ao gerar.",
                    "“Abrir .docx para editar” serve para qualquer pessoa: abre um arquivo do seu computador e exporta uma cópia editada.",
                    "“Gerados” guarda o que já foi feito; “Abrir pasta” mostra onde o arquivo ficou.",
                ])),

            ("Arquivos", new("arquivos", 1, "Arquivos",
                "Os arquivos das pastas de projetos, sem sair do Verão.",
                [
                    "“Escolher pasta” aponta a pasta onde ficam os seus projetos neste computador.",
                    "A escolha vale só para este computador: cada pessoa aponta a sua.",
                ])),

            ("Configurações", new("configuracoes", 1, "Configurações",
                "Dados do escritório e da sua conta, e o jeito do Verão na sua tela.",
                [
                    "Os dados do escritório (nome, CNPJ, endereço) entram nos documentos que o Verão gera.",
                    "Aparência muda o tema (manhã, anoitecer, noite).",
                    "“Contador de dinheiro” mostra ou esconde o contador na tela.",
                ])),

            ("Sugestões", new("sugestoes", 1, "Sugestões",
                "Ideias de todo mundo que usa o Verão: escreva a sua e vote nas dos outros.",
                [
                    "“Enviar sugestão” registra o que o Verão podia ter.",
                    "Curti e Não curti mostram o que mais interessa; ordene por Mais votadas ou Mais recentes.",
                ])),
        };

        return lista.ToDictionary(x => x.Titulo, x => x.T);
    }
}
