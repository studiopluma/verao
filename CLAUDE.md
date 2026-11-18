# Verão — contexto para quem for continuar

Aplicativo desktop de gestão para escritório de arquitetura. Windows, .NET 10 +
Avalonia. Feito para o Escritório de Exemplo e usado por uma equipe pequena.

Este arquivo não descreve o que o código faz — isso está nos comentários dele.
Descreve **as decisões que não se enxergam lendo um arquivo por vez**, e as
regras que, se forem quebradas, quebram coisas longe dali.

---

## Antes de qualquer coisa

**A chave `service_role` do Supabase nunca entra neste repositório, neste
aplicativo, nem numa conversa.** Ela ignora todas as regras de acesso: quem a
tiver lê e apaga os dados de todos os escritórios. A chave `anon` está
commitada de propósito — é pública por natureza, viaja dentro do `Verao.exe`, e
qualquer pessoa consegue extraí-la. A segurança não vem de escondê-la: vem das
políticas em `servidor/02_acesso.sql`.

Se algo parecer precisar da `service_role`, a resposta é uma Edge Function no
servidor, não a chave no cliente.

---

## Como conversar sobre este projeto

O dono é arquiteto, não programador. Ele decide o produto; a implementação é
sua. Isso significa:

- Explique o **porquê**, não o **como**. "O prazo é calculado em vez de
  guardado" é útil; "extraí um método" não.
- Quando um defeito aparecer, diga qual era a causa e o que ele estragava na
  prática. Ele consegue avaliar isso e vai avaliar.
- Quando uma decisão tiver custo — mexer no servidor, refazer uma prova,
  aumentar o tempo de resposta — diga o custo antes, não depois.
- Nada de jargão sem tradução. "Corrida entre dois processos" precisa vir com
  "os dois tentaram gravar ao mesmo tempo e um apagou o outro".

---

## O nome: Verão por fora, Verao por dentro

O aplicativo se chamou GEA até setembro de 2026. O nome novo é **Verão**, um
produto do Studio Pluma, e a troca deixou quatro decisões que não se enxergam
lendo um arquivo por vez.

**Na tela leva acento, no código não.** `Verao.App`, `Verao.exe`,
`avares://Verao/`, `%APPDATA%\Verao` — nome de arquivo, de assembly e de
recurso não são lugar para acento. O `Product` do csproj, os títulos de janela e
todo texto que a pessoa lê dizem *Verão*. É a mesma regra que já valia para
"Template" na tela e `modelo_tarefa` no banco.

**O servidor continua dizendo GEA, de propósito.** Os arquivos de
`servidor/*.sql` já foram aplicados, e o CLAUDE.md manda nunca reescrever um
arquivo aplicado. Além disso duas coisas ali são chave, não texto: a
configuração `gea.usuario`, que as regras de acesso leem em toda consulta, e o
prefixo `teste.gea.` dos e-mails descartáveis, que `07_limpar_testes.sql`
procura para limpar. Renomear qualquer um dos dois quebra o servidor em
silêncio. Se um dia isso incomodar, é migração de servidor, não renome.

**A pasta de dados é migrada uma vez, sozinha.** `PastaDoAplicativo.Raiz()` é o
único lugar que sabe o nome da pasta, e na primeira chamada de cada execução ele
move `%APPDATA%\GEA` inteira para `%APPDATA%\Verao`, se a antiga existir e a
nova não. Mover, e não copiar: dentro do mesmo volume o sistema só troca o nome,
então ou tudo chega ou nada se mexe. Quem já usava não entra de novo nem espera
o espelho ser refeito.

Essa migração pode sair quando não houver mais máquina com a pasta antiga — mas
não há pressa: ela custa uma verificação de existência de diretório por
execução. O arquivo `gea.db` mantém o nome dentro da pasta nova: é o banco de
antes do servidor, lido uma vez na importação, e renomeá-lo pediria uma segunda
migração para não ganhar nada.

**Dois identificadores continuam dizendo `gea` porque saem do processo.** O
canal do tempo real, `realtime:gea` em `TempoReal.cs`, é o nome pelo qual dois
computadores do mesmo escritório se encontram: renomeá-lo faria a versão nova e
a antiga deixarem de ver uma à outra, e o sintoma seria "a tela do colega não
atualiza" — sem erro nenhum. Se um dia mudar, muda para todo mundo no mesmo dia.
O outro é `gea.modelo`, a marca de formato gravada dentro dos templates
exportados em JSON: os arquivos que o escritório já mandou para fora têm essa
palavra, e trocá-la faria o aplicativo recusar os próprios arquivos. Os demais
`gea` que sobraram são nomes de arquivo temporário e identificadores de arrasto
dentro da mesma janela — não atravessam nada e não valem o commit.

**A pasta de trabalho continua `C:\Dev\GEA`.** Renomeá-la quebraria atalhos e
caminhos fora do repositório sem benefício nenhum — o git não se importa com o
nome da pasta que contém o `.git`.

---

## Convenções de código

**Tudo em português.** Classes, métodos, propriedades, tabelas, colunas,
commits, comentários. `Repositorio`, `ListarTarefasDoQuadro`, `modelo_tarefa`.
Não existe `TaskRepository` nem `GetAllAsync` aqui, e introduzir um cria duas
línguas no mesmo arquivo.

**"Template" é palavra de tela, não de código.** O módulo se chama Template para
quem usa — é a palavra do escritório. Por dentro continua `ModelosViewModel`,
`modelo_tarefa`, `ListarTarefasDoModelo`. Renomear os identificadores obrigaria
a mexer no banco local, no espelho e no servidor por causa de uma palavra num
rótulo. Se alguém "consertar" isso em qualquer direção, quebra as duas pontas.

**SQL visível, sem ORM.** `Microsoft.Data.Sqlite` e PostgREST na mão. O
aplicativo precisa ser leve e o SQL precisa ser legível por quem for auditar as
regras de acesso. Não instale Entity Framework.

**Comentários explicam por quê.** Se o comentário puder ser deduzido lendo a
linha seguinte, apague-o. Os comentários bons deste repositório contam o que
deu errado antes: "sem isto, a linha baixada fica invisível para qualquer busca
por identificador — some sem erro nenhum".

**Zero avisos.** `dotnet build Verao.slnx` termina com `0 Warning(s)`. Um aviso
tolerado vira dez, e o décimo primeiro é o que importava.

**Datas como texto ISO** no SQLite, para não depender do idioma da máquina.

**Nunca compare data com data dentro do SQL local.** O mesmo instante existe
aqui escrito de duas formas: o que esta máquina gravou traz o fuso daqui
(`-03:00`) e o que voltou do servidor vem em UTC (`+00:00`). Como texto, "09h
daqui" parece anterior a "12h de lá", que é o mesmo momento. Foi assim que o
botão "Parar" do cronômetro deixou de parar: a condição no `UPDATE` não achava
linha nenhuma e não reclamava. Use o SQL para o recorte grosso e confira o
intervalo no C#, depois de converter.

---

## Estrutura

```
Verao.slnx
publicar.ps1              Gera publicado\Verao.exe (arquivo único, ~150 MB)
CLAUDE.md                 Este arquivo
README.md                 O que o aplicativo faz, do ponto de vista de quem usa

.previa/                  Renderiza as telas em PNG sem tela física (ver "Testes")

servidor/                 O que roda no Supabase
  01..12_*.sql            Rodados em ordem, uma vez cada. Nunca reescreva um
                          arquivo já aplicado: acrescente um novo.
  LEIA-ME.md              Por que cada regra existe e o que os testes provaram
  teste_*.py, teste_*.cs  Programas soltos (ver "Testes", abaixo)

src/
  Verao.Core/               Modelos e regras puras. Não conhece tela nem banco.
    Cronograma.cs         O cálculo da corrente de tarefas. Coração do produto.
    CalendarioTrabalho.cs Dias úteis, fins de semana, folgas
  Verao.Data/               SQLite local + conversa com o servidor
    Repositorio*.cs       Leitura e gravação
    Servidor/             Sessao, Espelho, TempoReal, Tranca, Importacao
  Verao.App/                Avalonia. Views (XAML) + ViewModels (comportamento)
    Views/Gantt.axaml     O gráfico de Gantt, um só, usado por duas telas
    ViewModels/GanttViewModel.cs  O que o gráfico precisa saber para se desenhar
    Themes/Shell.axaml    Todos os estilos. Classes como "bento", "linhaLista"
```

**Existe um desenho de Gantt só.** `Gantt.axaml` desenha régua, grade, hachura,
setas e barras, e cuida do arrasto; ele não sabe se as barras são tarefas de um
projeto ou a simulação de um template. Quem decide o que cada gesto grava é o
`GanttViewModel` que estiver no contexto — `CronogramaViewModel` grava na tarefa
de verdade, `CronogramaDoModeloViewModel` grava `duracao_dias` e `folga_dias` do
template. Antes eram dois desenhos, e o segundo já tinha divergido: media as
barras em dias corridos enquanto o cálculo pulava fim de semana, então uma
tarefa de cinco dias atravessando um sábado saía com sete unidades de largura.
Se precisar de uma terceira tela com Gantt, herde — não copie.

Uma decisão foi revertida de propósito, e este parágrafo existe para ninguém
"consertar" de volta: **o cronograma do template mostra datas.** A regra antiga
dizia que não, porque um template não tem começo. Só que a tela existe para
responder "se este template começasse hoje, terminaria quando?", e sem data não
há resposta. A data é emprestada do próximo dia útil a partir de hoje, o
cabeçalho avisa que é simulação, e nada disso é gravado — `modelo_tarefa`
continua sem coluna de início, e não deve ganhar uma. Arrastar uma barra solta
grava `folga_dias`, lido como "dias úteis depois do começo do template".

---

## As cinco decisões que explicam o resto

### 1. O aplicativo lê do banco local e escreve no banco local

Nenhuma tela espera o servidor. Existe um **espelho** SQLite por escritório em
`%APPDATA%\Verao\espelho-<id>.db`. Gatilhos do próprio SQLite anotam cada linha
alterada numa fila (`pendente`), e o `Espelho` leva a fila para o servidor.

Consequência: **nunca chame o servidor direto de um ViewModel de lista.** A
exceção é a tela de Configurações, que fala com `/empresa` e `/perfil` porque
são poucos campos e a pessoa espera ver "Salvo".

### 2. O sincronismo é por aviso, com um timer de segurança

`TempoReal` mantém um WebSocket aberto. O aviso diz apenas "mexeram em tarefa";
quem busca o dado é a sincronização incremental, que passa pelas regras de
acesso. Se um aviso vazasse de outro escritório, o pior seria uma consulta à
toa — nunca um dado alheio na tela.

O ciclo de cinco minutos **não pode ser removido**: conexão caída não avisa que
caiu.

**O ciclo faz uma pergunta, não vinte e seis.** Antes, cada volta consultava
cada tabela (`atualizado_em=gte…`) e as remoções: 26 pedidos, quase sempre
vazios, que sozinhos passavam de 570 por hora no escritório e estouraram a cota
de logs do plano gratuito. Agora `Espelho.PlanejarBuscaAsync` chama a função
`tabelas_com_mudanca` (`servidor/37_sincronismo_tabelas_com_mudanca.sql`), que
responde por dentro do servidor quais tabelas mudaram desde o marco, e só essas
são buscadas. A regra de decisão é `PlanoDeBusca.Decidir`, pura e provada em
`.previa` (modo `plano`).

Regras que mantêm isto seguro — não as enfraqueça:

- **Toda dúvida vira "buscar tudo"**: função ausente, erro, resposta vazia,
  tabela que a função não conhece. Gastar pedido é aceitável; pular uma tabela
  não, porque a tela fica desatualizada sem erro nenhum.
- **Passada completa a cada hora** (`PlanoDeBusca.PassadaCompletaACada`) mesmo
  com a pergunta dizendo "nada mudou", e na primeira volta de cada execução. É
  o seguro: se a pergunta errar para menos, o erro se corrige sozinho.
- **A função roda como "security invoker"** (padrão). Com "definer" ela
  falaria de tabelas de outros escritórios.
- **Tabela nova no sincronismo = uma linha nova na função do SQL.** Esquecer
  não perde dado (a tabela desconhecida é sempre buscada), só gasta pedidos; o
  modo `plano` da `.previa` confere que a lista do SQL bate com a do aplicativo.
- A hora do servidor é lida ANTES da pergunta, para que uma alteração que caia
  entre a pergunta e a leitura seja pega na volta seguinte.

Três armadilhas já pisadas nesta parte, todas em `Abertura.cs`:

- Uma espera que se renova a cada aviso **nunca termina**. Marque a
  sincronização uma vez e não empurre a hora para frente.
- Cancelar uma sincronização em andamento porque outro aviso chegou joga fora
  trabalho quase pronto, e a substituta encontra a vez ocupada e desiste. O
  resultado é uma tela que às vezes simplesmente não atualiza.
- Alteração local precisa de alguém que repare nela. Sem o vigia que olha a
  fila, o que você faz só sobe no próximo ciclo — e o defeito se esconde quando
  duas pessoas trabalham juntas, porque cada uma empurra a fila da outra.

### 3. Valor que é consequência de outros não se guarda

O **prazo** da tarefa é início + duração seguindo a corrente. Ele é calculado
em `TarefasViewModel`, `CronogramaViewModel` e `EdicaoTarefaViewModel`, pelo
mesmo caminho, toda vez que a tela é montada. Não existe cópia no banco.

Guardá-lo já causou dois problemas seguidos: desenhar a tela gravava no banco,
o que virou um laço de sincronismo; e ao conter a gravação, quadro e cronograma
passaram a discordar. **Se aparecer a tentação de gravar um valor derivado,
não.**

### 4. Desenhar a tela nunca grava

Corolário do anterior, e vale como regra geral. `Carregar()` é leitura. Se um
método de carregamento chamar um `_repo.Atualizar*`, algo está errado.

### 5. Sem internet, o aplicativo não aceita alteração

Decisão do dono, não limitação técnica. Uma janela cobre a tela até a conexão
voltar, sem botão de "continuar assim mesmo": o Verão trabalha direto no
escritório compartilhado, e editar offline produziria o que a equipe não veria.

Bloqueia depois de oito segundos — Wi-Fi oscila, e travar a cada piscada seria
pior que o problema. A barra de título continua viva: fechar o aplicativo tem
de funcionar sempre.


---

## Uma conta em vários escritórios (SQL 56, 14/11/2026)

O mesmo e-mail e senha entra em mais de um escritório, cada um **completamente isolado**. O desenho não reescreve as
regras de acesso, e é por isso que as dezenas de `empresa_id = empresa_do_usuario()` e a trava do SQL 54 seguem valendo:

