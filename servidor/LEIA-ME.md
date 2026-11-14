# Servidor — Supabase

Esta pasta contém tudo que roda no servidor, e o aplicativo depende dela por
inteiro: sessão, sincronismo, aviso em tempo real e regras de acesso.

Os arquivos numerados são rodados **em ordem, uma vez cada**. Nunca reescreva
um que já foi aplicado — acrescente um novo. Se um deles ficar de fora, a tela
correspondente falha em silêncio no sincronismo, que é o pior jeito de falhar.

## O que você precisa fazer (uma vez)

1. Crie uma conta em https://supabase.com — não precisa cartão.

2. Crie um projeto novo. **Duas escolhas são irreversíveis sem recriar tudo:**
   - **Região: `South America (São Paulo)`.** Com CPF e endereço de clientes,
     manter os dados no Brasil simplifica muito a conversa de LGPD.
   - **Senha do banco:** guarde num gerenciador de senhas. Ela não é usada
     pelo aplicativo, mas é a chave mestra do seu banco.

3. No painel, abra **SQL Editor** e rode os arquivos **nesta ordem**, um de
   cada vez, conferindo que cada um terminou sem erro:
   - `01_esquema.sql`
   - `02_acesso.sql`
   - `03_funcoes.sql`
   - `05_reforco.sql`
   - `06_correcao_convite.sql`
   - `08_id_dia_e_config.sql`
   - `09_sincronismo.sql`
   - `10_tempo_real.sql`
   - `11_modelos.sql`
   - `12_tempo.sql`
   - `13_fechar_funcoes.sql`
   - `14_perfil_so_nome.sql`

   O `04_conferencia.sql` não altera nada: só mostra se as proteções estão no
   lugar. O `07_limpar_testes.sql` remove as contas de teste depois.

   Os dois `auditoria_*.sql` também não alteram nada — são conferência, e
   devem ser rodados a cada tabela ou função nova.

4. Vá em **Project Settings → API** e me passe:
   - **Project URL** (algo como `https://xxxx.supabase.co`)
   - **anon / public key**

## O que já foi aplicado no servidor do escritório

A lista acima é a receita para montar um servidor do zero. Esta seção é outra
coisa: o estado do servidor que está em uso hoje.

**Do `01` ao `13`, todos aplicados.** O `12_tempo.sql` entrou em
**14/08/2026** e o `13_fechar_funcoes.sql` em **09/09/2026**; os anteriores
vieram junto com os módulos que os pediram.

O `13` saiu de uma auditoria, e não de um módulo novo: o papel `anon` podia
executar quatro funções, porque no PostgreSQL função nasce executável por
`PUBLIC` — e `anon` é membro de `PUBLIC`, então o `revoke ... from anon` do
`02_acesso.sql` não bastava. Não havia vazamento (as funções chamáveis dependem
de `auth.uid()`, nulo para visitante), mas toda função nova nasceria aberta do
mesmo jeito. A última linha do arquivo é a que importa: `alter default
privileges ... revoke execute on functions from public`.

Vale a pena manter isto em dia, e o motivo é prático: um arquivo escrito e não
aplicado não dá erro em lugar nenhum. A tela funciona na máquina de quem
desenvolveu, o sincronismo empilha na fila em silêncio, e a única pista é a
faixa de recado na janela — que ninguém lê quando não está procurando. Ao
aplicar um arquivo novo, acrescente uma linha aqui.

## O que você NUNCA deve me passar nem colocar no aplicativo

A chave **`service_role`**. Ela ignora todas as regras de acesso desta pasta —
quem a tiver lê e apaga os dados de todos os escritórios. Ela existe só para
uso no painel e em servidor confiável.

A chave `anon` é pública por natureza: ela vai dentro do `GEA.exe` e qualquer
pessoa consegue extraí-la. **A segurança não vem de escondê-la** — vem das
políticas em `02_acesso.sql`, que dizem ao banco quais linhas cada pessoa pode
ver. É por isso que essas políticas foram testadas antes de existir tela.

## Como as regras foram verificadas

`teste_isolamento.py` sobe um PostgreSQL de verdade, aplica os três arquivos e
simula dois escritórios com quatro contas. Ele confere, entre outras coisas:

- que cada escritório enxerga apenas os próprios contatos, projetos e empresa
- que ninguém consegue ler, alterar, apagar ou **plantar** dado no escritório alheio
- que quem não fez login não lê absolutamente nada
- que o convite só funciona para o e-mail convidado, uma única vez, e vence
- que quem não é administrador não consegue convidar
- que **nenhuma tabela** ficou sem proteção ou sem política

Rodar o teste exige um PostgreSQL local; `00_supabase_falso.sql` imita o
mínimo do Supabase (o esquema `auth` e a função `auth.uid()`) para que os
mesmos arquivos possam ser testados fora dele.

## Duas coisas que só o teste contra o servidor real revelou

**O visitante não autenticado tinha permissão de tabela.** As políticas já
barravam tudo — leitura voltava vazia, gravação era recusada —, mas a
concessão padrão do Supabase ao papel `anon` continuava ali. O
`05_reforco.sql` a remove: agora é preciso duas falhas simultâneas para
vazar dado, não uma.

**O código do convite não era gerado.** A versão original usava
`gen_random_bytes()`, da extensão pgcrypto, que no Supabase mora num schema
separado — fora do caminho de busca que as funções fixam de propósito, como
proteção contra sequestro de schema. O `06_correcao_convite.sql` troca por
`gen_random_uuid()`, que é do próprio PostgreSQL, sem extensão, com a mesma
qualidade de aleatoriedade.

