# GEA — contexto para quem for continuar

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
commitada de propósito — é pública por natureza, viaja dentro do `GEA.exe`, e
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

## Convenções de código

**Tudo em português.** Classes, métodos, propriedades, tabelas, colunas,
commits, comentários. `Repositorio`, `ListarTarefasDoQuadro`, `modelo_tarefa`.
Não existe `TaskRepository` nem `GetAllAsync` aqui, e introduzir um cria duas
línguas no mesmo arquivo.

**SQL visível, sem ORM.** `Microsoft.Data.Sqlite` e PostgREST na mão. O
aplicativo precisa ser leve e o SQL precisa ser legível por quem for auditar as
regras de acesso. Não instale Entity Framework.

**Comentários explicam por quê.** Se o comentário puder ser deduzido lendo a
linha seguinte, apague-o. Os comentários bons deste repositório contam o que
deu errado antes: "sem isto, a linha baixada fica invisível para qualquer busca
por identificador — some sem erro nenhum".

**Zero avisos.** `dotnet build GEA.slnx` termina com `0 Warning(s)`. Um aviso
tolerado vira dez, e o décimo primeiro é o que importava.

**Datas como texto ISO** no SQLite, para não depender do idioma da máquina.

---

## Estrutura

```
GEA.slnx
publicar.ps1              Gera publicado\GEA.exe (arquivo único, ~150 MB)
CLAUDE.md                 Este arquivo
README.md                 O que o aplicativo faz, do ponto de vista de quem usa

servidor/                 O que roda no Supabase
  01..11_*.sql            Rodados em ordem, uma vez cada. Nunca reescreva um
                          arquivo já aplicado: acrescente um novo.
  LEIA-ME.md              Por que cada regra existe e o que os testes provaram
  teste_*.py, teste_*.cs  Programas soltos (ver "Testes", abaixo)

src/
  GEA.Core/               Modelos e regras puras. Não conhece tela nem banco.
    Cronograma.cs         O cálculo da corrente de tarefas. Coração do produto.
    CalendarioTrabalho.cs Dias úteis, fins de semana, folgas
  GEA.Data/               SQLite local + conversa com o servidor
    Repositorio*.cs       Leitura e gravação
    Servidor/             Sessao, Espelho, TempoReal, Tranca, Importacao
  GEA.App/                Avalonia. Views (XAML) + ViewModels (comportamento)
    Themes/Shell.axaml    Todos os estilos. Classes como "bento", "linhaLista"
```

---

## As cinco decisões que explicam o resto

### 1. O aplicativo lê do banco local e escreve no banco local

Nenhuma tela espera o servidor. Existe um **espelho** SQLite por escritório em
`%APPDATA%\GEA\espelho-<id>.db`. Gatilhos do próprio SQLite anotam cada linha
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
voltar, sem botão de "continuar assim mesmo": o GEA trabalha direto no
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
real.

Para rodar um `.cs`: crie um `.csproj` de console referenciando `GEA.App` (ou
`GEA.Data`) e chame `dotnet run`. Organizá-los num projeto único é uma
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

Renderize e olhe. Com `Avalonia.Headless` + `Skia` dá para capturar a janela
num PNG sem tela física. Defeitos que só aparecem assim e já apareceram aqui:
texto branco sobre fundo branco, marca cortada pelo preenchimento, faixa
tapando o título, lista espremida em meia tela.

**A armadilha do `DockPanel`**, cometida duas vezes: filho sem `DockPanel.Dock`
encosta à esquerda com a largura que couber. Só o último filho preenche. Duas
visões alternadas precisam de um `Panel` em volta.

---

## Estado atual

Funcionais: Projetos, Tarefas (Kanban), Contatos, Equipe, Cronograma (Gantt),
Modelos, conta e escritório com convite, sincronismo em tempo real com bloqueio
de edição simultânea.

Planejados, ainda como tela de plano: Tempo, Documentos, Financeiro, Arquivos.

### Coisas conhecidas e adiadas

- **Uma conta pertence a um escritório só.** Permitir dois é possível e está
  descrito em `servidor/LEIA-ME.md`, mas apaga a regra de acesso que foi
  provada — exige refazer `teste_isolamento.py` inteiro.
- **Convite não vai por e-mail.** Precisa de Edge Function e provedor de SMTP.
- **A coluna `prazo` continua no banco** com o último valor escrito antes de o
  prazo virar calculado. Ninguém a lê para exibir.
- **Os modelos importados vêm sem duração nem dependência.** Foi decisão do
  dono deixar isso para ajuste manual, na visão de Gantt da tela de Modelos.

---

## Publicar

```powershell
cd C:\Dev\GEA
.\publicar.ps1 -Atalho      # gera publicado\GEA.exe e o atalho
.\publicar.ps1 -Leve        # ~30 MB, exige .NET 10 na máquina
```

Instalar em outra máquina é copiar o `GEA.exe`. O Windows vai avisar que
protegeu o PC, porque o arquivo não é assinado — é esperado. Ver
`OneDrive\GEA\Instalar o GEA.txt`, escrito para quem vai receber.