- **`participacao (usuario, escritório, admin)`** é a lista de escritórios de cada pessoa, com o papel dela em CADA um.
  O aplicativo só lê; quem grava são as funções do servidor. `perfil` continua sendo a PESSOA (nome); o `empresa_id` e o
  `admin` dele são o "escritório de origem" e um gatilho os mantém em dia com a participação (inclusive quando o dono
  corrige `perfil.admin` à mão no SQL Editor).
- **`empresa_do_usuario()` continua devolvendo UM escritório.** O aplicativo manda o cabeçalho `X-Empresa` em TODO pedido
  (`Sessao.ExecutarAsync`) e a função confere que a pessoa PARTICIPA dele; se não participa, devolve nada. O cabeçalho é de
  cada janela, não da conta: um estado global no banco mandaria dado de um escritório para o espelho do outro.
- **Sem cabeçalho: só vale com UM escritório** (é o que mantém o aplicativo antigo funcionando). Com dois ou mais, nada.
  **Nunca adivinha** — adivinhar errado mostraria um escritório dentro do outro.
- **Quem tem UM escritório só também chega à lista, pelo "trocar"** (16/11/2026): o "trocar" aparece com um escritório ou mais e refaz
  a janela com `Sessao.EscolhaPedida`, que impede a entrada direta; na lista estão "Criar outro escritório" e "Tenho um código de
  convite". Antes a lista só existia com dois ou mais, então quem tinha um só NUNCA conseguia ganhar o segundo (o convite de quem já
  tem conta não tinha por onde entrar). Aceitar convite ou criar escritório só ACRESCENTA a participação e entra no novo; nada do que a
  conta já tinha muda. Prova: `-- multi-escritorio` 9a-9e.
- **Ao abrir, com 2 ou mais, a pessoa escolhe SEMPRE** (decisão do dono; `PassoEntrada.Escolher`). Com um só, entra direto.
  "trocar" (menu, ao lado de "sair") larga o escritório SEM sair da conta: refaz a janela e retoma a sessão guardada.
  Criar outro escritório e aceitar convite por quem já tem conta passam pela mesma lista.
- **O papel e o nome são por escritório.** `tornar/remover_administrador` mexem na participação do escritório ATIVO;
  cada escritório tem o próprio `membro` da pessoa, com o nome que ela escolheu ali.
- **Arquivos do Briefing (Storage)** passaram a conferir "participa do escritório dono da pasta", e não "é o ativo": o
  Storage não repassa cabeçalhos próprios de forma confiável.
- **O aviso em tempo real (postgres_changes) NÃO recebe o cabeçalho**, então quem participa de 2 ou mais escritórios não recebia
  aviso nenhum (o Realtime decide pelas regras de acesso, e elas decidem o escritório pelo cabeçalho). **Para a CONVERSA isso foi
  resolvido em 17/11/2026 (`servidor/59_aviso_por_escritorio.sql`)**: um gatilho em `mensagem` transmite (`realtime.send`) num canal
  de transmissão PRIVADO por escritório, `empresa:<id>`, e uma política em `realtime.messages` só deixa OUVIR quem participa do
  escritório. O aplicativo entra no canal do escritório ativo (`TempoReal.EntradaDoCanalDoEscritorio`, além do canal de cima) e
  entende os dois tipos de aviso (`TempoReal.TabelaDoAviso`). O gatilho engole qualquer erro: **gravar a mensagem nunca depende de
  transmitir**. O servidor foi provado (transmite; participante ouve; quem não participa NÃO ouve, nem escritório alheio) numa
  transação desfeita; **o websocket de ponta a ponta com login real NÃO foi provado** (precisa de duas contas de verdade).
  **As OUTRAS tabelas ainda não têm canal por escritório**: para quem está em vários escritórios elas seguem na volta de segurança,
  que para essas contas é de 30 s (`Abertura.EsperaDoCiclo`; cada volta é uma pergunta leve, `tabelas_com_mudanca`). Dá para
  estender o gatilho `avisar_escritorio()` a qualquer tabela com `empresa_id` (uma linha de `create trigger`).
- **Toda tabela que precisa chegar na hora entra na lista de `TempoReal.Tabelas`** (e na publicação `supabase_realtime` do
  servidor). A conversa (`mensagem`) ficou FORA dela até 16/11/2026, e o chat só andava na volta de 5 min; a prova
  `-- multi-escritorio` 10a confere. Tabela que não está na lista só atualiza na volta de segurança ou ao abrir a tela.
- **Servidor sem o SQL 56:** o aplicativo cai no jeito antigo (`perfil`); a prova `multi-escritorio` cobre isso.
- **O 56 derrubou a entrada de TODO MUNDO por dois dias (corrigido no 57, 16/11/2026).** `participacao` tinha chave
  primária composta (usuario, escritório) e chaves estrangeiras para `perfil` e `empresa`; o PostgREST leu isso como
  tabela-ponte e passou a ver DOIS caminhos de `perfil` para `empresa`, então o pedido `/perfil?select=...empresa(nome)`
  — que TODA versão instalada faz ao entrar — respondia "Could not embed because more than one relationship was
  found". Nenhuma prova pegou: elas provavam o isolamento no Postgres, e o erro mora no PostgREST, que não roda local.
  **Regra:** tabela nova com chave estrangeira para duas tabelas que JÁ se relacionam não leva chave primária composta
  por essas colunas (use `id` próprio + `unique`). **E depois de aplicar qualquer SQL de servidor que crie tabela ou
  chave estrangeira, faça os pedidos reais do aplicativo contra o PostgREST** (os `select=` com embed de `Sessao.cs`),
  nem que seja com a chave pública: erro de ambiguidade (PGRST201) aparece antes da permissão. Os embeds do app agora
  dizem a chave (`empresa!perfil_empresa_id_fkey(nome)`), mas o aplicativo JÁ instalado não diz.
- Provas: `servidor/teste_multi_escritorio.py` (o isolamento, no Postgres) e `dotnet run -c Release -- multi-escritorio`
  (o aplicativo, com servidor simulado). **Não houve prova de ponta a ponta com login real no Supabase.**

---

## O servidor

Supabase (PostgreSQL + PostgREST + GoTrue), plano gratuito, região São Paulo.

**Cada linha carrega `empresa_id`**, e toda política é uma comparação de
igualdade contra `empresa_do_usuario()`. É repetitivo de propósito: regra
simples é regra que dá para provar.

Ao acrescentar uma tabela, ela precisa de: `empresa_id`, RLS ligada, política
`for all using ... with check ...`, `grant` só para `authenticated`, coluna
`atualizado_em` com gatilho, gatilho de remoção, e entrada na publicação
`supabase_realtime`. Falta qualquer uma e ela some do sincronismo em silêncio.
Veja `servidor/11_modelos.sql` como referência completa.

**A migração do servidor vai antes do aplicativo que a usa.** O espelho manda e
pede ao servidor exatamente as colunas de `Espelho.Mapa`. Se uma versão nova
chega a uma máquina antes de o `servidor/NN_*.sql` correspondente ser rodado, o
servidor recusa a coluna que não conhece e o sincronismo daquela tabela para —
sem janela de erro, só a tela que não atualiza. Foi o que quase aconteceu com
`servidor/34_categorias_lancamento.sql` (coluna `categoria_id` em
`entradas_saidas`) e com `servidor/35_lancamento_previsto.sql` (coluna
`previsto`), `servidor/41_cor_tarefa_projeto.sql` (coluna `cor` em tarefa e
projeto) e `servidor/42_cor_membro_pagamento_parcial.sql` (coluna `cor` em
membro e `parcial_pago` em pagamento_membro), `servidor/43_documentos.sql` e
`servidor/44_hora_para_semana.sql` (coluna `para_semana` em registro_tempo) 
`servidor/45_sugestoes.sql` (tabelas `sugestao` e `sugestao_voto`) e
`servidor/46_bloqueio_lancamento_de_horas.sql` (só regra nova, não muda coluna),
`servidor/47_bloqueio_horas_fila_atrasada.sql` (corrige o 46) e
`servidor/48_solicitacao_correcao_tempo.sql` (tabela `solicitacao_tempo`) e
`servidor/49_solicitacao_tempo_decisao_do_admin.sql` (corrige o 48): rode o
SQL primeiro, empacote depois.

**Uma exceção, e ela é o contrário:** `servidor/36_horas_sobrevivem_tarefa_concluida.sql`
deixa a hora ficar sem tarefa (`tarefa_id` nulo) quando se apaga uma tarefa
concluída. Versão do aplicativo anterior à 0.9.6 não sabe ler hora sem tarefa e
quebra a tela de Tempo no primeiro registro solto. Por isso aqui o aplicativo
vai **primeiro** (0.9.6 em todas as máquinas) e o SQL depois. Sem rodar o SQL,
nada muda e nada quebra: apagar tarefa segue apagando as horas dela.

Dois limites do plano gratuito que já mordem: o projeto **pausa após 7 dias sem
uso**, e o envio de e-mail nativo é de **2 mensagens por hora** — é por isso que
o convite é um código copiado, não um link.

---

## Testes

Não há projeto de teste. Há **programas soltos** em `servidor/teste_*.cs` e
`teste_*.py` que rodam contra o servidor de verdade, criando contas
descartáveis com e-mails `teste.gea.<marca>.*@exemplo-teste.com`. Os `.py`
sobem um PostgreSQL local para provar as regras de acesso sem tocar no servidor
real. Há ainda `.previa/Teste.cs`, que prova o cronômetro sem servidor nenhum
(veja "Antes de dizer que uma tela está pronta", abaixo).

Para rodar um `.cs`: crie um `.csproj` de console referenciando `Verao.App` (ou
`Verao.Data`) e chame `dotnet run`. Organizá-los num projeto único é uma
melhoria que ainda não foi feita.

`servidor/07_limpar_testes.sql` remove as contas de teste depois.

### A lição mais cara deste projeto

**Teste que não usa o caminho de verdade esconde o defeito.** Três defeitos
graves de sincronismo passaram por testes verdes porque eu chamava
`EnviarPendentesAsync()` à mão — coisa que o aplicativo não faz. O teste
provava que o transporte funcionava, não que o aplicativo funcionava.

Da mesma forma: concluir uma tarefa é **mover para a coluna que encerra**, não
gravar `ConcluidaEm`. Se o teste faz diferente do que a pessoa faz, ele não
está testando o produto.

**A preferência da máquina de quem roda a prova não pode mudar a prova.** O som, os avisos e a aparência moram em arquivos de
`%APPDATA%\Verao`; quem desliga os sons nas Configurações (o `sons.txt` vira "nao") via os casos de som da `conversa-tela` falharem
por um motivo que não era do aplicativo (17/11/2026). Prova que toca em preferência usa `Sons.UsarArquivo`,
`PreferenciasDeAvisos.UsarArquivo` etc. com um arquivo descartável.

### Antes de dizer que uma tela está pronta

Renderize e olhe. Defeitos que só aparecem assim e já apareceram aqui: texto
branco sobre fundo branco, marca cortada pelo preenchimento, faixa tapando o
título, lista espremida em meia tela.

Quem faz isso é a **`.previa/`**, um programa de console à parte. Ele monta um
SQLite descartável no `%TEMP%` com o mesmo formato do espelho, semeia dados de
exemplo, sobe o Avalonia com `Skia` + `Headless` e grava a janela em PNG na
pasta `.previa/capturas` — que é ignorada pelo git, porque a imagem se refaz em
segundos e envelhece a cada mexida em `Shell.axaml`.

```powershell
cd C:\Dev\GEA\.previa
dotnet run                      # a tela de Tempo, nos quatro estados
dotnet run template             # Templates: vazio, cheio, etapa dobrada, Gantt
dotnet run cronograma depois    # o Cronograma, para comparar com "antes"
dotnet run teste                # o cronômetro pelo caminho de verdade
dotnet run foco                 # a recarga do sincronismo não pode apagar o campo em que se digita; 2 min parado solta o cursor
```

O modo `cronograma antes|depois` existe para provar que uma refatoração **não**
mudou a aparência: foi assim que a extração do Gantt compartilhado foi
conferida. Nunca aponte a ferramenta para o espelho do escritório — o banco
descartável é o ponto.

**A armadilha do `DockPanel`**, cometida duas vezes: filho sem `DockPanel.Dock`
encosta à esquerda com a largura que couber. Só o último filho preenche. Duas
visões alternadas precisam de um `Panel` em volta.

---

## Estado atual

Funcionais: Projetos, Tarefas (Kanban), Contatos, Equipe, Cronograma (Gantt),
Templates, Tempo, conta e escritório com convite, sincronismo em tempo real com
bloqueio de edição simultânea, Financeiro (Custo Fixo, Salário, Precificação,
Entradas/Saídas com gráfico de fluxo de caixa e filtro por mês, período e busca),
Briefing público com CRM/Acompanhamento (leads, upload de arquivo de verdade),
Arquivos (pasta local sincronizada pelo Google Drive para Computador).

Documentos (modelos .docx preenchidos com dados do cliente e do projeto; ver a seção sobre eles).

### Coisas conhecidas e adiadas

- **(Resolvido em 14/11/2026, SQL 56)** Uma conta já pode participar de vários
  escritórios: ver "Uma conta em vários escritórios".
- **Convite não vai por e-mail.** Precisa de Edge Function e provedor de SMTP.
- **A coluna `prazo` continua no banco** com o último valor escrito antes de o
  prazo virar calculado. Ninguém a lê para exibir.
- **Os modelos importados vêm sem duração nem dependência.** Foi decisão do
  dono deixar isso para ajuste manual, na visão de Gantt da tela de Templates.

---

## Publicar

```powershell
cd C:\Dev\GEA
.\publicar.ps1 -Atalho      # gera publicado\Verao.exe e o atalho
.\publicar.ps1 -Leve        # ~30 MB, exige .NET 10 na máquina
```

Instalar em outra máquina é copiar o `Verao.exe`. O Windows vai avisar que
protegeu o PC, porque o arquivo não é assinado — é esperado. Ver
`OneDrive\Verão\Instalar o Verão.txt`, escrito para quem vai receber.

**`publicar.ps1` não é o que vai para o site.** Quem gera o instalador de
dois cliques e o canal de atualização automática (Velopack) é `empacotar.ps1`:

```powershell
cd C:\Dev\GEA
.\empacotar.ps1                # usa a versão do .csproj
.\empacotar.ps1 -Versao 0.9.2  # ou uma versão específica
```

Ele escreve em dois lugares, com papéis diferentes:

