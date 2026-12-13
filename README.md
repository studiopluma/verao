# Verão

Gestão de escritório de arquitetura para Windows: projetos, tarefas em quadro e em cronograma (Gantt),
controle de horas, financeiro, contatos, briefing de clientes, documentos a partir de modelos do Word e
conversa da equipe. Um produto do [Studio Pluma](https://studiopluma.org).

- **Baixar:** <https://verao.studiopluma.org> (instalador para Windows, com atualização automática).
- **Privacidade:** veja [PRIVACY.md](PRIVACY.md).
- **Assinatura do instalador:** veja [CODE_SIGNING_POLICY.md](CODE_SIGNING_POLICY.md).

## Código aberto

O código do Verão é livre, sob a **GNU General Public License v3.0 ou posterior** (veja [LICENSE](LICENSE)).
Você pode usar, estudar, modificar e redistribuir, e quem redistribuir uma versão modificada também precisa
abrir o código dela sob a mesma licença.

**O nome e a identidade não são livres.** A licença cobre o código, não a marca: "Verão", "Studio Pluma" e os
logotipos são do Studio Pluma. Veja [MARCA.md](MARCA.md) para o que pode e o que não pode.

## Compilar

Pré-requisitos: Windows 10 ou superior e o [SDK do .NET 10](https://dotnet.microsoft.com/download).

```powershell
dotnet build Verao.slnx
dotnet run --project src\Verao.App
```

O aplicativo conversa com um servidor Supabase. A chave pública (`anon`) que vai no código só dá acesso ao que as
regras de acesso de [`servidor/`](servidor/) permitem, e esse é o desenho de propósito. Para rodar o seu próprio
servidor, aplique em ordem os arquivos `servidor/NN_*.sql` num projeto Supabase seu e troque a URL e a chave no
código. Os arquivos `servidor/teste_*` são provas soltas que rodam contra um servidor de teste.

Como o código é organizado, e as decisões que não se enxergam lendo um arquivo por vez, está em
[CLAUDE.md](CLAUDE.md) e em [docs/DESENVOLVIMENTO.md](docs/DESENVOLVIMENTO.md).

## Contribuir

Veja [CONTRIBUTING.md](CONTRIBUTING.md). Falhas de segurança: escreva para contato@studiopluma.org, sem abrir uma
issue pública.

## Licenças de terceiros

Veja [NOTICE.md](NOTICE.md).
