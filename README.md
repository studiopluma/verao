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

O esquema se atualiza sozinho: cada mudança entra como uma versão nova em
`GEA.Data/Esquema.cs`, e bancos antigos passam por todos os passos que faltam.
Versões anteriores nunca são reescritas.

## Estado atual

**Módulo de Tarefas — funcional.**

Quadro:

- Colunas dividem a largura da janela; a janela recusa larguras que cortariam alguma
- Arrastar cartões entre colunas, com cópia do cartão presa ao ponteiro
- Criar coluna, renomear com duplo clique, apagar com confirmação
- Criar tarefa digitando no rodapé da coluna e pressionando Enter
- Prazo vencido pinta o cartão inteiro de terracota, em qualquer coluna
- Coluna que encerra o trabalho grava a data de conclusão automaticamente

Painel de edição (clique em um cartão):

- Título, descrição, projeto, responsável, prioridade e prazo
- Checklist com marcar, editar, adicionar e remover itens
- Excluir a tarefa, com confirmação
- Sem botão salvar: cada campo grava ao sair dele
- Fecha com Esc, com o X ou clicando fora

**Demais módulos** — apenas a tela de plano, sem funcionalidade.

## Próximos passos

1. Módulo de Projetos: cadastro com nome, código, cliente e situação
2. Filtrar o quadro por projeto
3. Reordenar cartões dentro da mesma coluna
4. Módulo de Cronograma (Gantt) sobre a mesma base de dados