- **`lancamentos\`** é a área de trabalho do empacotamento, e guarda o
  histórico inteiro — todo `.nupkg` "full" já gerado desde a primeira versão.
  Isso não é acúmulo por desleixo: é dali que o `vpk` calcula o delta contra a
  versão anterior a cada lançamento novo. **Nunca apague nada dessa pasta.**
- **`publicar-site\`** é gerada do zero a cada chamada, só com o que a versão
  atual precisa: o `Setup.exe`, o pacote completo e o delta *desta* versão, a
  página e os manifestos (`RELEASES`, `releases.win.json`) já filtrados para
  citar só esses arquivos. **É esta pasta, e só ela, que sobe para
  `https://verao.studiopluma.org`.**

A diferença existe porque `RELEASES`/`releases.win.json` saem do `vpk` listando
o histórico inteiro (todo full + delta já construído), e subir a pasta
`lancamentos` inteira jogaria no site, a cada lançamento, mais um pacote de
~53 MB que ninguém mais baixa — quem está numa versão antiga qualquer sempre
cai para o pacote completo da versão atual (está em `publicar-site`), então
só ele e o delta da versão imediatamente anterior precisam estar lá. Subir só
o `Setup.exe` deixa a página no ar, mas ninguém no aplicativo já instalado
recebe a atualização — o `Setup.exe` sozinho não é o canal de atualização.

## Arquivos: a raiz local é por escritório, não por máquina

`ArquivosViewModel` lê e escreve direto numa pasta já sincronizada pelo
Google Drive para Computador (ver o comentário na própria classe). Cada
máquina escolhe essa pasta uma vez, guardada em
`%APPDATA%\Verao\arquivos-raiz-<id-do-escritório>.txt` — **um arquivo por
escritório, não um só**, mesmo padrão de `espelho-<id>.db`
(`Banco.CaminhoDoEspelho`).

Isso existe porque uma mesma pessoa pode entrar em escritórios diferentes no
mesmo computador (um freelancer atendendo dois clientes, por exemplo). Com um
arquivo só, trocar de conta reaproveitava — e sobrescrevia — a pasta que a
conta anterior tinha escolhido; era só questão de tempo até um arquivo do
escritório errado ir parar na pasta do outro. `ArquivosViewModel.LerRaizLocal`
e `DefinirRaizLocal` sempre recebem ou carregam o `empresaId` da sessão atual
— **nunca "esqueça" esse parâmetro** ao adicionar uma nova tela que precise
achar essa pasta (`EdicaoProjetoViewModel.CriarPastaDoProjeto` e
`AcompanhamentoBriefingViewModel.ProcessarLeadsAutomaticamenteAsync` são os
dois casos de hoje).

## As cores: uma lista só, e todo contraste medido

Toda cor do aplicativo está em `src/Verao.App/App.axaml`, com nome em
português e o contraste anotado ao lado. **Nenhuma cor nova nasce fora dali.**
Se uma tela precisa de um tom que não está na lista, ou ela está usando o
token errado, ou falta um token — e aí ele entra lá, com nome e com a conta
feita, não solto no meio de um `Setter`.

Antes eram 12 chaves mais 27 cores escritas à mão espalhadas pelas telas.
Ninguém sabia de onde saía `#EBD8D1`, e metade dos tons era o mesmo tom com
um dígito de diferença. Hoje são 25 chaves e duas sombras.

**O que mudou de propósito, além dos nomes:**

- **Terracota não quer mais dizer "atrasado".** O cartão vencido virava
  terracota por inteiro — a mesma cor da marca. Uma coluna com três atrasos
  virava um bloco vermelho que apagava tudo em volta, e a cor que devia
  dizer "isto é o Verão" passava a dizer "você está devendo". Agora atraso é
  `Alerta` (um vinho), numa faixa de 3 px na borda esquerda, no prazo e no
  selo. Vê-se de longe e não grita.

- **Um terracota só, e ele foi escolhido pelo olho antes da conta.**
  `Marca` (#9E5540) é traço, texto e preenchimento: dá 4,9 sobre o Fundo e
  aguenta branco em cima com 5,5. A primeira tentativa foi outra: eu empurrei
  o preenchimento até #774131 para abrir espaço a um subtítulo em tom suave,
  e a barra do topo virou marrom. Trocar a cor da marca por um token
  secundário é troca errada — quando as duas coisas brigam, quem cede é o
  token. `MarcaForte` sobrou para o único lugar onde a `Marca` não alcança
  (texto sobre a `MarcaSuave`, por 0,07) e para o mouse em cima.

- **Os campos dentro do cabeçalho descem, não sobem.** Eram véus de branco.
  Um terracota que aguenta texto branco não tem espaço acima dele para
  clarear sem apagar esse branco — então `MarcaVeu` é o mesmo terracota, mais
  fundo.

- **Todo texto passa em 4,5:1.** Os três níveis de texto medem 15,4 / 7,1 /
  4,6. O terceiro nível era 2,4:1: legível para quem escreveu, não para quem
  lê no fim do dia. O branco sobre o cabeçalho do módulo era 3,8:1 e o
  subtítulo, 2,7:1 — os dois passaram a 5,5 e 4,5.

- **O vidro saiu.** As três janelas eram `Background="Transparent"` com
  `ExperimentalAcrylicBorder` por cima. Isso deixava a legibilidade nas mãos
  do que estivesse aberto atrás do aplicativo, e o mesmo cinza `#F6F4F1`
  estava escrito à mão em três lugares. Agora as janelas têm `Fundo` sólido.
  As opacidades de `Card` e `Line` sumiram junto — com elas, `Card` e
  `CardSolid` viraram a mesma coisa e a chave sobrando foi apagada.

- **Véu de branco virou tom opaco.** Os campos e botões dentro do cabeçalho
  eram branco a 15%, 20%, 25%, 30%, 40% e 55% — seis véus. Viraram três tons
  do próprio terracota (`MarcaVeu`, `MarcaVeu2`, `MarcaVeuLinha`).

- **Sombras continuam translúcidas.** Uma sombra é translúcida por
  definição; não é vidro. As duas de `Shell.axaml` e as três das telas ficam.

**As cores são `DynamicResource`; o resto não.** As 315 referências a cor
foram trocadas de `StaticResource` para `DynamicResource`. A diferença é
quando o valor é lido: `StaticResource` resolve uma vez, ao carregar o XAML,
e o controle guarda o pincel; `DynamicResource` deixa uma assinatura e
recebe o novo valor se a chave for trocada no dicionário. Sem isso, mudar a
paleta ao vivo exigiria recriar as janelas.

Isso é preparação, não efeito: **nada troca as chaves ainda.** Quem vai
trocá-las, de hora em hora, é o relógio do passo 6. Até lá o aplicativo se
comporta exatamente como antes.

As quatro referências que continuam `StaticResource` são de propósito —
`FontUi`, `AlturaCabecalho` (duas vezes) e o conversor `Menos`. Não são
cores e não mudam com a hora; deixá-las dinâmicas só custaria assinatura à
toa.

## As cores de separar coisas: uma lista de vinte, e um número que se guarda

`Verao.Core/Modelos/CoresDoAplicativo.cs` é a lista (nomes e tons de partida)
usada para distinguir categorias do Financeiro, tarefas e projetos. **Quem
guarda uma cor guarda um número, nunca o tom**, porque o tom muda com a hora do
dia — cada uma das vinte é puxada até 3,0 de contraste sobre o fundo de agora
(`Paleta.cs`, chaves `Cat1` a `Cat20`).

O número quer dizer: `0` ninguém escolheu (a tela usa uma automática, tirada do
identificador); `1` a `20` a posição na lista; a partir de `0x1000000` uma cor
personalizada (o bit 24 liga a marca, os 24 de baixo são RGB). Cabe num
`integer`, e é por isso que `categoria_lancamento.cor`, que já existia, não
precisou de migração. `CoresDaHora.Pincel` transforma o número no pincel de
agora; a personalizada passa pela mesma conta de contraste, só na
luminosidade, e o matiz que a pessoa escolheu não muda.

**A ordem da lista importa.** As dez primeiras são as dez mais distantes entre
si (o Financeiro usa só elas: `CoresNaPaleta = 10`), e as dez seguintes
completam as vinte do Tempo. Foram escolhidas por distância de cor (CIELAB) a
partir do terracota da marca. Em todas as horas do dia as dez primeiras ficam a
mais de 30 de distância entre si; as vinte, a mais de 18. Trocar a ordem faz
duas categorias vizinhas ficarem parecidas.

- **Tarefa e projeto têm a coluna `cor`** (`servidor/41_cor_tarefa_projeto.sql`).
  O SQL preenche o que já existe em sequência, por data de criação; o
  aplicativo, ao criar, escolhe a cor MENOS usada (`CorMenosUsada` em
  `RepositorioCores.cs`), então as vinte primeiras nascem todas diferentes.
  A cor é só uma **etiqueta** no cartão: a pastilha do CÓDIGO do projeto
  (`TagDeCor`, clicável) leva a cor, e o cartão fica como sempre. **No quadro de
  tarefas a pastilha leva a cor do PROJETO** (a mesma do cartão dele em Projetos), e
  trocá-la troca o projeto inteiro; a cor da tarefa, que continua gravada, só aparece
  na fatia dela na pizza do Tempo. Pintar o
  cartão inteiro com vinte cores deixaria o quadro com cara de arco-íris. O
  texto do código é recalculado a cada desenho (`CoresDaHora.TintaSobre`:
  branco, tom escuro da casa ou preto, o primeiro que der 4,5:1 sobre a cor de
  agora) — não troque por uma cor de texto fixa, porque com vinte cores sempre
  haverá uma em que ela não se lê. A cor personalizada vem da mesma roda de
  cores do Briefing (`ColorView`, dentro de `SeletorDeCor`), e só grava ao
  apertar "Usar esta cor".
- **As leituras de tarefa e de projeto não carregam a cor.** Há uma leitura à
  parte (`CoresDasTarefas`, `CoresDosProjetos`) e uma gravação à parte
  (`AlterarCorDaTarefa`, `AlterarCorDoProjeto`). `SalvarTarefa` e
  `SalvarProjeto` não tocam na coluna, de propósito: editar o título não pode
  devolver a cor a zero.
- **Quando a coluna nasce num espelho que já existia**, `EsquemaEspelho` recua
  o marco de leitura para o ano 2000. Sem isso a cor ficaria em zero aqui até a
  tarefa ser editada por alguém, e a primeira edição local subiria o zero por
  cima da cor do servidor. O recuo só faz a próxima volta reler tudo (sem apagar
  nada, e sem mexer no que ainda não subiu).
- **A pizza do Tempo** mostra até vinte fatias e junta o resto em "Outras
  tarefas" (cinza): uma vigésima primeira fatia repetiria cor e faria parecer
  a mesma tarefa. Com mais de vinte tarefas no escritório, repetir cor entre
  tarefas é inevitável; a pessoa resolve escolhendo outra na etiqueta.
- **O gráfico de horas** (`GraficoHoras`) tem dois eixos, e é de propósito: o
  acumulado do mês esmaga a barra de um dia se dividirem a escala. As duas
  escalas têm o mesmo número de marcas, e a grade vale para as duas. A linha
  acaba em hoje.


## Tempo da equipe, o play, e o salário em partes

**O administrador vê as horas de todos.** `TempoViewModel.EhAdministrador` (vem do
perfil na sessão) liga o filtro de pessoa: "Todos" ou uma pessoa. Abre nas
próprias horas, como todo mundo. Isto é uma questão **de tela, e não de
segurança**: a política de `registro_tempo` no servidor deixa o escritório
inteiro ler (12_tempo.sql), então as horas de todos já estão no espelho de
todos. Se um dia for preciso esconder de verdade, é política no servidor — e o
Salário (que cruza as horas de cada um) precisaria de outra via.

- **Visão de todos** (`VisaoTodos`): a barra de cada dia é a SOMA da equipe,
  dividida por projeto (cada um na cor dele — `PorDiaEProjeto`), e há uma linha
  por pessoa, um ponto por dia (`PorPessoa`). Barras e linhas dividem o MESMO
  eixo (todas são horas por dia); por isso uma linha nunca passa da barra do
  mesmo dia. Numa pessoa só há barras lisas e **nenhuma linha**; o acumulado do
  período que existia antes saiu.
- **Hora alheia: o administrador corrige e exclui** (`PodeMexer`; mudou na 0.9.12,
  ver "Pedido de correção de horário"). Quem não é administrador só vê as próprias.
  O ▶ da linha começa uma contagem SUA, copiando tarefa, descrição e local.
- **Cor da pessoa** (`membro.cor`, as dez primeiras da lista): as iniciais na
  tela de Equipe são a etiqueta clicável. Pessoa e projeto compartilham as dez
  primeiras cores, então uma linha pode coincidir com a barra de um projeto; a
  linha tem um contorno na cor da superfície justamente para não sumir ali.

**O play do quadro** (`TarefasViewModel.AlternarTempo`): só em "A fazer" e "Em
andamento", identificadas pelo NOME da coluna (o escritório pode criar colunas
suas, e contar tempo nelas não é o gesto esperado). Em "A fazer" o play move
para "Em andamento" na hora e inicia a contagem. Há um cronômetro aberto por
pessoa (`IniciarTempo` fecha o anterior), então apertar play em outra tarefa
para a primeira. O cartão mostra as iniciais coloridas de quem está contando
(`ListarContagensEmAndamento`), inclusive o próprio.

**Salário em partes.** O valor a receber passou a ser: o que as horas valem
desde o último pagamento COMPLETO (`CalcularAReceberDesde`, que não mudou) menos
`pagamento_membro.parcial_pago`. Pagamento parcial soma a `parcial_pago` e NÃO
reinicia a data; o completo zera as duas coisas. Tudo passa pelas funções
`registrar_pagamento_parcial` e `marcar_pagamento_feito` (nunca PATCH direto,
o mesmo acordo de 22_pagamento_pix.sql). Um "parcial" que cobre tudo o que
falta é tratado como pagamento completo. Todo pagamento (parcial ou completo)
vira uma saída em Entradas/Saídas, na categoria "Equipe" se existir — e só
depois de o servidor aceitar. Como o espelho só recebe a linha nova no próximo
sincronismo, a tela guarda o parcial recém-registrado (`_parcialRecente`) para
reler o espelho não devolver o valor de antes.

**A tela de Salário também mostra o MÊS** (`SalarioViewModel.Meses`, botões ‹ › e "Mês atual", e a lista de meses do primeiro
registro de horas até hoje). Em cada pessoa há três valores, sempre DENTRO do mês escolhido: **total do mês** (o que as horas feitas
nele valem, `Repositorio.CalcularTotalDoMes`, a mesma conta de `CalcularAReceberDesde` recortada pelo mês e sem depender de pagamento),
**já pago no mês** (`ObterPagoNoMes`: saídas REALIZADAS, não as "previstas", em Entradas/Saídas, na data em que o dinheiro saiu) e
**a pagar no mês** (total menos pago, nunca negativo; se pagou mais, a linha diz quanto foi a mais). Três escolhas que não se enxergam:
* **O "A RECEBER" e o QR não mudam com o mês.** Eles seguem sendo o que falta pagar desde o último pagamento completo; é o que o
  botão "Pagamento feito" paga. Os três valores do mês são informação, não a base do pagamento.
