# Verão na Microsoft Store — caminho "EXE hospedado"

A Store não guarda o programa: ela lista o Verão e, quando alguém clica em
Instalar, baixa o instalador **do nosso site** e o roda em modo silencioso.
Por isso a atualização continua sendo a do Velopack (botão "Atualizar app").

> Regras e preços da Microsoft mudam. Confira cada item no Partner Center
> antes de pagar ou enviar algo.

## O que falta do lado do senhor (eu não consigo fazer)

1. **Conta de desenvolvedor** em <https://partner.microsoft.com/dashboard>
   (tipo "Individual" ou "Empresa"; verificam identidade e e-mail).
2. **Assinatura do instalador.** É o item que decide tudo: a Store recusa
   `.exe` sem assinatura de autoridade confiável.

   **ATENÇÃO — o Azure Artifact Signing NÃO serve para quem está no Brasil.**
   A página oficial (consultada em 05/10/2026) diz que os certificados de
   confiança pública só saem para organizações nos EUA, Canadá, União
   Europeia, Reino Unido, Austrália, Nova Zelândia, Japão, Coreia do Sul,
   Singapura, Suíça, Noruega e Israel, e para desenvolvedores individuais
   apenas nos EUA e Canadá. O fato de existir região "Sul do Brasil" no Azure
   não muda isso: é onde o serviço roda, não quem pode usá-lo. O que sobra:
   comprar certificado de assinatura de código de uma autoridade (Sectigo,
   DigiCert, SSL.com), que desde 2023 exige chave em token físico ou em
   serviço de nuvem, e costuma pedir CNPJ para o tipo OV; **ou** o caminho
   MSIX, em que a própria Microsoft assina e não se compra certificado.
3. **Imagens:** ícone 300×300, 1 a 10 capturas de tela (as da pasta
   `.previa\capturas` servem de base — eu refaço no tamanho certo).
4. **Página de privacidade** no site (o Verão guarda e-mail, nome e dados de
   trabalho do escritório; a Store exige o endereço). Eu redijo o rascunho,
   mas quem responde por ele é o senhor — vale uma revisão jurídica.
5. **Conta de teste** para o revisor entrar: como o cadastro é aberto
   ("Criar conta" / "Criar escritório"), basta a pessoa criar o próprio; ainda
   assim se informa no envio um e-mail e senha de demonstração.

## O que já está pronto do meu lado

- `empacotar.ps1 -Versao X -Assinatura caminho\assinatura.json` assina o
  instalador e o programa, e deixa uma cópia imutável em
  `publicar-site\loja\X\StudioPluma.Verao-Setup-X.exe`.
- Cadastro de contas dentro do app (cada escritório cria o seu).
- Atualização automática testada (0.9.3 → 0.9.4).

## Regra de ouro dos endereços

A Store grava o endereço **e a impressão digital** do instalador. Se o
arquivo mudar sob o mesmo endereço, a instalação quebra para todos.

