using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Verao.Core.Modelos;
using Verao.Data;

namespace Verao.App.ViewModels;

/// <summary>
/// Os emojis usados por último, neste computador. Guardado num arquivo ao lado das outras preferências da máquina (a aparência,
/// os sons): é da máquina e não do escritório, então não vai para o servidor. Falhar ao ler ou gravar nunca atrapalha:
/// sem o arquivo, a lista só começa vazia.
/// </summary>
public sealed class EmojisRecentes
{
    public const int Maximo = 24;

    private readonly string? _arquivo;
    private readonly List<string> _lista = [];

    public EmojisRecentes(string? arquivo)
    {
        _arquivo = arquivo;
        try
        {
            if (arquivo is not null && File.Exists(arquivo))
                _lista.AddRange(File.ReadAllLines(arquivo).Select(l => l.Trim()).Where(l => l.Length > 0).Take(Maximo));
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("EmojisRecentes", ex_);
        }
    }

    /// <summary>O arquivo padrão, na pasta do aplicativo.</summary>
    public static EmojisRecentes Padrao() => new(Path.Combine(PastaDoAplicativo.Raiz(), "emojis-recentes.txt"));

    public IReadOnlyList<string> Lista => _lista;

    /// <summary>Marca o emoji como usado agora: vai para o começo e a lista nunca passa de <see cref="Maximo"/>.</summary>
    public void Usar(string emoji)
    {
        _lista.RemoveAll(e => e == emoji);
        _lista.Insert(0, emoji);
        if (_lista.Count > Maximo) _lista.RemoveRange(Maximo, _lista.Count - Maximo);

        try
        {
            if (_arquivo is not null) File.WriteAllLines(_arquivo, _lista);
        }
        catch (Exception ex_)
        {
            global::Verao.Data.Registro.Erro("EmojisRecentes", ex_);
        }
    }
}

/// <summary>Um botão do seletor.</summary>
public sealed record EmojiNoSeletor(string Emoji, string Dica);

/// <summary>Uma aba de categoria do seletor; a atual aparece em destaque.</summary>
public sealed partial class CategoriaNoSeletor(string titulo) : ObservableObject
{
    public string Titulo { get; } = titulo;

    [ObservableProperty] public partial bool Atual { get; set; }
}

/// <summary>
/// O seletor de emojis da conversa: categorias, os recentes e uma busca em português. Só decide O QUE mostrar; quem escreve o
/// emoji na caixa de texto é a tela (no ponto onde está o cursor).
/// </summary>
public sealed partial class SeletorDeEmojiViewModel : ViewModelBase
{
    public const string TituloDosRecentes = "Recentes";

    private readonly EmojisRecentes _recentes;

    public SeletorDeEmojiViewModel(EmojisRecentes? recentes = null)
    {
        _recentes = recentes ?? new EmojisRecentes(null);
        Atualizar();
    }

    /// <summary>A pessoa escolheu um emoji: a tela o escreve na caixa.</summary>
    public event Action<string>? Escolhido;

    public ObservableCollection<EmojiNoSeletor> Itens { get; } = [];

    /// <summary>As categorias (os "Recentes" só entram quando há algum).</summary>
    public ObservableCollection<CategoriaNoSeletor> Categorias { get; } = [];

    [ObservableProperty] public partial string Busca { get; set; } = "";

    [ObservableProperty] public partial string CategoriaAtual { get; set; } = "";

    /// <summary>Texto para quando a busca não achou nada.</summary>
    [ObservableProperty] public partial bool SemResultado { get; set; }

    partial void OnBuscaChanged(string value) => Atualizar();

    partial void OnCategoriaAtualChanged(string value) => Atualizar();

    /// <summary>Reconstrói a lista de títulos e os botões (ao abrir o seletor, por exemplo, para os recentes novos aparecerem).</summary>
    public void Atualizar()
    {
        var titulos = new List<string>();
        if (_recentes.Lista.Count > 0) titulos.Add(TituloDosRecentes);
        titulos.AddRange(Emojis.Categorias.Select(c => c.Titulo));

        if (!titulos.SequenceEqual(Categorias.Select(c => c.Titulo)))
        {
            Categorias.Clear();
            foreach (var t in titulos) Categorias.Add(new CategoriaNoSeletor(t));
        }

        if (!titulos.Contains(CategoriaAtual))
        {
            CategoriaAtual = titulos[0];
            return;   // a troca já chamou Atualizar
        }

        foreach (var c in Categorias) c.Atual = c.Titulo == CategoriaAtual && string.IsNullOrWhiteSpace(Busca);

        IEnumerable<EmojiNoSeletor> mostrar;
        if (!string.IsNullOrWhiteSpace(Busca))
        {
            var achados = Emojis.Buscar(Busca);
            SemResultado = achados.Count == 0;
            mostrar = achados.Select(e => new EmojiNoSeletor(e.Emoji, e.Nome));
        }
        else
        {
            SemResultado = false;
            mostrar = CategoriaAtual == TituloDosRecentes
                ? _recentes.Lista.Select(e => new EmojiNoSeletor(e, Emojis.Todos.FirstOrDefault(x => x.Emoji == e)?.Nome ?? ""))
                : (Emojis.Categorias.FirstOrDefault(c => c.Titulo == CategoriaAtual)?.Itens ?? [])
                    .Select(e => new EmojiNoSeletor(e.Emoji, e.Nome));
        }

        Itens.Clear();
        foreach (var e in mostrar) Itens.Add(e);
    }

    [RelayCommand]
    private void Escolher(string? emoji)
    {
        if (string.IsNullOrEmpty(emoji)) return;
        _recentes.Usar(emoji);
        Escolhido?.Invoke(emoji);
    }

    [RelayCommand]
    private void SelecionarCategoria(string? titulo)
    {
        if (string.IsNullOrEmpty(titulo)) return;
        Busca = "";
        CategoriaAtual = titulo;
    }
}