* **O pago é pela data do pagamento**, então o salário de outubro pago em 5 de novembro conta em novembro, e o "a pagar" de outubro
  pode aparecer cheio mesmo já tendo sido pago depois. Foi a regra pedida ("a contagem sempre dentro de cada mês").
* **O pagamento é ligado à pessoa pelo NOME** (o lançamento só guarda o nome, não o integrante), e os nomes variam ("Thiago" e
  "Thiago Barbosa", "Pix para Ana", descrição vazia). `Verao.Core/NomesDePessoa` casa por igualdade ou por começo de nome, e **só se o nome
  apontar para UMA pessoa**: "Maria" com duas Marias na equipe não conta para nenhuma. Duas pessoas com o MESMO nome contariam os
  pagamentos nas duas (ainda não tratado). Prova: `dotnet run -c Release -- salario-mes`.

## Banco de horas MENSAL (hora normal x hora extra) e a meta pessoal da semana

Só importa para quem tem remuneração por hora **e** multiplicador de hora extra acima de 1; com
multiplicador 1 normal e extra valem o mesmo. A regra mora em `Verao.Core/BancoDeHoras.cs` (pura,
provada em `.previa`, modo `banco-horas`) e é usada por `CalcularAReceberDesde` (Salário).
**Era semanal até a 1.0; o dono decidiu que a hora extra só se apura no fim do MÊS.**

- **Meta do mês** = soma da meta de cada semana que toca o mês (jornada × dias de trabalho, menos uma
  jornada por feriado/folga de `dia_sem_trabalho`), contando só os dias que caem no mês. Horas feitas no
  mês, em qualquer dia (sábado e domingo entram), são somadas inteiras: dia curto e dia útil sem registro
  se compensam dentro do mês.
- **Só com o mês FECHADO (dia 1º do seguinte) as horas acima da meta viram extra.** Quem fechou devendo
  não recebe extra, e **a dívida não passa para o mês seguinte**. Mês aberto: nenhuma hora é extra.
- Semana sem NENHUM registro não entra na meta (férias não viram dívida). A semana em que a pessoa
  começou vale a partir do primeiro dia dela (ou do início do controle do escritório, se for a mesma semana).
- As extras do mês são atribuídas aos ÚLTIMOS registros do mês (só para saber o valor da hora, presencial
  ou remoto, onde o acréscimo cai).
- **Como o Salário paga:** toda hora vale o valor normal NA DATA em que foi feita; o ACRÉSCIMO
  (`extra × valor × (multiplicador − 1)`) só existe depois do fecho e conta a partir do dia do fecho. É isso
  que impede uma hora extra de se perder quando um pagamento cai no meio do mês: a hora já foi paga, o
  acréscimo ainda não existia. Está provado nos casos H3 a H5 de `-- banco-horas`.
- **O contador de dinheiro ao vivo mostra sempre o valor normal** (`InfoValorHora` só tem o valor da hora):
  no meio do mês ninguém sabe se esta hora vai virar extra. Não existe mais o selo "HORA EXTRA" nem a
  pergunta "hora da semana ou extra?" ao parar o cronômetro. A coluna `registro_tempo.para_semana`
  (SQL 44) continua no servidor e no espelho, sem uso: não a remova sem uma migração.
- Testes que dependem de dia da semana usam datas fixas, não `DateTime.Today` (o `hoje` é parâmetro).

**A meta pessoal da semana** (caixa "Horas da semana", tela Tempo; `Verao.Core/MetaPessoal.cs`, prova
`-- meta-pessoal`) é um combinado da pessoa consigo mesma e **não mexe no Salário nem no banco de horas**:
só o contador usa.
- Vale só para a semana presente (na segunda seguinte volta à sugerida). Fica em `config`, na chave
  `meta_semana.<usuario>` = `segunda-feira|horas`, sem tabela nem SQL novos; a segunda-feira guardada junto
  é o que a faz expirar sozinha. (`config` é do escritório: tecnicamente um colega consegue ler/gravar a
  chave de outro; não há dado sensível ali.)
- Sugestão = jornada × dias de trabalho da semana, menos folgas. **Máximo = sugerida + o que a pessoa ficou
  devendo nas semanas anteriores do MÊS ATUAL** (sobra de uma semana abate a falta de outra, como no banco
  mensal). Não há teto de hora extra. Pedir mais que o máximo é recusado com recado, sem gravar.
- Edita-se na própria caixa (Enter ou sair do campo confirma); aceita `36`, `36,5`, `36:30`, `36h30`.
  Digitar a própria sugestão equivale a voltar à sugerida.

## Lançar hora à mão e corrigir horário: só administrador

(`servidor/46_bloqueio_lancamento_de_horas.sql`, `TempoViewModel.PodeEditarHorarios`.)
O "+ lançamento" e a correção de **dia, início e fim** são de administrador. Todo mundo
segue corrigindo a **tarefa, a descrição e o local** (presencial/remoto) das horas, e
começando e parando o cronômetro. **Excluir hora não foi bloqueado** (não foi pedido).

- **A tela esconde, o servidor recusa.** O gatilho `registro_tempo_proteger` barra, para
  quem não é administrador: linha de hora já fechada (lançamento manual), cronômetro que
  não começa "agora" (de 12 h atrás a 1 h à frente: folga para o relógio do computador e
  para a fila de envio), hora em nome de outra pessoa, mudança de início, de fim de hora
  fechada, e de `para_semana` depois de parada. Escrita sem usuário logado (o SQL Editor
  do Supabase) passa: é assim que se corrige hora à mão.
- **O gatilho precisa tratar o upsert.** O aplicativo sobe tudo com `INSERT ... ON
  CONFLICT`, e o BEFORE INSERT dispara mesmo para linha que já existe; por isso, na
  inserção ele procura a linha pelo `id` e, se achar, aplica as regras de alteração. Sem
  isso, toda hora de colega comum seria recusada ao subir.
- Quem não é administrador usa `Repositorio.AtualizarTarefaDescricaoELocal`, que nem
  tem como tocar no horário (em vez de `AtualizarTempo` com os mesmos valores).
- Linha recusada pelo servidor fica na fila de envio e tenta de novo a cada volta, sem
  chegar lá (caso de aplicativo antigo cuja pessoa lance hora à mão).
- Teste do aplicativo: `dotnet run -c Release -- bloqueio-horas`. **O SQL desta migração
  NÃO foi provado contra um Postgres** (não há um local). Para desligar:
  `drop trigger if exists registro_tempo_proteger on registro_tempo;`.

## Saúde: listas virtualizadas, recarga contida e registro

Três decisões que nasceram de medir, e não de supor (modo `carga` da `.previa`,
com 1.500 tarefas, 9.000 horas e 4.000 lançamentos). **Carregar os dados custava
de 10 a 110 ms por tela; DESENHAR as telas custava 11 s (quadro), 19 s (lista de
Tempo no ano) e 86 s (Entradas/Saídas no ano).** O banco nunca foi o gargalo.

- **As listas grandes são virtualizadas** (`VirtualizingStackPanel`): a lista de
  Tempo, a de Entradas/Saídas e as colunas do quadro. Depois: 0,7 a 0,9 s. Duas
  regras para não desfazer isso: o `VirtualizingStackPanel` **não tem `Spacing`**
  (o afastamento entre cartões vem da margem de cada um, em
  `ItemsControl.cartoesDaColuna > ContentPresenter` — com um seletor mais solto a
  margem pega também os controles de dentro do cartão), e uma lista nova com
  mais de umas poucas dezenas de linhas deve nascer virtualizada. Contatos e
  Arquivos ainda não são (listas curtas).
- **O aviso de sincronismo não refaz tudo, nem na hora.** `SolicitarRecarga` junta
  rajadas (espera 1,5 s de calmaria, nunca mais que 8 s); `RecarregarTudo` refaz
  só a TELA ABERTA e marca as outras como atrasadas, que se atualizam ao serem
  abertas (`AtualizarSeAtrasada`). O quadro de tarefas antes era refeito três
  vezes por aviso (projetos, equipe e o próprio quadro); `TarefasViewModel
  .RecarregarTudo` o refaz uma vez. Tela nova com `Carregar()` entra na lista de
  `RecarregarTudo` com `Atualizar(...)`, ou fica sem se atualizar sozinha.
- **O aplicativo tem registro** (`Verao.Data/Registro.cs`): `%APPDATA%\Verao\logs\verao-AAAA-MM-DD.log`, um arquivo por dia, 30 dias
  guardados, 4 MB de teto por dia, mesmo erro repetido vira uma linha. Escreve só depois de `Registro.Iniciar`
  (o pré-visualizador não suja a pasta de ninguém) e nunca lança exceção. Os
  blocos `catch` que engoliam erro em silêncio agora registram. **O vigia**
  (`Vigia.cs`) mede de segundo em segundo se a tela responde e, se ficar mais de
  1 s sem responder, escreve quanto durou e o que `Registro.Atual` dizia que
  estava sendo feito — por isso as operações pesadas ficam dentro de
  `using (Registro.Fazendo("nome"))`: é o nome que aparece no "travou". Conteúdo
  de trabalho (nomes, valores, textos) nunca vai para o registro.

## Documentos: modelos .docx preenchidos por campo

A tela de Documentos (`DocumentosViewModel`, motor em `Verao.Core/Geracao`) deixa
o escritório ter uma biblioteca de modelos do Word e gerar um documento a partir
de um deles, com os dados do cliente e do projeto.

- **O modelo é um .docx comum** com campos `{{assim}}`. Os que o aplicativo
  conhece (`CatalogoDeCampos`: `contato.nome`, `projeto.area`, `hoje.extenso`,
  `escritorio.cnpj`...) entram sozinhos; **qualquer outra coisa entre chaves
  duplas vira uma pergunta na hora de gerar** (`{{Prazo de entrega}}`) — é o que
  faz um documento personalizado funcionar sem programar. `{{X.extenso}}` ao lado
  de `{{X}}` escreve o valor digitado por extenso (reais e centavos).
- **A tela segue a ordem em que se olha** (redesenhada em 18/11/2026; antes eram painéis do mesmo peso, e o catálogo de campos, que só
  interessa a quem escreve modelos, era o que mais chamava atenção). Sem modelo nenhum, a tela é UM convite (`MostrarConvite`) com o
  caminho em destaque ("Criar os 4 modelos de exemplo", só administrador). Com modelos, são três passos numerados: **1** escolher o modelo
  (lista à esquerda), **2** para quem é (projeto e cliente), **3** o que falta preencher; o botão "Gerar documento" é largo e fecha o
  caminho. Regras que não se enxergam: **o que EXIGE a pessoa vem antes do que o Verão já fez** (campos manuais acima dos
  automáticos); **a lista "O Verão já preencheu" fica recolhida** (`AutomaticosAbertos`), com resumo e o aviso de quantos ficaram sem
  dado, porque ela é longa e empurrava o botão de gerar para fora da tela (gerar com campo sem dado continua perguntando antes); **o
  catálogo de campos fica recolhido e só aparece para administrador** (`PodeVerCatalogo`, `CatalogoAberto`); "Modelos de exemplo" só
  vai ao cabeçalho quando já há modelos (`MostrarExemplosNoCabecalho`). Imagens: `-- documentos-tela` (`documentos-vazio`,
  `-vazio-sem-admin`, `-escolher`, `-gerar`, `-gerar-conferindo`, `-catalogo`).
- **O Word PARTE o texto em pedaços** (runs) sem avisar, então `{{contato.nome}}`
  muitas vezes está em 4 `w:t` diferentes. `Docx.Preencher` lê o parágrafo
  INTEIRO, acha o marcador no texto corrido e reconstrói cada pedaço a partir do
  texto original; o valor entra no pedaço onde o marcador COMEÇA e herda a
  formatação dele. Um marcador não atravessa dois parágrafos (limite conhecido:
  fica visível no documento). Sem biblioteca: um .docx é um .zip de XML, e
  `System.IO.Compression` + `System.Xml.Linq` bastam. Cabeçalho e rodapé também.
- **Onde moram**: `documento_modelo` (o arquivo em base64, na própria linha, máx.
  3 MB — são poucos e pequenos, e assim sincronizam como tudo) e
  `documento_gerado` (histórico; o arquivo fica na pasta do projeto no Drive).
  Só administrador cria, troca ou apaga modelo (`servidor/43_documentos.sql`).
  Todo mundo gera. Os dados do ESCRITÓRIO vêm de `/empresa` no servidor (a tabela
  não é espelhada; são os mesmos de Configurações).
