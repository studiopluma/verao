# Verão — Gestão de Escritório de Arquitetura

Aplicativo desktop para Windows. .NET 10 + Avalonia UI.

## Usar no dia a dia

Gere o executável e o atalho uma vez:

```powershell
cd C:\Dev\GEA
.\publicar.ps1 -Atalho
```

Depois é só abrir pelo atalho `Verão` na área de trabalho, como qualquer programa.
Repita o comando sempre que quiser levar as mudanças novas para o atalho.

O executável fica em `publicado\Verao.exe` e é um arquivo único: roda em qualquer
Windows, sem instalar nada antes. São cerca de 100 MB porque o .NET vai dentro
dele — isso é espaço em disco, não memória; em uso o aplicativo continua leve.

Se preferir um arquivo pequeno e não se importar de exigir o .NET 10 instalado:

```powershell
.\publicar.ps1 -Leve -Atalho     # cerca de 30 MB
```

## Desenvolver

Durante o desenvolvimento, rode direto — é bem mais rápido que publicar:

```powershell
dotnet run --project src\Verao.App
```

## Estrutura

```
Verao.slnx              Arquivo da solução — lista os projetos
publicar.ps1          Gera o Verao.exe e o atalho
src/
  Verao.App/            Interface. Tudo que aparece na tela.
    Views/            Telas em XAML (o desenho)
    ViewModels/       Lógica de cada tela (o comportamento)
    Themes/           Estilos visuais compartilhados
    Assets/           Ícone do aplicativo e a fonte Poppins embutida
  Verao.Core/           Modelos e regras. Não conhece a tela nem o banco.
  Verao.Data/           SQLite: esquema, migrações e repositório.
```

## Onde ficam os dados

**Os dados moram no servidor**, num escritório que só quem foi convidado
enxerga. Cada máquina guarda um espelho local em
`%APPDATA%\Verao\espelho-<escritório>.db` — é dele que o aplicativo lê, o que
mantém a tela instantânea. Toda alteração é anotada por gatilhos do próprio
banco e enviada ao servidor; ao abrir, o espelho é refeito a partir dele.

Cada escritório tem o seu arquivo: trocar de conta na mesma máquina não
mistura dados.

A sessão fica guardada em `%APPDATA%\Verao\sessao.dat`, cifrada pela proteção
do Windows e amarrada à sua conta de usuário — copiar o arquivo para outro
computador não adianta.

O banco de antes do login, `%APPDATA%\Verao\gea.db`, continua intacto. Ele é
lido uma única vez, quando você cria o escritório, para trazer o que já
existia. Ver `Verao.Data/Servidor/Importacao.cs`.

As regras que decidem quem vê o quê estão em `servidor/` e rodam no banco,
não no aplicativo. A chave que o `Verao.exe` carrega é pública por natureza.

## Estado atual — v0.4

**Módulo de Projetos — funcional.**

- Grade de cartões com código, cliente, situação, progresso das tarefas e entrega
- Criar, editar e excluir; excluir um projeto não apaga as tarefas dele
- Situação em Ativo, Pausado, Concluído ou Arquivado
- Arquivados somem das listas e do filtro, mas continuam no banco
- Entrega vencida destaca o cartão em terracota

**Módulo de Tarefas — funcional.**

Quadro:

- Filtro por projeto; tarefa criada com o quadro filtrado já nasce naquele projeto
- Colunas dividem a largura da janela; a janela recusa larguras que cortariam alguma
- Arrastar cartões entre colunas, com cópia do cartão presa ao ponteiro
- Criar coluna, renomear com duplo clique, apagar com confirmação
- Criar tarefa digitando no rodapé da coluna e pressionando Enter
- Botão direito no cartão: editar ou excluir
- Prazo vencido pinta o cartão inteiro de terracota, em qualquer coluna

Painel de edição (clique no cartão):

- Título, descrição e prioridade
- Projeto e responsável com busca; quem não existe pode ser cadastrado ali mesmo
- Início planejado, duração em dias úteis e a tarefa que precisa terminar antes
- Prazo somente leitura, vindo do cronograma
- Checklist com marcar, editar, reordenar arrastando, adicionar e remover
- Sem botão salvar: cada campo grava ao sair dele
- Fecha com Esc, com o X ou clicando fora

