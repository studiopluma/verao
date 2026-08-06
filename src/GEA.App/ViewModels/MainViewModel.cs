using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using GEA.Data;

namespace GEA.App.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    public ObservableCollection<NavSection> Sections { get; } = [];

    [ObservableProperty]
    public partial NavSection? SelectedSection { get; set; }

    /// <summary>
    /// Identificação mostrada no topo da barra lateral. Hoje vem fixa do banco;
    /// quando existir login, é aqui que entram o escritório e quem está usando.
    /// </summary>
    public string Escritorio { get; }
    public string Usuario { get; }

    public MainViewModel() : this(NovoRepositorioPadrao()) { }

    public MainViewModel(Repositorio repo)
    {
        Escritorio = repo.LerConfig("escritorio.nome", "Escritório de Exemplo");
        Usuario = repo.LerConfig("usuario.nome", "Mayckon Vares");

        Sections.Add(new NavSection
        {
            Title = "Tarefas",
            Conteudo = new TarefasViewModel(repo)
        });

        Adicionar("Cronograma", "Visão Gantt dos projetos ao longo do tempo.",
        [
            "Barras por tarefa com início, fim e progresso",
            "Dependências entre tarefas",
            "Marcos de entrega",
            "Mesma base de dados do Kanban"
        ]);

        Adicionar("Tempo", "Contador de horas trabalhadas por projeto.",
        [
            "Cronômetro manual por tarefa",
            "Detecção de inatividade pelo mouse e teclado",
            "Registro do aplicativo em uso durante o expediente",
            "Relatório de horas por projeto e por período"
        ]);

        Adicionar("Contatos", "Clientes, fornecedores e colaboradores.",
        [
            "Cadastro com CPF/CNPJ, endereço e dados de contato",
            "Vínculo de contatos a projetos",
            "Histórico de interações",
            "Busca rápida"
        ]);

        Adicionar("Documentos", "Geração de documentos a partir dos dados cadastrados.",
        [
            "Modelos .docx com campos substituíveis",
            "Preenchimento automático com dados de contato e projeto",
            "Contratos, propostas, memoriais e recibos",
            "Exportação em .docx e .pdf"
        ]);

        Adicionar("Financeiro", "Entradas e saídas a partir de notas e cobranças.",
        [
            "Importação de notas fiscais em XML",
            "Geração de links de pagamento e assinaturas",
            "Baixa automática via webhook do gateway",
            "Fluxo de caixa por projeto"
        ]);

        Adicionar("Arquivos", "Um hub único sobre as nuvens já utilizadas.",
        [
            "Conexão com Google Drive, OneDrive e Dropbox",
            "Navegação unificada por projeto",
            "Busca sobre as três nuvens ao mesmo tempo",
            "Vínculo de arquivos a tarefas e documentos"
        ]);

        SelectedSection = Sections[0];
    }

    private void Adicionar(string titulo, string subtitulo, string[] previsto) =>
        Sections.Add(new NavSection
        {
            Title = titulo,
            Conteudo = new PlaceholderViewModel
            {
                Titulo = titulo,
                Subtitulo = subtitulo,
                Previsto = previsto
            }
        });

    /// <summary>Usado pelo pré-visualizador do editor, que não injeta nada.</summary>
    private static Repositorio NovoRepositorioPadrao()
    {
        var banco = new Banco();
        Esquema.Garantir(banco);
        var repo = new Repositorio(banco);
        repo.SemearSePrimeiraVez();
        return repo;
    }
}