- **O arquivo gerado nunca sobrescreve outro** (`CaminhoLivre`: "nome (2).docx").
  Vai para `<pasta de projetos>\<projeto>\`; sem projeto ou sem pasta escolhida em
  Arquivos, a pessoa escolhe onde salvar.
- **Campo sem dado não passa em silêncio**: antes de gerar, a tela lista o que
  ficaria em branco (cliente sem e-mail, projeto sem tipo) e pergunta. Campo
  manual não digitado fica como `{{campo}}` visível no documento, e não some.
- Os **modelos de exemplo** (`ModelosDeExemplo`) são gerados por código, com o
  mínimo que o Word exige para abrir (4 arquivos + um estilo). Os textos são
  genéricos e **não substituem a revisão de um advogado**. Foram provados por
  leitura do XML; **abrir no Word de verdade é por conta de quem usa**.
- **Do projeto para o documento:** a aba **Documentos** da tela do projeto lista os modelos; "Usar neste projeto" leva à
  tela Documentos com o modelo, o projeto e o CLIENTE do projeto já escolhidos (`DocumentosViewModel.Preparar`), e os
  campos já preenchidos. Quem gera continua sendo a tela Documentos (pergunta o que falta e guarda na pasta do projeto).
  O "Salvar como modelo" do editor fica na barra de cima (só administrador). Prova: `-- documento-no-projeto`.
- Ainda não existe: PDF (decisão do dono: só .docx por enquanto, o PDF exige um
  conversor), imagem/logo dentro do modelo gerado a partir de dados, e campo que
  se repete (lista de parcelas).

## Contatos: importar de uma planilha

O botão "Importar planilha" (Contatos) lê um .xlsx, mostra uma **conferência** e só
grava o que a pessoa deixar marcado. Ler nunca grava.

- `Planilha` (Verao.Core/Importacao) lê a primeira aba sem biblioteca (um .xlsx é um
  zip de XML). `ImportacaoDeContatos.Analisar` acha a linha de títulos nas 10
  primeiras linhas e classifica cada linha: **Novo**, **Conferir** (entra, mas tem
  algo a olhar), **Revisar** (vem desmarcada: nome que é frase de contrato, termina
  em "E", uma palavra só) e **Já existe** (mesmo documento, ou mesmo nome sem
  documento em conflito; homônimos com documentos diferentes NÃO são duplicados).
- **CPF/CNPJ inválido nunca vira documento**: vai para as observações. E-mail
  inválido idem. Endereço em texto livre vai inteiro para o logradouro, com uma nota.
- A gravação é uma transação só (`ImportarContatos`): entra tudo ou nada.
- Teste: `dotnet run -c Release -- planilha` (regras) e `-- importacao` (a tela).

## Sugestões: a única lista que atravessa escritórios

A tela fica logo abaixo de Configurações. **É a exceção à regra de que toda linha é do
escritório**: todo mundo que usa o Verão, de qualquer escritório, lê as sugestões de
todo mundo (`servidor/45_sugestoes.sql`, política de leitura `using (true)`). Escrever
continua amarrado ao escritório e à pessoa (`autor_id = auth.uid()`).

- **Anônima.** Não se guarda nome de autor e a tela não mostra autor nem data (a data
  existe só para "mais recentes"). O `autor_id` não liga a ninguém de fora: a tabela de
  perfis continua fechada. Como o texto é lido por todos os escritórios, o campo avisa
  para não escrever nomes de clientes nem dados de projeto.
- **Nada é apagado de verdade.** O aviso de remoção do sincronismo (`removido`) é por
  escritório: uma linha apagada ficaria para sempre nos outros. Apagar marca `apagada`;
  tirar o voto grava `valor = 0`. O servidor nem concede DELETE nessas duas tabelas.
- **Quem apaga: só o autor.** Administrador de um escritório não tem poder sobre texto de
  outro. Moderação, se um dia for preciso, é um UPDATE no SQL Editor pelo dono do produto.
- **Um voto por pessoa por sugestão**: votar igual tira (grava 0), votar no outro lado
  troca. O id do voto é determinístico (`Repositorio.IdDoVoto`): com id aleatório, a mesma
  pessoa votando em duas máquinas sem conexão criaria duas linhas, o servidor recusaria a
  segunda (a dupla é única lá) e a fila de envio ficaria presa.
- Limite de 600 caracteres no campo e também no repositório.
- Teste: `dotnet run -c Release -- sugestoes` na `.previa`. O SQL desta migração NÃO foi
  provado contra um Postgres (não há um local); conferir depois de rodar no Supabase.

## As fontes: três famílias, três serviços

Embutidas em `src/Verao.App/Assets/Fonts`, com as licenças OFL ao lado.
Nada é baixado em uso, e o aplicativo não depende de nenhuma fonte instalada
na máquina.

| Recurso | Família | Onde |
|---|---|---|
| `FontUi` | **Lexend** | tudo que se lê de relance: menus, botões, listas, texto corrido |
| `FontTitulo` | **Crimson Pro** | `TextBlock.tituloModulo`, `TextBlock.tituloSecao`, `TextBox.tituloEditavel` |
| `FontNumero` | **IBM Plex Mono** | `TextBlock.num` e `TextBlock.algarismo` |

Saiu a Poppins, que é geométrica — círculo perfeito, largura constante, fria.

**Tamanho medido ≠ tamanho visto.** A Crimson Pro tem a altura-de-x menor que
a Poppins: no mesmo corpo ela parece bem menor. Por isso o título do módulo
saiu de 25 para 30 e o de seção, de 16 para 19. Trocar a família sem mexer na
escala é o erro clássico — o texto encolhe sozinho.

**O peso máximo do título é SemiBold**, que é o mais pesado que está
embutido. Pedir `Bold` faria o desenho ser engordado por conta pelo
rasterizador, e serifa engordada por conta fica borrada. Se um dia fizer
falta, o certo é embutir o arquivo do peso, não pedir mais peso.

**Onde o mono entra e onde não entra.** Algarismo de largura fixa serve para
o que vale por si e se lê em coluna: relógio, total, duração. Onde o número
está no meio de uma frase — "2/20 tarefas concluídas" — ele fica na fonte da
interface. Trocar de família no meio da linha chama mais atenção do que o
número merece.

Os arquivos foram gerados a partir das fontes variáveis do Google Fonts,
instanciadas em pesos fixos (`fontTools.varLib.instancer`) e com a tabela de
nomes reescrita para família + subfamília limpas — sem isso o Avalonia acha a
`IBM Plex Mono Medium` como se fosse outra família e o peso nunca resolve.

## O relógio: as cores são calculadas, não escolhidas

**O popup das listas suspensas (ComboBox) acompanha a hora** (`Luz.Aplicar` escreve `ComboBoxDropDownBackground`, `...BorderBrush` e
`...Foreground` a partir de Superfície, Linha e Texto de agora). Eram valores fixos (creme claro, texto escuro, em `App.axaml`), e
todo item que usava a cor "Texto" — quase branca à noite — ficava branco sobre creme: foi o defeito das listas acrescentadas na
1.0 (fase do template, pessoa e contato do documento, projeto e responsável da tarefa), que usavam um `TextBlock` simples. Não
volte a fixar essas chaves. Prova por imagem: `-- listas-suspensas` (noite e manhã, três jeitos de escrever o item).

`src/Verao.App/Tema/` tem três arquivos:

- **`Cor.cs`** — a conta de contraste do WCAG e o mínimo de manipulação de
  cor. `Ajustar(cor, fundo, alvo, escurecer)` anda com a luminosidade até o
  contraste alcançar o alvo, sem mexer no matiz nem na saturação.
- **`Paleta.cs`** — as vinte e cinco cores de uma hora qualquer.
- **`Luz.cs`** — troca os pincéis no dicionário do aplicativo, de minuto em
  minuto, e guarda a preferência.

**Três valores por hora, vinte e dois de conta.** Só `fundo`, `superficie` e
`marca` estão escritos nas tabelas de `Paleta.cs`. Todo o resto sai deles. Uma
tabela de 25 cores × 24 horas seria impossível de manter coerente, e o
primeiro erro só apareceria às três da manhã.

**O contraste é condição, não conferência.** Cada cor de texto nasce diluída
no fundo e é puxada de volta até passar. Por isso não existe hora do dia com
texto ilegível: não é que alguém conferiu — é que a cor não conseguiria ter
nascido abaixo do mínimo. Diluir sem puxar de volta é o que produz o terceiro
nível de texto ilegível que quase todo aplicativo tem.

**A marca é escolhida no olho e corrigida na conta.** O terracota da casa
(#BB6F58) é claro demais para receber texto branco. `Paleta` o escurece até o
branco em cima dele dar 5,0 — e às 18h isso devolve exatamente `#A65B44`, o
tom aprovado. A tabela guarda o matiz desejado; o valor final é derivado.

**A virada claro/escuro é um interruptor, não uma transição.** Passar devagar
do claro ao escuro obrigaria o texto a atravessar um cinza-médio em que nada se
lê.

**As tabelas são escritas numa escala fixa; o sol de verdade estica o tempo até
caber nela.** `Tema/Sol.cs` calcula o nascer e o pôr do dia (algoritmo do NOAA,
sem rede e sem serviço) e `Sol.Canonica` traduz a hora do relógio: o nascer de
hoje vira 6h12 e o pôr vira 19h36. Assim **nenhuma das duas tabelas — a das
cores e a do céu — precisou ser reescrita**, e mesmo assim o aplicativo
acompanha a estação. Em dezembro ele clareia mais cedo e escurece mais tarde
porque o dia é mais longo, não porque alguém somou uma hora.

**O lugar sai do fuso horário.** O banco de fusos da IANA traz a coordenada da
cidade de referência de cada zona, e `Assets/fusos.csv` é essa tabela (312
zonas, 10 KB, domínio público). `America/Sao_Paulo` já vem com a latitude de São
Paulo. Não é o endereço exato e não precisa ser: dentro do mesmo fuso o erro é
de minutos — São Paulo contra Belo Horizonte, treze.

Pedir a localização do Windows foi considerado e descartado por ora: um app
Win32 **sem empacotamento não recebe aviso de consentimento próprio**; vale a
chave global "permitir que aplicativos da área de trabalho acessem sua
localização", que muita gente mantém desligada. Custaria uma permissão
assustadora na primeira abertura para ganhar minutos.

**Sem lugar conhecido, ou em latitude polar** (sol da meia-noite, noite polar),
`Canonica` devolve a hora como está — o comportamento antigo, de horas fixas.

**O céu usa os mesmos limites da paleta.** Antes eram 6h00 e 18h30 no céu contra
6h12 e 19h36 nas cores: das 18h30 às 19h36 o aplicativo ficava claro com o céu
já sem sol, mais de uma hora por dia.

**Depois da meia-noite as horas continuam contando** na tabela do escuro
(26 = 02:00), para a interpolação não precisar tratar a virada do dia.

**Nada é recriado quando a cor muda.** É o passo 4 pagando: como todo XAML
usa `DynamicResource`, trocar o pincel no dicionário atualiza quem está na
tela — sem recriar janela, sem perder o que a pessoa está digitando. O
relógio bate a cada minuto e quase sempre não faz nada: se as cores saírem
idênticas depois do arredondamento para byte, ele não escreve.

**`RequestedThemeVariant` acompanha.** O tema do Fluent pinta o que o Verão
não pinta à mão — rolagem do sistema, cursor, menu de contexto. Sem trocar a
variante, essas peças apareceriam brancas no meio da noite.

**Em Configurações há hora, não cor.** Cinco escolhas: seguir o relógio, ou
travar em manhã, tarde, anoitecer ou noite. **Nunca um seletor de cor solto**
— ele quebraria a garantia de contraste em silêncio. A preferência fica em
`%APPDATA%\Verao\aparencia.txt` e não vai para o servidor: é da máquina, não
da pessoa. O mesmo usuário pode querer o escuro no computador do escritório e
o relógio no de casa.

## O céu e a revoada

`Tema/Ceu.cs` é um controle de desenho que fica **atrás de tudo**, como
primeiro filho do `Panel` raiz da janela principal. Ele pinta o céu da hora,
o sol no arco do dia e, quando há gente trabalhando, as andorinhas.

**A regra que protege isto é uma só: nada se mexe onde se lê.** O céu está
atrás; os cartões são opacos e parados. Foi por isso que a translucidez saiu
no passo 3 — com um céu se movendo atrás, cartão translúcido faz o texto
boiar sobre o que estiver passando.

**As andorinhas são um indicador, não um enfeite.** Uma ave por pessoa com o
cronômetro correndo (`registro_tempo` com `fim` nulo, cruzado com `membro`
por `usuario_id`). Escritório parado, céu vazio. É o único lugar do
aplicativo onde se vê o escritório inteiro de uma vez, sem abrir nada.

**Cada ave é uma pessoa, e continua sendo a mesma enquanto voa.** Quem entra
na lista ganha uma; quem sai perde a dela — mas só quando ela chega na borda,
nunca sumindo no meio da tela. **Ao apontar o mouse**, a ave escurece e sai um
rótulo com o nome e a tarefa. É isso que tira a revoada do enfeite: dá para
saber quem está trabalhando em quê sem abrir nada.

**A faixa de voo é a altura da barra de título** (42 px). Abaixo dela começam
os cartões, que são opacos, e uma andorinha que some atrás de uma caixa parece
defeito, não pássaro. O tamanho das aves é medido *na faixa*, não em pixels
soltos: mudar a faixa muda o bando junto.

**A tinta da ave sai do céu, não do tema.** Silhueta escura no céu do dia,
clara no da noite — e quem escolhe é a razão de contraste entre as duas tintas
e a cor do alto do céu naquela hora, a mesma conta que rege a paleta inteira.
Amarrar isto ao modo escuro seria errado: o céu já escurece às dezoito, antes
de qualquer troca de modo, e era ali que a andorinha preta começava a sumir.

**A ave que sai volta logo.** Quem chega à borda não é apagada: renasce do
outro lado, a oitenta e poucos pixels de distância. O número é pequeno de
propósito — nasceu grande (até uma tela inteira) e, com duas pessoas
trabalhando, o céu ficava vazio tempo demais para o indicador significar
alguma coisa.

**O ponteiro chega pela janela, não pelo controle.** O céu está atrás de todo
mundo, inclusive da barra de título, que é quem recebe o mouse ali em cima.
Evento de ponteiro sobe para o pai e nunca desce para o irmão de baixo — então
`MainWindow` escuta no `Root` e repassa com `Ceu.Apontar`.

A contagem sai do **espelho local**, não do servidor: o espelho já tem os
registros de todo o escritório, e uma consulta de rede por causa de um
indicador ambiente seria caro pelo motivo errado. O número atrasa o tanto que
o sincronismo atrasa, e isso é o certo — a revoada mostra o escritório, não o
instante.

**As silhuetas são dado, não código.** `Assets/andorinhas.json` traz catorze
atitudes de voo × dez fases da batida de asa, extraídas de uma malha 3D de
*Hirundo rustica* — projetada, rasterizada e contornada. Nenhum ponto foi
desenhado à mão, e é por isso que a ave continua parecendo andorinha com
trinta pixels: as pontas da asa e as duas serpentinas da cauda estão onde a
geometria as colocou, não onde a mão adivinhou.

Os quadros apontam para a **esquerda**; quem viaja para a direita é
espelhado. Confundir isso faz as aves voarem de ré, e isso já aconteceu uma
vez.

**Duas batidas por segundo, ave de 22 a 38 px.** A atitude percorre a tabela
em círculo a cada ~18 s: a ave vai virando enquanto voa, mostrando mais e
menos envergadura. Sem esse giro ela parece um adesivo deslizando.

**O céu lê a hora da `Luz`, não do relógio do sistema.** Quem travou a
aparência em "noite" tem de ver o céu da noite — não o céu de agora com as
cores da noite por cima. E como o céu desenha as próprias cores (não passa por
`DynamicResource`), ele precisa ser avisado: `Luz.Mudou` é o evento, e ele
dispara a cada minuto mesmo quando nenhuma das vinte e cinco cores mudou,
porque o sol anda de qualquer jeito.

**O relógio de desenho só corre quando há revoada.** Sem ninguém trabalhando
não há nada em movimento, e o céu sozinho muda devagar demais para alguém
notar antes do próximo minuto. Quem pediu ao Windows para reduzir animações
(`SPI_GETCLIENTAREAANIMATION`) não ganha revoada — céu e sol continuam, que
são parados.