**Módulo de Contatos — funcional.**

- Lista compacta e só de leitura, com nome, telefone e papel lado a lado
- Clicar na linha abre a ficha do contato, com todos os campos editáveis;
  não há painel lateral aqui, a ficha ocupa a tela e Esc volta para a lista
- Pessoa física ou jurídica, com o rótulo do nome e do documento mudando junto
- CPF e CNPJ conferidos pelos dígitos verificadores; o campo é marcado quando
  não fecha, mas nada é bloqueado
- Documento, telefone e CEP guardados só com dígitos e pontuados ao mostrar,
  para a busca funcionar com ou sem pontuação
- Busca por nome, e-mail, cidade, bairro, documento ou telefone
- Filtro por papel: cliente, fornecedor ou colaborador

**Módulo de Equipe — funcional.**

- Mesmo formato de Contatos: lista compacta e ficha completa ao clicar
- Cargo ou função em texto livre, sem lista fechada
- Integrante desligado some das listas de escolha, mas continua na tela e no
  histórico das tarefas
- Excluir um integrante não apaga as tarefas dele, apenas as deixa sem responsável

**Módulo de Cronograma — funcional.**

- Um projeto por vez: correntes de projetos diferentes não se comparam
- Uma barra por tarefa, posicionada por início e duração em **dias úteis**
- Período visível em semana, mês, ano ou projeto inteiro, com botões para
  andar no tempo; o recorte cabe na tela, sem rolagem lateral
- Arrastar a ponta direita muda a duração e reorganiza a cadeia
- Arrastar a ponta esquerda muda só o começo, abrindo folga com a tarefa
  anterior sem mexer em nada que venha depois
- Arrastar o corpo da barra move a tarefa, e a cadeia anda junto
- Botão direito na barra: editar ou excluir; o painel de edição é o mesmo
  do quadro e abre ali mesmo
- A barra é preenchida conforme o checklist da tarefa vai sendo marcado
- Sábado, domingo e dias marcados como folga aparecem hachurados e não contam
- Botão direito num dia da régua marca ou desmarca dia sem trabalho; o
  cronograma inteiro se reorganiza na hora
- Setas com cotovelo ligam cada tarefa às que dependem dela; duas tarefas
  dependentes da mesma anterior geram duas setas
- Filtro por projeto

**O cronograma acompanha o andamento real, não só o plano:**

- Tarefa que passou do fim previsto e não foi concluída empurra toda a cadeia
  seguinte, dia após dia, até ser concluída
- Tarefa concluída antes do previsto puxa a cadeia de volta
- A data usada para a corrente é a de conclusão real, quando existe

**O prazo da tarefa é calculado, não guardado.** Ele é a data de fim que sai
do cronograma — início mais duração, seguindo a cadeia — e é recalculado toda
vez que o quadro, o cronograma ou o painel são montados. Não existe uma cópia
no banco esperando ser atualizada: tarefa que atrasa empurra a corrente, e as
três telas passam a dizer a mesma coisa no mesmo instante, sem ninguém gravar
nada.

**Trabalho em equipe — funcional.**

- **Todas** as telas se atualizam em segundos — projetos, tarefas, contatos,
  equipe e cronograma. O servidor avisa assim que algo muda, por uma conexão
  aberta. Medido, meio segundo até o aviso e pouco mais de um
  segundo até a tela do colega estar refeita
- Um ciclo de cinco minutos continua rodando por baixo, como rede de segurança:
  conexão caída não avisa que caiu
- Ficha aberta por alguém trava para os outros, com o nome de quem está nela.
  A trava vence sozinha em 90 segundos se o aplicativo fechar ou a máquina
  hibernar — trava que não vence prende a tarefa para sempre
- Baixa só o que mudou, não o banco inteiro; exclusão feita por um colega some
  da sua tela, porque o servidor guarda rastro do que foi apagado
- Enquanto você está com uma ficha aberta, a tela não é refeita — o que chegou
  já está no banco local e aparece assim que você fecha