Nenhuma das duas apareceu no laboratório. Apareceram ao rodar contra o
servidor de verdade — que é o motivo de o teste existir.

## Uma terceira, que só o espelho revelou

**Duas tabelas não tinham identificador próprio.** `dia_sem_trabalho` e
`config` nasceram com chave composta — um dia por escritório, uma configuração
por escritório —, o que é a modelagem correta se olhar só para elas. Mas o
espelho local sincroniza toda tabela pelo identificador da linha, e essas duas
seriam as únicas exceções. O `08_id_dia_e_config.sql` dá identificador às duas
e rebaixa a chave natural a restrição de unicidade: a garantia é a mesma, e
some a exceção. Foi testado sobre a estrutura antiga, com dado dentro,
conferindo que nada se perde e que rodar duas vezes não estraga.

## Decisões que valem registro

**Cada linha carrega `empresa_id`.** É repetitivo, mas torna a regra de acesso
uma comparação direta, sem passeio por outras tabelas. Regra simples é regra
que dá para provar.

**`with check` além de `using`.** O primeiro filtra o que se lê; o segundo
impede gravar linha carimbada com outra empresa. Sem ele, dá para inserir
dado dentro do escritório alheio — e esse caso está no teste.

**Criar empresa e aceitar convite são funções, não políticas.** Quem acabou de
criar a conta ainda não pertence a empresa nenhuma, então nenhuma política o
deixaria inserir nada. As funções rodam com privilégio e fazem a checagem
explicitamente, uma condição por vez.

**Convite tem código de 48 caracteres aleatórios, prazo de 14 dias e uso
único**, e é conferido contra o e-mail de quem aceita. Só o código não basta.

**A hora trabalhada é um intervalo, e a duração não é coluna** (`12_tempo.sql`).
Guardar o total ao lado das duas pontas criaria duas respostas para a mesma
pergunta, e a errada seria justamente a que ninguém lembrou de atualizar. É a
mesma regra que já vale para o prazo da tarefa.

**O banco recusa o intervalo invertido**, e essa é a única regra do módulo de
horas que não dá para deixar só na tela: uma correção digitada errada viraria
hora negativa no total do mês. Vale lembrar que o espelho local **não** tem esse
`check` — uma linha inválida grava aqui e é recusada lá, aparecendo na faixa de
recado da janela principal em vez de sumir.

**Um cronômetro aberto por pessoa**, garantido por índice único parcial. Sem
ele, o mesmo aplicativo aberto em duas máquinas contaria a mesma hora duas
vezes e o relatório do mês diria o dobro. O espelho local não repete esse
índice, e o comentário em `EsquemaEspelho.cs` explica por que não deve repetir.

**Apagar a tarefa apaga as horas dela.** Hora sem tarefa não é relatório de
nada e ficaria pendurada para sempre, sem tela que a mostrasse. Já a conta que
sai do escritório **não** leva as horas junto: o trabalho aconteceu, então
`usuario_id` fica nulo e o registro permanece.

## Duas coisas possíveis que ficaram para depois

Nenhuma das duas é impedimento técnico. Ficaram de fora por decisão, e o
motivo importa mais que a decisão.

**(Feito em 14/11/2026: SQL 56, ver `CLAUDE.md`. O texto abaixo é o plano original, mantido pelo porquê.)**

**Uma conta em mais de um escritório.** Hoje `perfil` liga uma conta a
exatamente uma empresa, e `empresa_do_usuario()` devolve um único valor. É por
isso que toda política é uma comparação de igualdade — e regra simples é regra
que dá para provar, que foi o ponto de partida deste servidor.

Para permitir dois, o vínculo vira tabela própria (`perfil` sem `empresa_id`,
mais uma tabela de participação), e as políticas passam de `empresa_id =
empresa_do_usuario()` para `empresa_id in (select ...)`. A segurança continua
de pé: ninguém alcança escritório de que não participa. O que muda é que a
consulta deixa de ser naturalmente de um escritório só — cada leitura precisa
dizer de qual. No aplicativo isso é barato, porque o `Espelho` monta as URLs em
dois lugares apenas (`BaixarTudoAsync` e `SubirGravacaoAsync`); o custo real é
a tela de escolher escritório e **refazer o `teste_isolamento.py` inteiro**,
já que a regra provada deixa de existir.

**Convite enviado por e-mail, em vez de código copiado.** A chave capaz de
disparar e-mail em nome do projeto é a `service_role`, e ela não pode entrar no
`GEA.exe` — é a única regra que não se negocia aqui. O caminho é uma Edge
Function: o aplicativo chama com o token de quem está logado, a função confere
que é administrador, cria o convite e envia. A chave fica no servidor.

Dois números que decidem a viabilidade: o envio nativo do Supabase é de **2
mensagens por hora**, o que não serve; com provedor próprio de SMTP o limite
padrão sobe para **30 por hora**, ajustável. Um link que abrisse o GEA direto
exigiria registrar o esquema `gea://` no Windows, o que só vale depois de haver
instalador.

## Um limite do plano gratuito que vale lembrar

Projeto sem uso por **7 dias é pausado**. Com o escritório em uso diário não
acontece, mas se o GEA ficar parado umas férias, a primeira abertura depois vai
falhar até o projeto ser reativado pelo painel.