## Conferir por imagem: F12

`Tema/Previa.cs`. Dentro do aplicativo, **F12** fotografa a janela como ela
está, uma vez por momento do dia, em `%APPDATA%\Verao\previa\`.

Existe porque conferir cor no olho, na tela em que se programou, não é
conferir: o modo noite só aparece à noite, e ninguém vai ficar acordado até as
três para ver se sobrou um campo branco. As quatro imagens lado a lado mostram
num segundo o que passaria semanas despercebido.

Resolve também dois problemas práticos: a captura do Windows **não pega janela
de processo elevado** (é a proteção UIPI, e é por isso que rodar o
desenvolvimento como administrador atrapalha), e recorte manual nunca sai do
mesmo tamanho duas vezes.

**A espera entre a troca de cor e a foto é obrigatória.** Trocar a chave no
dicionário não pinta nada na hora: sem `RunJobs(Render)` mais uma folga, as
quatro imagens sairiam idênticas — todas com a paleta anterior, porque a foto
aconteceria antes da tinta.

**O atalho não tem botão**, de propósito: é ferramenta de quem faz o
aplicativo, não função de quem o usa. E é registrado em *túnel*, não em bolha,
para funcionar mesmo com o foco dentro de um campo de texto.

A preferência de aparência da pessoa é restaurada num `finally`: a prévia é
para conferir, não para mudar o aplicativo.

## A janela de entrada é também a de "abrindo"

`JanelaEntrada` mostra a logo (`Tema/LogoVerao.cs`, desenhada por código a partir de `Assets/logo-verao.svg`;
o Avalonia não desenha SVG e o SVG tem filtros de sombra) e, quando já há login guardado ou logo após entrar,
**troca o formulário por três passos**: conferindo a conta, trazendo os dados do escritório, abrindo as telas
(`EntradaViewModel.ComecarEtapa`, chamado de `App.AbrirJanelaPrincipalAsync`). Se algo falhar,
`FalharAbertura` volta ao formulário com o motivo. A barra anda por etapa (10/40/70): não há como saber o
tamanho da baixada, então não finge porcentagem. Quem nunca entrou neste computador vê o formulário direto
(`Sessao.TemSessaoGuardada`). Foto: `dotnet run -c Release -- entrada-real`.

## O ícone

`Assets/verao.ico` é um sol se pondo — céu de fim de tarde, o disco cortado ao
meio pela linha do horizonte, e a terra no mesmo terracota `#A65B44` da marca.

O anterior tinha **548 bytes**: uma resolução só, esticada pelo Windows em
todo lugar onde ela não servia. O novo traz **dez tamanhos** (16 a 256),
gerados a partir de um desenho de 1024 px com supersample de 4× e reduzidos um
a um. É por isso que a borda arredondada fica limpa a 16 px em vez de serrilhada.

O desenho é deliberadamente grosso — céu, disco, horizonte, nada mais. A
andorinha ficaria irreconhecível abaixo de 32 px, e ícone que só funciona
grande não é ícone.

**A logo nova** (de outubro de 2026; a fonte é `Assets/logo-verao.svg`, copiada da
pasta de identidade visual do Studio Pluma) substituiu o sol se pondo. O ícone
antigo ficou em `Assets/verao.antes-da-logo-nova.ico`. O `.ico` é gerado pela
`.previa` (`dotnet run -c Release -- icone <pasta>`, um PNG por tamanho, depois
empacotados à mão) e NÃO por um conversor de SVG, por duas razões: o SVG usa
filtros de sombra, que o Avalonia não desenha, e em 16 ou 32 px o traço de 6
(de 160) vira meio pixel. A versão pequena (até 32 px) engrossa os traços e
tira a sombra; a partir de 48 px a sombra volta. Se a logo mudar, mude também a
função `ArteDaLogo` da `.previa`, que é a transcrição à mão do SVG. O traço da
logo (`#AF5141`) é quase o terracota da marca (`#A65B44`): **não use a logo
sobre o cabeçalho terracota** (contraste 1,03 — só o disco amarelo apareceria).

## Senha esquecida: código no e-mail, e não link

O Verão é um aplicativo de computador, não um site. O caminho comum da
recuperação de senha — link no e-mail que abre uma página onde a pessoa
escolhe a senha nova — obrigaria a hospedar uma página só para isso, e ainda
deixaria a pessoa **terminando no navegador o que começou no aplicativo**.

Então usa-se o código: `/auth/v1/recover` manda seis dígitos por e-mail,
`/auth/v1/verify` com `type: "recovery"` troca o código por uma sessão de
verdade, e `PUT /auth/v1/user` grava a senha nova já autenticado. Tudo dentro
da janela de entrada, sem navegador e sem registrar protocolo no Windows.

**Quem termina fica logado.** Não faz sentido pedir que digite de novo a senha
que acabou de escolher.

**O aplicativo nunca diz se a conta existe.** `PedirRecuperacaoAsync` responde
igual para e-mail cadastrado e não cadastrado — se dissesse "esta conta não
existe", qualquer pessoa descobriria quem tem conta no Verão testando
endereços.

**Isto depende de uma configuração no painel**, e sem ela o e-mail chega sem o
código: o modelo "Reset Password" precisa conter `{{ .Token }}`. E enquanto o
envio for o nativo do Supabase (2 por hora no projeto inteiro), a terceira
pessoa que esquecer a senha no mesmo dia não recebe nada.

## O espelho é cifrado

`%APPDATA%\Verao\espelho-<id>.db` guarda o escritório inteiro: projetos,
contatos, telefones, documentos, horas. Aberto, ele era um SQLite comum —
qualquer pessoa que alcançasse o arquivo lia tudo num programa gratuito, sem
senha. Agora é SQLCipher.

**A chave.** Sorteada uma vez por escritório (`ChaveDoEspelho`), guardada em
`chave-<id>.dat` ao lado do banco e cifrada com DPAPI no escopo do usuário —
a mesma proteção do `sessao.dat`. Copiar os dois arquivos para outra máquina
não adianta: lá a chave não decifra.

**O que isto protege e o que não protege.** Protege o arquivo que sai da
máquina: backup na nuvem, pen drive, disco de computador vendido, outra conta
de usuário no mesmo Windows. **Não protege** contra alguém já dentro da conta
do Windows com a máquina destravada — ali o DPAPI decifra para quem pedir,
porque é isso que ele existe para fazer. Para esse caso valem o BitLocker e a
tela de bloqueio, e nenhum código substitui os dois.

**A conversão do que já existe não apaga nada.** Seria tentador apagar o
espelho e baixar de novo, já que ele parece ser só cópia do servidor. Não é:
**ele carrega a fila do que ainda não subiu**. Quem trabalhou sem internet e
fechou o aplicativo tem alterações que existem só ali, e apagar perderia o
trabalho dessa pessoa — em silêncio, e justamente na atualização que promete
cuidar melhor dos dados. Por isso `Cifra.ConverterSePreciso` usa
`sqlcipher_export`: `PRAGMA rekey` só troca chave de banco já cifrado, não
converte um aberto.

**A troca é feita para trás:** o original vira `.aberto.bak` antes de o
cifrado assumir o nome. Se a energia cair no meio, há um arquivo íntegro dos
dois lados — nunca um vazio no lugar certo.

**Falhar não impede de abrir.** Sem DPAPI disponível, ou se a conversão der
errado, o banco segue aberto como antes e a próxima execução tenta de novo.
Um escritório sem cifra é pior que com; um escritório que não abre é pior que
os dois.

**O pacote mudou:** `Microsoft.Data.Sqlite.Core` mais
`SQLitePCLRaw.bundle_e_sqlcipher`. O pacote cheio traz o SQLite comum, que não
sabe cifrar.

**Correção do 46 (`servidor/47_bloqueio_horas_fila_atrasada.sql`).** A fila de envio
guarda uma entrada por linha e sobe o estado do momento; cronômetro iniciado e
parado antes de a fila rodar sobe como hora já fechada. O 46 recusava isso e,
pior, a linha recusada travava a abertura do app ("Não é seguro recarregar tudo").
O 47 aceita linha nova fechada se começou nos últimos 2 dias e não termina no
futuro. `ErroServidor` agora mostra a frase do gatilho (42501) em vez da genérica.

## Pedido de correção de horário, e o administrador mexe nas horas de todos

(`servidor/48_solicitacao_correcao_tempo.sql`, `RepositorioSolicitacoes`,
`SolicitacoesViewModel`/`SolicitacoesView`, `TempoViewModel.SalvarComoPedido`.)
Substitui a regra de antes ("quem não é administrador não mexe em horário"): agora ele
**pede**, e um administrador decide.

- **Quem não é administrador, ao corrigir uma hora sua**, muda tarefa, descrição e local
  na hora (`AtualizarTarefaDescricaoELocal`) e, se mudou dia ou horário (comparado ao
  MINUTO: o formulário só tem hora e minuto), nasce um pedido em `solicitacao_tempo` com
  o horário de antes, o pedido e um motivo opcional. A hora fica como estava até a
  aprovação. Tudo se valida ANTES de gravar: horário inválido não deixa a tarefa trocada.
  Pedir de novo a mesma hora reescreve o pedido pendente, não empilha.
- **O servidor continua barrando horário** (46/47): o pedido não contorna a trava, é o
  caminho oficial. Quem aprova é administrador, que passa pela trava. **Aprovar não é uma
  função do servidor**: o app do administrador grava o horário na hora e marca o pedido
  (duas gravações; se só uma chegar, o pedido fica pendente e aprovar de novo dá no mesmo).
  Hora que ainda corria no pedido: só o início muda; hora já parada: o fim que ela tem.
- **Quem vê o quê** (RLS): o administrador, os pedidos do escritório; os demais, só os
  próprios. Pedir só para hora SUA e só nascendo pendente; só administrador decide. Quem
  pediu pode mexer no pedido SÓ enquanto pendente: o upsert (`INSERT ... ON CONFLICT`)
  cai no "alterar" se a primeira tentativa chegou e a resposta se perdeu.
- **Ninguém apaga pedido pelo aplicativo** (sem DELETE). Hora excluída: o servidor apaga
  os pedidos dela em cascata e o aviso de remoção leva ao espelho; por isso a lista e o
  contador só consideram pedido cuja hora existe (JOIN), e NÃO se apaga o pedido daqui
  (viraria um DELETE sem permissão e travaria a fila). Decididos há mais de 45 dias saem da lista.
- **A tela "Solicitações"** fica abaixo de Tempo, para todos (o administrador decide, os
  demais acompanham). O Tempo avisa o administrador ("N pedidos aguardando") e marca a
  linha de quem pediu ("correção pedida").
- **O administrador corrige e exclui horas de qualquer pessoa** (`RegistroTempoViewModel
  .PodeMexer`; antes só se olhava) e, no "+ lançamento", escolhe DE QUEM é a hora
  (`PessoaDoFormulario`, padrão a pessoa do filtro, senão ele). A política de
  `registro_tempo` já deixava o escritório inteiro gravar, e o gatilho do 46 deixa
  administrador passar: não foi preciso mudar o servidor para isso.

## Telas que só o administrador vê

**Precificação** e **Entradas/Saídas** nem aparecem na lista para quem não é
administrador (como o Custo Fixo). É decisão de TELA: o servidor ainda deixa o escritório
ler essas tabelas (`entradas_saidas` e `tipo_projeto` têm política "do escritório"), então
o dado está no espelho de todos. Esconder de verdade é política no servidor, e mexe no robô
do WhatsApp (`n8n_lancamentos`) e no Briefing, que lê `tipo_projeto`. Sem sessão (só o
pré-visualizador), `MainViewModel` mostra tudo.

**Correção do 48 (`servidor/49_solicitacao_tempo_decisao_do_admin.sql`).** O app sobe tudo por upsert, e o Postgres confere a política de INSERT na linha proposta antes de ver que ela já existe. Toda tabela em que OUTRA pessoa altera a linha precisa de política de INSERT que aceite essa alteração, senão dá "sem permissão" sem chegar ao UPDATE. Foi assim que a recusa/aprovação do administrador não subia.

**Item de checklist órfão trava a abertura (corrigido na 0.9.13).** Apagar tarefa (`ExcluirTarefa`, `ExcluirProjeto`, `RemoverModelo`) não apaga os itens dela no espelho local, que não tem chave estrangeira. O item ficava na fila de envio, o servidor recusava (`checklist_item_tarefa_id_fkey`) e `BaixarTudoAsync` se recusava a recarregar ("Não é seguro recarregar tudo"). `SubirGravacaoAsync` agora tira da fila o item cuja tarefa não existe localmente, sem apagar a linha. Mesma armadilha pode existir em outra tabela filha: ao criar uma, pense no que sobra na fila quando o pai some. NÃO provado com um teste do `.previa`.


## Gravação recusada pelo servidor: desfaz e avisa, nunca fica presa (1.0)

Antes, uma gravação que o servidor recusava ficava na fila para sempre, e a abertura do
aplicativo se recusava a recarregar ("Não é seguro recarregar tudo"): foi o que travou a
Duda (item de checklist órfão) e a Ana (gravação de tela de administrador depois de perder
o admin). Agora:

- **Recusa definitiva = desfazer.** `ErroServidor.Definitiva` é verdadeira para 42501
  (permissão, inclusive as frases escritas nos gatilhos), 23xxx (regra do banco: chave
  estrangeira, valor repetido, campo obrigatório) e 22xxx (dado que não cabe no tipo).
  `Espelho.DesfazerRecusaAsync` busca a linha no servidor e a copia para o local (ou apaga
  do local, se o servidor não a conhece), com os gatilhos desligados — senão o próprio
  desfazer entraria na fila — e dispara `Recusou`. A tela mostra o motivo por 25 segundos
  (`Abertura.AnotarRecusa`).
- **A lista de "definitivas" é curta DE PROPÓSITO. Não a aumente.** Desfazer por engano
  apaga o trabalho de alguém. Ficam de fora, e continuam tentando de novo: sem internet,
  429, 5xx, 401 e **coluna/tabela que o servidor ainda não conhece** (PGRST204, 42703,
  42P01) — que é o aplicativo chegando antes do SQL, e a cura é rodar o SQL, não jogar
  fora o que a pessoa fez. Quem acrescentar um código novo à lista precisa de um caso em
  `dotnet run -c Release -- recusa` provando que o trabalho não se perde.
- **403 não é "sessão vencida".** `NaoAutenticado` é só 401, ou 403 que não seja 42501.
  Antes todo 403 renovava o login e repetia a gravação, e cada gravação recusada gastava
  um pedido de login por volta do sincronismo, até o servidor responder "Request rate
  limit reached". Era essa a causa da mensagem que apareceu ao recusar uma solicitação.
