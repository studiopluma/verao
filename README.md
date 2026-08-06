# GEA — Gestão de Escritório de Arquitetura

Aplicativo desktop para Windows. .NET 10 + Avalonia UI.

## Como rodar

Abra o PowerShell na pasta do projeto e:

```powershell
cd C:\Dev\GEA
dotnet run --project src\GEA.App
```

A primeira execução demora um pouco (baixa as dependências). As seguintes são rápidas.

## Estrutura

```
GEA.slnx              Arquivo da solução — lista os projetos
src/
  GEA.App/            Interface. Tudo que aparece na tela.
    Views/            Telas em XAML (o desenho)
    ViewModels/       Lógica de cada tela (o comportamento)
    Themes/           Estilos visuais compartilhados
  GEA.Core/           Regras de negócio e modelos. Não conhece a tela.
  GEA.Data/           Banco de dados SQLite. Leitura e gravação.
```

A separação existe para que a lógica do escritório não fique presa dentro de botões.
Se um dia a interface mudar, `GEA.Core` continua valendo.

## Estado atual

Marco zero. A janela abre com a barra lateral dos sete módulos previstos.
Nenhum módulo foi construído — as listas na tela são apenas o plano.

## Próximo passo

Módulo de Tarefas: banco SQLite, modelo de projeto e tarefa, e o quadro Kanban.
