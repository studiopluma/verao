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
bloqueio de edição simultânea.

Planejados, ainda como tela de plano: Documentos, Financeiro, Arquivos.

### Coisas conhecidas e adiadas

- **Uma conta pertence a um escritório só.** Permitir dois é possível e está
  descrito em `servidor/LEIA-ME.md`, mas apaga a regra de acesso que foi
  provada — exige refazer `teste_isolamento.py` inteiro.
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