- **Sobras de antes não sobem sozinhas.** Ao abrir, o que já estava na fila
  (`Espelho.SegurarSobras`) fica retido: pode ser trabalho de dias atrás, que sobrescreveria
  o que os colegas fizeram depois. O app abre normalmente, sem apagar nada
  (`AtualizarAsync`, não `BaixarTudoAsync`, que se recusa a rodar com sobras), e depois de
  entrar `SobrasDialog` pergunta: enviar, descartar ou decidir depois. **Esc e fechar
  significam "decidir depois", nunca "descartar"**: numa pergunta em que um lado perde
  trabalho, a tecla de escape não pode ser um dos lados.
- `Resultado.Desfeitos` faz a tela se refazer depois de um desfazer: o banco local mudou, e
  a tela ainda mostra a alteração recusada.
- A prova é `dotnet run -c Release -- recusa` (servidor simulado, banco e sessão
  descartáveis em `%TEMP%`; nada toca o espelho do escritório, a sessão guardada ou o
  servidor real). Foi conferida com o defeito de propósito: voltando `NaoAutenticado` ao
  antigo, os casos A5 e A6 falham. O SQL do servidor não é exercido por ela.

## A andorinha é a pessoa, não a tarefa

`Ceu` identifica cada ave por `PessoaNoCeu.Chave` (o id da pessoa; `MainViewModel` usa o
`usuario_id`, ou o nome se não houver); a tarefa vai em `Rotulo`, que só aparece ao apontar o
mouse. Antes a identidade era o texto "nome · tarefa": trocar de tarefa criava uma ave nova e
a antiga só saía ao chegar na borda, e a pessoa aparecia duas vezes. Quem troca de tarefa
fica com a mesma ave; só o rótulo muda. Duas pessoas com o mesmo nome continuam sendo duas
aves (ids diferentes). A prova é `dotnet run -c Release -- andorinhas`.

## Linha criada ao abrir uma tela: id fixo, e nunca gravar ao ler

`Repositorio.IdDaLinhaDoMembro` dá à linha de produtividade de cada pessoa sempre o mesmo id.
Com id sorteado, dois computadores que abrem o Custo Fixo antes de o espelho trazer as
linhas criam cada um o seu conjunto, e o servidor (sem regra de uma linha por pessoa)
guarda os dois: foi assim que o Custo Fixo da Manu mostrou todo mundo em dobro.

**Ler nunca grava (feito na 1.0).** `ObterPrecificacaoConfig` devolve o padrão (2.0, id vazio) só
na memória; a linha nasce em `SalvarMarkup`. Antes, abrir a tela com o espelho vazio criava uma
segunda linha e o servidor (`precificacao_config_unica`) recusava: foi a causa do erro da Ana.
`SincronizarLeadsComBriefing` usa id fixo por resposta (`IdDoLeadDaResposta`), e
`SincronizarProdutividadeComEquipe` **não faz nada com a equipe vazia** (espelho que ainda não
baixou apagaria todas as linhas, e o apagar subiria ao servidor). Prova: `-- leituras`.
Quem criar outro método que grava ao abrir uma tela precisa de id fixo e de um caso nessa prova.

**Cópia do que a recusa desfez.** `Espelho.DesfazerRecusaAsync` guarda a linha, como a pessoa a
deixou, na tabela `recusa_copia` do banco (cifrado; nunca num arquivo solto ao lado). Ficam as
últimas 200. Ainda não há tela para recuperar: por enquanto serve de rede de segurança.

## Tutoriais: um guia passo a passo por tela, com o botão destacado (1.0)

**DESLIGADOS por decisão do dono (14/11/2026)**: `Catalogo.Ligado = false`. Nenhuma tela abre guia e o botão "?" some; o código fica. As provas `-- tutoriais` e `-- tutorial-cartao` ligam a chave sozinhas. Para religar, mude o padrão em `Catalogo.cs`.

`src/Verao.App/Tutoriais/Catalogo.cs` tem o guia de cada tela, achado pelo **título da seção do
menu** (`NavSection.Title`): **tela nova no menu precisa de tutorial no catálogo** (a prova
`dotnet run -c Release -- tutoriais` falha se faltar). Cada tutorial é uma apresentação (o `Resumo`) e uma
lista de passos `P(alvo, texto)`. O Verão escurece a área da tela, abre uma janela de luz em volta do controle do
passo e põe um balão com Pular, Voltar e Próximo (no último, Concluir). `GuiaDoTutorial` (a camada) e
`GuiaDeAlvos` (acha o controle) fazem isso; `MainViewModel` guarda o passo.

- **O alvo é o que a pessoa VÊ**, não onde o controle mora: `botao:+ projeto` (botão, caixa de marcar ou aba com
  esse texto), `campo:+ nova tarefa` (caixa de texto com esse texto de sugestão) ou `nome:CampoMetaSemana`
  (um `Name`). Assim nenhuma tela carrega marcação própria. Vazio = só texto, no meio da tela.
- **Controle fora de vista vira passo de só texto, nunca erro** (um botão que só aparece com algo escolhido).
- **Renomear um botão quebra o destaque em silêncio**, por isso a prova confere que TODO alvo do catálogo existe
  de verdade no código das telas (`Content="..."`, `PlaceholderText="..."`, `Name="..."`). Mudou o texto de um botão que o
  guia cita? Mude no catálogo também.
- A área escura engole os cliques: durante o guia a tela de trás não responde. O guia procura o controle só no
  CONTEÚDO da tela, nunca no menu. A prova também tira fotos reais da janela em cada caso (`capturas/guia-*.png`).
- `Tutorial.Chave` é o nome gravado no servidor (`tutorial_visto`, SQL 51): **nunca renomeie uma chave já
  publicada**. Para o guia voltar a aparecer para todos depois de mudar o texto, suba a `Versao`.
  `ServicoTutorial` fica QUIETO se não conseguir saber o que a pessoa viu (rede, tabela ausente): mostrar tudo de
  novo a cada falha seria pior que não mostrar. "Pular" só esconde até o app reabrir; "Concluir" grava que viu. O
  botão "? Como usar esta tela" do menu funciona sempre.

## Sons (1.0)

**Em 16/11/2026 o dono ouviu os 12 e tirou UM: "não salvou / sem internet" (`error_003`).** Ficam 11 (clique, ligar, desligar, tarefa
concluída, cronômetro iniciar e parar, mensagem, menção, pedido de correção, guia aberto e concluído). Recusa de gravação e queda de
conexão agora só mostram a mensagem na tela, sem som. Não volte a pôr som nesses dois casos sem pedido dele.

`Tema/Sons.cs`: `Sons.Tocar(Som.X)` em qualquer ação nova que mereça som, SEM tocar em abrir ou
fechar tela (decisão do dono). Volume fixo baixo (`Sons.Volume`), aplicado nas amostras ao
carregar; toca por winmm/PlaySound de MEMÓRIA NÃO GERENCIADA (o PlaySound assíncrono lê do
ponteiro depois que a chamada volta; um `byte[]` comum poderia ser movido pelo coletor). Nunca
lança: som não pode derrubar nada. O clique e o interruptor são globais
(`Sons.LigarAosBotoes`, em `App`): não coloque som em botão por botão. Arquivo novo vai em
`Assets/Sons` e entra no mapa `Sons.NomeBase`; os da Kenney (CC0) mantêm a licença ao lado.
**O endereço do recurso usa o nome do ASSEMBLY (`avares://Verao/...`), não o do projeto (`Verao.App`).** Com o do projeto
nenhum som tocava: o arquivo nunca era achado, o erro era engolido de propósito e a prova passava porque só conferia o
arquivo no disco. Hoje ela confere (`Sons.RecursoExiste`) que o aplicativo ACHA o recurso embutido. Qualquer
`AssetLoader`/`avares://` novo tem o mesmo cuidado. Prova: `dotnet run -c Release -- sons`.

## Acompanhamento por projeto (1.0)

Aba **Acompanhamento** da tela do projeto: reuniões, propostas de layout e e-mail mensal
(`servidor/52`, tabelas `reuniao` e `acompanhamento_projeto`).

- **O número da reunião (VÍDEO 1, PRESENCIAL 2) é CALCULADO por `Numeracao.Numerar`, nunca gravado.**
  Dois computadores que registram ao mesmo tempo gravariam o mesmo número; calculando, a conta é a mesma.
  Apagar uma reunião renumera as seguintes de propósito.
- **`acompanhamento_projeto.id` É o id do projeto**: no máximo uma linha por projeto, e quem cria ao mesmo
  tempo cria a mesma linha. `ObterAcompanhamento` não grava (devolve 0 e 0 sem linha).
- **O e-mail mensal é só texto para copiar** (o Verão não envia e-mail) e sai SÓ da ficha aberta; a tela mostra
  "para quem e de qual projeto" ao lado do texto. `EmailMensal.Montar` é rascunho: o dono revisa o texto.
- **Política de acesso de tabela filha: conferir `empresa_id` NÃO basta.** O `WITH CHECK` também tem de exigir que o
  PAI (`projeto`) seja do mesmo escritório; o teste de servidor pegou a falta disso no 52. **Corrigido para TODAS as
  tabelas em `servidor/54_pais_do_mesmo_escritorio.sql`** (aplicado em 14/11/2026): um gatilho genérico, gerado das
  chaves estrangeiras que existem, recusa com 23503 qualquer referência a registro de outro escritório. **Tabela
  nova com chave estrangeira: rode `select instalar_conferencia_de_pais();` no fim da migração dela** (idempotente) —
  senão ela nasce com o furo. Ficam de fora, de propósito, pai = `empresa`/`perfil` e `sugestao_voto`. Prova:
  `servidor/teste_pais_do_escritorio.py` (mostra o furo ANTES e a recusa DEPOIS).
- Excluir projeto apaga reuniões e propostas **do espelho local** também (o espelho não repete a cascata do servidor).


## Conversas: chat da equipe e comentários (N1, SQL 58, 1.0)

**Feito: o chat geral ("Conversa", em Gestão de Equipe) e os comentários do projeto (aba "Conversa") e da tarefa (bloco
"Conversa" no painel).** Emojis: feitos (abaixo). **Anexos: decidido NÃO ter (16/11, dono): a conversa é só texto.** Janela de 90 dias: feita (abaixo). **GIF: decidido FICAR FORA da 1.0 (16/11, dono).** Aviso do Windows: feito (abaixo). Nada mais pendente do chat da 1.0
(ver `PLANO-1.0.md`, seções 15 e 17). O painel da tarefa que abre pelo **Cronograma não tem conversa** (aquela tela não
conhece quem está logado); o do quadro de Tarefas tem.

- **Uma tabela para as três conversas** (`mensagem`, com `escopo` = geral, projeto ou tarefa) e **um marcador de leitura
  por pessoa e conversa** (`leitura_conversa`). "Não lida" = mensagem de OUTRA pessoa, não apagada, depois do marcador.
- **Nunca se apaga a linha, nem no servidor nem aqui.** Apagar marca `apagada` e esvazia o texto; o servidor nem concede
  DELETE. Um DELETE local entraria na fila, seria recusado, e o "desfazer" traria a mensagem de volta. Projeto e tarefa
  apagados levam as mensagens por cascata NO SERVIDOR (e o aviso de remoção as tira daqui); enquanto isso nada as conta
  ou lista, porque tudo parte de um projeto ou tarefa que ainda exista.
- **Só o autor edita e apaga a própria** (decisão do dono: o administrador NÃO modera). Quem escreve "(editada)" é o
  servidor (`mensagem_proteger`), não o relógio do computador. Moderação, se um dia for preciso: `update ... set apagada = true`
  no SQL Editor, pelo dono do produto.
- **Instantes não se comparam como texto** (mesma regra do cronômetro): a ordem, o "não lida" e o marcador são
  conferidos em C#. O marcador de leitura tem **id fixo** por pessoa e conversa (`IdDaLeitura`) e **só grava se avança**:
  abrir a conversa de novo, sem nada novo, não escreve (desenhar a tela não pode gravar).
- **A conversa NÃO espera quem digita.** `RecarregarTudo` adia tudo enquanto há cursor numa caixa de texto, e quem está num
  chat está sempre com o cursor na caixa; por isso `MainViewModel.AtualizarConversa` roda ANTES dessa espera.
  `ConversaViewModel.Carregar` só lê e nunca toca no rascunho, e atualiza a lista no lugar (não a refaz).
- **Aviso:** selo com o número no menu (`NavSection.NaoLidas`), som de mensagem (`Som.MensagemNova`) e, se foi para mim,
  o de menção (`Som.Mencao`). A primeira conta ao abrir só guarda o ponto de partida: abrir o aplicativo não toca som.
  **O som é por MENSAGEM ainda não anunciada (`_avisadas`), nunca por "a contagem de não lidas subiu"** (17/11/2026): contar a
  subida fazia qualquer leitura desfeita (servidor recusou o marcador) virar um som sem fim, porque a MESMA mensagem voltava a
  parecer nova a cada volta. Prova: `-- conversa-tela` 3k-3m.
- **O marcador de leitura tem id FIXO por pessoa e conversa, e a conversa geral se chama "geral" em TODO escritório**, então uma conta
  em dois escritórios tinha o MESMO id nos dois; ao ler o chat do segundo, o upsert esbarrava no marcador do primeiro e o servidor
  recusava (42501), o aplicativo desfazia, e o ciclo (e o som) nunca acabava (17/11/2026, a conta que o dono pôs na ESCRITORIO DE EXEMPLO).
  **`servidor/60_leitura_conversa_id_por_escritorio.sql`** corrige NO SERVIDOR (funciona com toda versão instalada): se o id que chega
  já é de outro escritório, um gatilho lhe dá um id derivado do id e do escritório. A regra única (escritório, pessoa, conversa) já
  existia. **Regra geral: id determinístico que não inclui o escritório colide entre os escritórios de uma conta.** Outros ids
  determinísticos do projeto (`IdDoVoto` das sugestões, que são globais; fases, leads, linhas de membro, todos amarrados a algo que já
  é de um escritório só) não têm esse problema.
  **O espelho local acha o marcador pela PESSOA e pela CONVERSA, nunca pelo id** (`MarcarConversaComoLida`: atualiza, e só cria se não
  há nenhum): depois do 60, o servidor devolve o marcador do segundo escritório com id derivado, e gravar com o id fixo esbarrava na
  unicidade local ("UNIQUE constraint failed: leitura_conversa.usuario_id, conversa") DENTRO da troca de tela, o erro era engolido e o menu
  "Conversa" não abria, sem uma linha no registro (17/11/2026). Prova: `-- conversas` 10a-10d (reproduz o erro exato).
  **`MainViewModel.AtualizarConversa` nunca deixa um erro escapar** (loga em `Registro` e segue): ela roda dentro de
  `OnSelectedSectionChanged`, e uma exceção ali, num setter ligado a binding, o Avalonia engole — a tela simplesmente não troca. Regra
  geral: **código que roda dentro de um setter de propriedade ligado à tela não pode lançar.** Prova: `-- conversa-tela` 8a.
