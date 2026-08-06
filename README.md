# GEA — Gestão de Escritório de Arquitetura

Aplicativo desktop para Windows. .NET 10 + Avalonia UI.

## Como rodar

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
    Assets/Fonts/     Poppins embutida no aplicativo
  GEA.Core/           Modelos e regras. Não conhece a tela nem o banco.
  GEA.Data/           SQLite: esquema, migrações e repositório.
```

## Onde ficam os dados

O banco é um arquivo único em `%APPDATA%\GEA\gea.db`, fora da pasta do
projeto — assim atualizar o aplicativo nunca apaga o trabalho.

Para começar do zero, feche o aplicativo e apague esse arquivo. Na próxima
abertura ele é recriado com os dados de exemplo.

## Estado atual

**Módulo de Tarefas — funcional.**

- Quadro Kanban com colunas roláveis
- Arrastar cartões entre colunas, com gravação no banco
- Criar coluna, renomear com duplo clique no nome
- Criar tarefa digitando no rodapé da coluna e pressionando Enter
- Cartões com código do projeto, prioridade, prazo, responsável e progresso do checklist
- Prazo vencido marcado em terracota em qualquer coluna
- Coluna que encerra o trabalho grava a data de conclusão automaticamente

**Demais módulos** — apenas a tela de plano, sem funcionalidade.

## Próximos passos do módulo de Tarefas

1. Painel de edição da tarefa: descrição, prioridade, prazo, responsável, checklist
2. Cadastro de projetos e filtro do quadro por projeto
3. Reordenar cartões dentro da mesma coluna
4. Excluir tarefa e coluna pela interface