- O que não conseguiu subir fica na fila e não é atropelado pelo servidor
- Sem internet, o aplicativo **para de aceitar alterações**: uma janela cobre a
  tela e só sai quando a conexão voltar. Não há botão de "continuar assim
  mesmo" — o Verão trabalha direto no escritório compartilhado, e deixar editar
  offline seria deixar a pessoa produzir o que a equipe não vai ver
- A queda só bloqueia depois de oito segundos: Wi-Fi oscila o tempo todo, e
  travar a cada piscada seria pior que o problema
- A barra de título continua viva enquanto está bloqueado: fechar o aplicativo
  tem de funcionar sempre, inclusive nessa hora

**Módulo de Templates — funcional.**

- Listas de tarefas prontas, com etapa, duração, dependência, prioridade e o
  checklist de cada tarefa
- As etapas se dobram e o nome delas se corrige ali mesmo: renomear uma etapa
  muda todas as tarefas dela de uma vez, que é o conserto de quem importou um
  CSV com o nome errado
- Importa o CSV de `Etapa;Tarefa;Item do Checklist` que o escritório já usava,
  descobrindo sozinho a codificação do arquivo
- Exporta e importa o formato próprio em JSON, para mandar um template a outro
  escritório: a corrente viaja pela posição da tarefa, não pelo identificador
- Duas visões do mesmo template: lista, onde se escreve, e cronograma, que é o
  mesmo gráfico da tela de Cronograma — mesmas barras, mesmas setas, mesmo
  arrasto. Ele responde "se este template começasse hoje, terminaria quando?",
  usando o calendário de verdade do escritório; arrastar uma barra ali grava a
  duração e a folga do template
- "Encadear em fila" liga tudo em sequência de uma vez, para depois soltar o
  que corre em paralelo
- Duplicar cria uma cópia independente, com a corrente traduzida
- Aplicar a um projeto acrescenta as tarefas ao que já existe, nunca substitui

**Módulo de Tempo — funcional.**

- Cronômetro: escolhe a tarefa, aperta iniciar e o relógio corre na tela em
  `hh:mm:ss`, segundo a segundo. Parar fecha o lançamento
- O cronômetro que ficou correndo continua correndo: fechar o aplicativo, cair a
  luz ou reiniciar a máquina não perde o que estava sendo contado — ao voltar,
  ele está lá, e dá para parar ou corrigir a hora depois
- Lançamento manual, para quem só foi anotar no fim do dia: tarefa, dia, início
  e fim. Aceita `9`, `9:30`, `09h30` e `0930`, porque recusar por causa dos dois
  pontos é implicância, não validação
- Quem começou às 22h e parou às 2h trabalhou madrugada adentro, e é assim que a
  hora é contada
- Corrigir e excluir lançamento, com pergunta antes de apagar
- Filtro por projeto e por período — hoje, esta semana, este mês ou tudo — com o
  total de horas do que está filtrado
- A lista de tarefas do cronômetro segue o filtro de projeto: escolher a certa
  numa lista de duzentas é procurar agulha
- As horas são de quem está usando o aplicativo. Não existe campo de
  "responsável" aqui de propósito: lançar hora no nome de outra pessoa é o
  começo de um relatório em que ninguém confia
- A duração não é guardada em lugar nenhum. Ela é consequência do início e do
  fim, e é recalculada toda vez que a tela é montada

**Conta e escritório — funcional.**

- Tela de entrada antes do aplicativo: entrar, criar conta, criar escritório
  ou usar um convite, um passo por vez
- Quem já entrou não digita nada: a sessão guardada é retomada e a tela some
- Configurações com os dados do escritório, endereço, moeda e o próprio nome
- Convite por código de 64 caracteres, válido 14 dias, uso único, amarrado ao
  e-mail; o envio é seu, o servidor gratuito não manda e-mail
- Quem não administra vê tudo e altera só o próprio nome — regra que vale no
  servidor, não só na tela
- Sair volta para a entrada em vez de fechar o aplicativo

**Demais módulos** — apenas a tela de plano, sem funcionalidade.

## Próximos passos

1. Módulo de Documentos: modelos preenchidos com dados de projeto e contato
2. Módulo Financeiro: leitura de notas fiscais e links de cobrança
3. Módulo de Arquivos: hub sobre Google Drive, OneDrive e Dropbox