- **Menção** (`Mencoes.Extrair`, pura): `@Nome` inteiro, ou o primeiro nome SE for único; com duas "Ana", "@Ana" sozinho
  não escolhe ninguém. Não vale no meio de palavra (e-mail não menciona). Os ids vão na própria mensagem.
- **O mesmo componente em três lugares** (`ConversaView.Modo`): "pagina" (menu, com cabeçalho), "aba" (aba do projeto, sem
  cabeçalho, ocupa a altura) e "bloco" (painel da tarefa, altura limitada a 320 px: a lista rola dentro e o painel por fora).
  Não ponha a conversa dentro de um `ScrollViewer` de aba: ela já rola sozinha.
- **O que está à vista conta como lido** (`MainViewModel.AtualizarConversa`): o chat aberto, a aba Conversa do projeto aberto
  e o painel da tarefa aberto (`ProjetosViewModel.ConversaVisivel`, `TarefasViewModel.ConversaVisivel`). Os selos: no menu
  (só o chat geral), na aba do projeto e no cartão da tarefa (`TarefaViewModel.ComentariosNaoLidos`; o quadro refaz os cartões a
  cada recarga, então `TarefasViewModel._naoLidas` guarda a conta e o selo nasce junto). Selo no CARTÃO DO PROJETO: ainda não.
- **Emojis** (`Verao.Core/Modelos/Emojis.cs`, `SeletorDeEmojiViewModel`, `SeletorDeEmojiView`): o Avalonia desenha emoji COLORIDO
  com a fonte do Verão, usando a fonte de emoji do Windows como reserva (provado por imagem: `-- emoji-vista`); não precisa
  embutir fonte. O seletor é uma lista CURTA (212, a dedo) com busca em português sem acento. Regras que não se enxergam:
  **sem bandeiras** (o Windows as desenha como "BR" em letras); **símbolo que nasceu como texto** (❤ ☀ ⚠ ✔ ✏ ⚙ ➡...)
  **precisa de U+FE0F** para sair colorido, e `Emojis.Normalizar` o acrescenta (escreva a lista sem pensar nisso, a prova 8g
  confere); **sem tons de pele nem sequências com junção**: o seletor do Windows (tecla Windows + ponto) funciona na caixa e
  cobre o resto. O conteúdo do menu do seletor é montado NO CÓDIGO (`ConversaView.axaml.cs`), com o `DataContext` posto à mão,
  para os bindings não dependerem de herdar o contexto por dentro do menu. Os **recentes** (24) ficam em
  `%APPDATA%\Verao\emojis-recentes.txt`: é da máquina, não do escritório. `ConversaViewModel.RecentesDoAplicativo` só é
  definido pelo aplicativo (`App.AbrirJanelaPrincipalAsync`); as provas não o definem e nada vai ao disco. O limite de 4000
  caracteres conta unidades UTF-16 (um emoji conta 2): é mais rígido que o do servidor (pontos de código), então nunca estoura lá.
- **O computador guarda só 90 dias de conversa** (`Espelho.JanelaDasMensagens`). Mensagem é o dado que mais cresce e todo
  computador tem cópia de tudo. Três peças, e as três precisam existir juntas: (1) **`BaixarTudoAsync` pede
  `mensagem` com `criada_em=gte.<hoje - 90 dias>`** (as demais tabelas descem inteiras; `leitura_conversa` também); (2) **a poda**
  (`PodarMensagens`), uma vez por execução, no primeiro `AtualizarAsync`, tira o que ficou mais velho que a janela
  (conta por DIA com um dia de folga, por causa dos fusos) e **nunca toca no que ainda está na fila de envio**; (3) **"Ver
  mensagens mais antigas"** mostra as que já estão aqui e, quando acabam, `Espelho.BaixarMensagensAntigasAsync` busca 150
  no servidor (só daquela conversa, `criada_em=lt.<a mais antiga daqui, com microssegundos>`). O que veio assim fica até a
  próxima abertura do aplicativo, quando a poda o tira. O botão só some quando o servidor devolve menos de uma página
  (`_historicoAcabou`); sem rede ele avisa e continua lá.
  **Quem grava no banco local com os gatilhos desligados usa `_gravacaoLocal`** (`lock`): o sinalizador `baixando` é um
  só no banco, e dois blocos ao mesmo tempo (a volta do sincronismo e a busca de antigas) deixariam o primeiro a acabar
  religar os gatilhos no meio do segundo, e as mensagens velhas entrariam na fila de envio como se a pessoa as tivesse
  escrito. **Não ponha `await` dentro desse `lock`.** `ConversaViewModel.BuscadorDeAntigas` é estático e o aplicativo o define
  ao abrir o escritório; nulo (as provas) = sem botão de buscar. Consequência que não se enxerga: quem passa mais de 90 dias
  sem abrir o aplicativo só vê como "não lida" o que veio nos últimos 90 dias. Prova: `dotnet run -c Release -- janela-mensagens`
  (servidor simulado; o pedido real ao PostgREST não foi exercido contra o Supabase, só a forma dele).
- **Avisos do Windows** (`Verao.Core/Modelos/AvisosDeConversa.cs` decide; `Verao.App/Tema/AvisosDoWindows.cs` mostra;
  `MainViewModel.AvisarDoWindows` liga as duas). A regra (pura, provada em `-- conversas` 9a-9u e `-- conversa-tela` 6a-6o):
  **Desligado** não avisa nada, nem menção; **menção** a mim sempre avisa, em qualquer conversa, EXCETO se a conversa está
  na minha frente (janela em uso E conversa aberta); **mensagem comum** só avisa se for do chat da equipe, o nível for
  "Todas" e eu não a estiver vendo; **comentário de projeto ou de tarefa sem menção NÃO avisa** (fica o selo e o som);
  várias mensagens da mesma conversa viram UM aviso. Escolhas em Configurações > "Avisos do Windows", **só neste computador**
  (`avisos.txt`, como os sons): três níveis (todas, só menções, desligados) e "mostrar o texto" (desligado, o aviso não diz o
  que a mensagem diz). O selo e o som do Verão NÃO mudam com isso, e o aviso do Windows é mudo para não tocar duas vezes.
  Detalhes que não se enxergam:
  * **A identidade.** O Windows só entrega aviso a quem tem identidade. O Velopack 1.2 dá ao Verão instalado
    `velopack.StudioPluma.Verao` (processo e atalho do menu Iniciar), e o pacote `Microsoft.Toolkit.Uwp.Notifications` faz o
    resto (grava a identidade em `HKCU\Software\Classes\AppUserModelId` e um ativador COM que aponta para o `Verao.exe`;
    o desinstalador do Velopack chama `MostradorDeAvisosDoWindows.Desinstalar` para limpar). Rodando por `dotnet run` não há
    atalho e o aviso sai com o nome do executável de desenvolvimento.
  * **O projeto passou a ser `net10.0-windows10.0.17763.0`** (e a `.previa` também, senão ela não referencia o app). O pacote
    puxa `System.Drawing.Common` 4.7.0, que o NuGet acusa como vulnerabilidade crítica (NU1904): o `Verao.App.csproj` fixa a
    10.0.0, que vence a dele. **Se um dia o aviso 1904 voltar, é aqui.**
  * **O clique** chega por `MostradorDeAvisosDoWindows.AoClicar` (uma PROPRIEDADE, não um evento: só a janela principal de agora
    escuta; com evento, cada janela refeita ao trocar de escritório deixaria a antiga escutando). A inscrição é cedo,
    em `Program.Main`, porque um aviso clicado com o Verão FECHADO abre o executável e o clique chega logo depois; ele espera em
    `ChaveDoCliquePendente` até a janela existir. `MainViewModel.AbrirConversa(chave)` abre a conversa (chat, projeto na aba
    Conversa, ou painel da tarefa) e traz a janela à frente.
  * **Só avisa com o Verão aberto** (inclusive minimizado). Fechado, nada chega: não há envio do servidor para o computador.
    Quem está em mais de um escritório só recebe na volta de segurança de 5 min (o Realtime não recebe o cabeçalho).
  * **Prova: a regra, não a tela.** O Avalonia sem janela não tem aviso do Windows; `-- aviso-real [instalado] [manter]` na
    `.previa` mostra UM aviso de verdade pelo mesmo código e desfaz o registro. Quem confirma que ele chegou é o registro de
    eventos (`Microsoft-Windows-PushNotification-Platform/Operational`: "Toast ... is delivered to velopack.StudioPluma.Verao"),
    não a chave de configurações de notificação, que não aparece de forma confiável.
- **Lista limitada a 150 mensagens** na tela, com "Ver mensagens mais antigas": a lista não é virtualizada (altura variável).
- Lições do servidor aplicadas: chave primária própria nas duas tabelas (a composta derrubou a entrada no 56) e
  `instalar_conferencia_de_pais()` (a mensagem não aponta para projeto de outro escritório).
- Provas: `servidor/teste_conversas.py` (o servidor), `-- conversas` (regras, menções, não lidas, fusos) e
  `-- conversa-tela` (o ViewModel, o selo, o som e as imagens).

## Fases = grupos de templates (M4, 1.0)

Uma FASE é um grupo de templates (`modelo_grupo`; o template aponta por `modelo.grupo_id`). O projeto
contrata fases (`projeto_fase`, id FIXO por projeto e fase: `Repositorio.IdDaFaseContratada`). Regra:
**template de fase não contratada não é aplicado**, e a regra mora em `Repositorio.AplicarModelo` (lança), não
só na tela. Template sem fase sempre pode. O ESTADO da fase (falta, em andamento, executada) é CALCULADO
das tarefas (`Fases.Estado`), nunca gravado. Desmarcar a fase NÃO apaga tarefas que já existem. Apagar a
fase NÃO apaga os templates (ficam sem fase). Prova: `dotnet run -c Release -- fases`.
**A tela Templates é uma hierarquia** (`ModelosViewModel.Grupos`): cada fase é um cartão com os templates dela dentro, recuados, e
no fim vem o grupo "Sem fase" (`FaseDoTemplateViewModel.SemFase`, que não se renomeia nem se apaga). Arrastar um template para outro
cartão chama `MoverModeloParaFase`, que grava e muda as listas NO LUGAR. O arrastar (`ModelosView.axaml.cs`) segue o do
Acompanhamento: apertar numa linha começa o arrastar, soltar sem sair do lugar é um clique que abre o template, e **a mudança só
é feita DEPOIS que o arrastar acaba**, nunca dentro do evento de soltar (refazer a lista ali destrói as linhas que o evento usa).
Perto da borda da lista o arrastar rola ela. A caixa "Fase" dentro do template aberto continua existindo. Prova: `-- fases` 9a-9l
e a imagem `fases-arrastando.png`; **o gesto do mouse em si (DoDragDropAsync) não roda sem janela de verdade: confira à mão**.
**Renomear a fase não refaz a lista de fases** (`ModelosViewModel.RenomearFase`): o nome é confirmado de DENTRO da caixa de texto
(Enter ou sair do campo), e refazer a lista nesse momento destrói a caixa que está tratando a tecla — o Avalonia lançava
`NullReferenceException` e o Verão fechava (16/11/2026). Regra geral: **um manipulador de tecla ou de foco dentro de um item de
lista não pode esvaziar e reencher a lista a que o item pertence.** Os casos 8a-8d da prova chamavam `ConfirmarNome` direto e nunca
viram isso; 8j-8m apertam Enter e saem do campo NA TELA.


## Editor de documentos dentro do Verão (1.0)

Aba Documentos > "Editar aqui" (administrador) e "Abrir .docx para editar" (todos). Peças:

- **A página** (`editor-prova/pagina/verao.jsx`, React + `@docx-editor.dev` Apache-2.0) é GERADA e fica embutida
  em `src/Verao.App/Editor/Pagina/`. Mexeu no `.jsx`? Rode `npm run build-verao` dentro de `editor-prova`
  (compila e copia). Nunca edite o `editor.js` à mão. NÃO use pacote `@docx-editor.dev/pro` (pago).
- **`ServidorDoEditor`**: servidor local só em 127.0.0.1, 3 arquivos FIXOS, só GET, confere o Host. Existe porque o
  WebView2 recusa módulos por `file://` e o `NavigateToString` tem limite de ~2 MB. Não amplie o que ele entrega.
- **`PonteDoEditor`** (`IPonteDeEdicao`): C# -> página por `InvokeScript`, página -> C# por mensagem JSON. Os testes
  usam uma ponte de mentira (`-- editor-documentos`). **Janela nativa não aceita nada desenhado por cima**: por isso
  os campos ficam num painel AO LADO, nunca num flyout sobre o editor.
- **Campo = texto `{{...}}` realçado** (`w:highlight`), inserido como texto comum (herda fonte/tamanho/cor) e só
  DEPOIS destacado, e a seleção é colapsada com uma seta (senão o próximo campo substitui o anterior).
  `Docx.Preencher` tira o realce dos trechos preenchidos. Campos por pessoa: `equipe.NOME.campo`, `contatos.NOME.campo`.
- **Rascunho em memória** (`Rascunho`, a cada 3 s): a tela é recriada ao trocar de seção do menu.
- Sem WebView2 (`Webview2.Instalado()`): mensagem clara; "Baixar" continua servindo para editar no Word.
- Provas: `-- editor-documentos`, `-- campos-por-pessoa`, `-- documentos-reais`; e, com tela de verdade,
  `editor-prova/ProvaWebView` e `editor-prova/ProvaTelaReal` (abrem janela real; **não fotografe a tela inteira**).
- **Cores do editor = as do Verão, e acompanham a hora.** `PonteDoEditor.AplicarTemaAsync` lê as chaves da paleta
  (`Fundo`, `Superficie`, `Marca`...) do dicionário do aplicativo e as manda a `window.verao.tema`, que troca as variáveis
  CSS do editor (`--doc-*` e as HSL do tema dele) por um `<style id="tema-verao">`. Reenvia a cada `Luz.Mudou` SÓ se algo
  mudou. O PAPEL do documento não é trocado (ele mostra o documento como vai sair). Variável nova do editor que destoar:
  acrescente-a ao mapa em `verao.jsx` e rode `npm run build-verao`.
- Os avisos de licença do editor ficam em `Assets/Licencas/editor-de-documentos/` e devem acompanhar o aplicativo.
