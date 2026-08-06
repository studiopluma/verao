using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace GEA.App.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    public ObservableCollection<NavSection> Sections { get; } =
    [
        new NavSection
        {
            Title = "Tarefas",
            Subtitle = "Quadro Kanban das atividades do escritório.",
            Planned =
            [
                "Colunas configuráveis com arrastar e soltar",
                "Cartões com projeto, responsável e prazo",
                "Templates de tarefa reutilizáveis por tipo de projeto",
                "Filtro por projeto e por responsável"
            ]
        },
        new NavSection
        {
            Title = "Cronograma",
            Subtitle = "Visão Gantt dos projetos ao longo do tempo.",
            Planned =
            [
                "Barras por tarefa com início, fim e progresso",
                "Dependências entre tarefas",
                "Marcos de entrega",
                "Mesma base de dados do Kanban"
            ]
        },
        new NavSection
        {
            Title = "Tempo",
            Subtitle = "Contador de horas trabalhadas por projeto.",
            Planned =
            [
                "Cronômetro manual por tarefa",
                "Detecção de inatividade pelo mouse e teclado",
                "Registro do aplicativo em uso durante o expediente",
                "Relatório de horas por projeto e por período"
            ]
        },
        new NavSection
        {
            Title = "Contatos",
            Subtitle = "Clientes, fornecedores e colaboradores.",
            Planned =
            [
                "Cadastro com CPF/CNPJ, endereço e dados de contato",
                "Vínculo de contatos a projetos",
                "Histórico de interações",
                "Busca rápida"
            ]
        },
        new NavSection
        {
            Title = "Documentos",
            Subtitle = "Geração de documentos a partir dos dados cadastrados.",
            Planned =
            [
                "Modelos .docx com campos substituíveis",
                "Preenchimento automático com dados de contato e projeto",
                "Contratos, propostas, memoriais e recibos",
                "Exportação em .docx e .pdf"
            ]
        },
        new NavSection
        {
            Title = "Financeiro",
            Subtitle = "Entradas e saídas a partir de notas e cobranças.",
            Planned =
            [
                "Importação de notas fiscais em XML",
                "Geração de links de pagamento e assinaturas",
                "Baixa automática via webhook do gateway",
                "Fluxo de caixa por projeto"
            ]
        },
        new NavSection
        {
            Title = "Arquivos",
            Subtitle = "Um hub único sobre as nuvens já utilizadas.",
            Planned =
            [
                "Conexão com Google Drive, OneDrive e Dropbox",
                "Navegação unificada por projeto",
                "Busca sobre as três nuvens ao mesmo tempo",
                "Vínculo de arquivos a tarefas e documentos"
            ]
        }
    ];

    [ObservableProperty]
    public partial NavSection? SelectedSection { get; set; }

    public MainViewModel()
    {
        SelectedSection = Sections[0];
    }
}
