# Política de assinatura de código

Os instaladores e programas do Verão publicados em `verao.studiopluma.org` são assinados digitalmente para que o
Windows mostre o nome do editor e para provar que o arquivo não foi alterado depois de gerado.

> Assinatura de código gratuita fornecida pela [SignPath.io](https://signpath.io), com certificado da
> [SignPath Foundation](https://signpath.org). *(Valerá a partir da aprovação do projeto pela SignPath Foundation.)*

## O que é assinado

Somente o que é compilado a partir do código deste repositório, num servidor de compilação (GitHub Actions) público:
o executável `Verao.exe`, suas bibliotecas e o instalador `StudioPluma.Verao-win-Setup.exe`.
Nada é assinado a partir da máquina de um desenvolvedor, e nenhum binário de terceiros é assinado com este
certificado.

## Quem decide

| Papel | Quem |
|---|---|
| Autores e mantenedores | Mayckon Vares (conta GitHub `studiopluma`) |
| Revisores e aprovadores de assinatura | Mayckon Vares |

Toda versão assinada é aprovada manualmente por um aprovador antes da assinatura.

## Privacidade

Veja [PRIVACY.md](PRIVACY.md). O Verão só se conecta à internet para sincronizar com o servidor do escritório do
usuário (Supabase) e para procurar atualizações em `verao.studiopluma.org`; não transfere informação a outros
sistemas sem que o usuário peça.