- `…/loja/0.9.4/StudioPluma.Verao-Setup-0.9.4.exe` — **nunca** sobrescrever.
- Ao subir uma versão nova, **não apague** as pastas `loja\` antigas do site
  (o `publicar-site` local só tem a da versão atual; suba por cima, sem
  "sincronizar apagando").
- Cada versão nova só precisa ser reenviada à Store se o senhor quiser que a
  *primeira instalação* já saia nela; quem já instalou se atualiza sozinho.

## Passo a passo do envio

1. Partner Center → **Apps e jogos → Novo produto → Aplicativo EXE ou MSI**.
2. Reservar o nome **Verão** (ou "Verão — Studio Pluma", se estiver tomado).
3. **Pacotes:** informar o endereço da cópia imutável, tipo `EXE`, arquitetura
   `x64`, idiomas `pt-BR`, e os parâmetros de instalação silenciosa. Para o
   instalador do Velopack o parâmetro é `--silent` — **testar antes** numa
   máquina limpa: `StudioPluma.Verao-Setup-X.exe --silent` deve instalar sem
   nenhuma janela e sem pedir administrador.
4. **Listagem:** textos abaixo, capturas, ícone, categoria *Negócios* ou
   *Produtividade*, classificação etária (questionário; não há conteúdo
   sensível), URL de privacidade e de suporte.
5. **Notas para a certificação:** conta de teste e o aviso de que o programa
   instala por usuário, sem administrador, e atualiza a si mesmo.
6. Enviar. A análise costuma levar de poucos dias a mais de uma semana.

## Texto da listagem (rascunho)

**Nome:** Verão

**Resumo (até 100 caracteres):**
Gestão de projetos, tempo, equipe e financeiro para escritórios de arquitetura.

**Descrição:**
O Verão reúne num só lugar o que um escritório de arquitetura usa todo dia:
projetos e tarefas em quadro, cronograma, controle de horas por tarefa,
equipe, contatos, documentos, briefing de clientes, precificação e
financeiro com entradas, saídas, previsões e categorias.

Funciona mesmo sem internet: o trabalho é salvo no computador e sincroniza
com o escritório assim que a conexão volta. Cada escritório tem a sua conta,
e quem entra vê apenas os dados do seu próprio escritório.

**Recursos:**
- Quadro de tarefas, projetos e cronograma
- Cronômetro de horas por tarefa, presencial ou remoto
- Equipe, contatos, documentos e arquivos
- Briefing e acompanhamento de clientes
- Financeiro: entradas, saídas, previsões, gráficos e categorias
- Funciona offline e sincroniza sozinho
- Atualiza-se automaticamente

## Antes de enviar — checklist

- [ ] Conta no Partner Center aprovada
- [ ] Assinatura configurada e `empacotar.ps1 -Assinatura …` rodou sem erro
- [ ] Instalador testado com `--silent` em máquina limpa
- [ ] Cópia `loja\X\` publicada no site e abrindo no navegador
- [ ] Página de privacidade no ar
- [ ] Capturas e ícone nos tamanhos pedidos

---

# Caminho escolhido: pacote MSIX (a Microsoft assina, sem certificado)

Decidido em 05/10/2026. Tudo acima sobre EXE hospedado e certificado fica como
registro da alternativa; o caminho em uso é este.

## Como a atualização funciona em cada canal

| Canal | Quem atualiza | Botão "Atualizar app" |
|---|---|---|
| Site (`Setup.exe`, Velopack) | o próprio Verão | procura, baixa, reinicia |
| Microsoft Store (MSIX) | a Store, sozinha em segundo plano | abre a página de atualizações da Store |

O Verão sabe em qual canal está (`Atualizador.EmPacoteDaLoja`) e se comporta de
acordo. No pacote da Store o Velopack fica desligado: a pasta do pacote só o
Windows altera.

Cada versão nova na Store é um envio novo no Partner Center, com certificação
(de horas a alguns dias). O site continua instantâneo.

**Quem já tem o Verão do site e instala o da Store fica com dois Verões no
computador**, cada um com a sua pasta de dados. Nada se perde (tudo vem do
servidor), mas convém desinstalar um deles.

## Passo a passo

1. Criar a conta no Partner Center e **reservar o nome "Verão"**.
2. Em *Gerenciamento do produto → Identidade do produto*, copiar três valores:
   `Package/Identity/Name`, `Package/Identity/Publisher` e
   `Package/Properties/PublisherDisplayName`.
3. Gerar o pacote (a versão vem do `.csproj`; o quarto número é sempre 0):

   ```powershell
   cd C:\Dev\GEA
   .\empacotar-msix.ps1 -Nome '<Name>' -Publicador '<Publisher>' -NomePublicador '<PublisherDisplayName>'
   ```

   O arquivo sai em `lancamentos-loja\`. Sem os três valores o script gera um
   `-rascunho.msix`, que serve só para conferir o empacotamento (já foi
   conferido: gera 48,7 MB sem erro) e que a Store recusa.
4. No Partner Center, criar o envio, subir o `.msix`, preencher a listagem
   (texto acima) e enviar.

O script nunca apaga nada: cada empacotamento usa uma pasta de trabalho com a
hora no nome e, se já existir um pacote da mesma versão, o novo ganha a hora no
nome em vez de sobrescrever.

## O que NÃO foi testado

- **Instalar o pacote e abrir o Verão por ele.** Um pacote sem assinatura não
  instala fora da Store; o primeiro teste real é a própria certificação. Se o
  app abrir diferente, a causa mais provável é gravação em pasta protegida —
  `%APPDATA%\Verao` é redirecionada pelo Windows para dentro do pacote, o que
  deve funcionar sem mudança, mas não foi visto.
- **O ícone** vem do `verao.ico` (máximo de 128 px úteis). Serve nos tamanhos
  pequenos; a arte grande da listagem (300×300) precisa de um desenho maior.
