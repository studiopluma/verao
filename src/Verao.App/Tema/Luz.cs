using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Verao.Data;

namespace Verao.App.Tema;

public enum Momento { Relogio, Manha, Tarde, Anoitecer, Noite }

/// <summary>
/// Liga a paleta ao relógio.
///
/// Troca os pincéis dentro do dicionário do aplicativo. Como toda cor no
/// XAML é DynamicResource (passo 4), quem está na tela recebe o valor novo
/// sem que nada precise ser recriado — nem a janela, nem a tela aberta, nem
/// o texto que a pessoa está no meio de digitar.
///
/// O relógio bate de minuto em minuto, mas quase sempre não faz nada: entre
/// dois minutos consecutivos as cores costumam ser idênticas depois do
/// arredondamento para byte, e escrever no dicionário sem mudança faria a
/// tela repintar à toa.
/// </summary>
public static class Luz
{
    private static readonly string Arquivo =
        Path.Combine(PastaDoAplicativo.Raiz(), "aparencia.txt");

    private static DispatcherTimer? _relogio;
    private static Dictionary<string, Color>? _atual;
    private static Momento _momento = Ler();

    /// <summary>
    /// A hora que o aplicativo está mostrando. Não é necessariamente a hora
    /// do relógio: quem travou a luz num momento vê a hora daquele momento.
    /// O céu lê daqui — se lesse do relógio, travar em "noite" deixaria as
    /// cores escuras com o sol das cinco da tarde ainda no fundo.
    /// </summary>
    public static double HoraMostrada => Hora(_momento);

    /// <summary>Avisa quem desenha por conta própria que a luz mudou.</summary>
    public static event Action? Mudou;

    /// <summary>Hora fixa de cada momento. O "Relógio" usa a hora de verdade.</summary>
    private static double Hora(Momento m) => m switch
    {
        Momento.Manha => 9.0,
        Momento.Tarde => 15.0,
        Momento.Anoitecer => 20.0,
        Momento.Noite => 22.5,

        // A hora de verdade, traduzida para a escala das tabelas: o nascer do
        // sol de hoje, aqui, vira 6h12; o pôr vira 19h36. É isso que faz o
        // aplicativo acompanhar a estação em vez de um horário decorado.
        _ => Sol.Canonica(DateTime.Now.TimeOfDay.TotalHours)
    };

    /// <summary>
    /// A propriedade não se chama "Momento" porque o tipo já se chama assim,
    /// e aí <c>Momento.Manha</c> dentro desta classe passaria a apontar para
    /// a propriedade em vez de para o enum.
    /// </summary>
    public static Momento Escolha
    {
        get => _momento;
        set
        {
            if (_momento == value) return;
            _momento = value;
            Gravar(value);
            Aplicar();
        }
    }

    /// <summary>Chamado uma vez, antes de existir qualquer janela.</summary>
    public static void Comecar()
    {
        Aplicar();
        _relogio = new DispatcherTimer(TimeSpan.FromMinutes(1), DispatcherPriority.Background,
                                       (_, _) => Aplicar());
        _relogio.Start();
    }

    private static void Aplicar()
    {
        var app = Application.Current;
        if (app is null) return;

        var hora = Hora(_momento);
        var nova = Paleta.Para(hora);

        // Escrever no dicionário sem mudança faria a tela repintar à toa,
        // então só se escreve quando alguma cor de fato mudou. O aviso lá
        // embaixo, porém, sai sempre: o céu desenha o sol, que anda mesmo
        // nos minutos em que nenhuma das vinte e cinco cores mudou.
        if (_atual is null || nova.Any(par => _atual[par.Key] != par.Value))
        {
            _atual = nova;
            foreach (var (chave, cor) in nova)
                app.Resources[chave] = new SolidColorBrush(cor);

            // O popup das listas suspensas (ComboBox) tem chaves de recurso PRÓPRIAS, que o tema do Fluent lê e que não
            // estão entre as 25 cores. Com valores fixos (creme claro, texto escuro), todo item de lista que usava a cor
            // "Texto" — que à noite é quase branca — ficava branco sobre creme, ilegível. Elas acompanham a hora como o
            // resto: o popup é a Superfície de agora e o texto é o Texto de agora, cuja legibilidade sobre ela é a mesma
            // conta de contraste da paleta inteira. Foi o erro das listas acrescentadas na 1.0 (fase do template, pessoa e
            // contato do documento, projeto e responsável da tarefa).
            app.Resources["ComboBoxDropDownBackground"] = new SolidColorBrush(nova["Superficie"]);
            app.Resources["ComboBoxDropDownBorderBrush"] = new SolidColorBrush(nova["Linha"]);
            app.Resources["ComboBoxDropDownForeground"] = new SolidColorBrush(nova["Texto"]);
        }

        // O tema do Fluent decide a cor de coisas que o Verão não pinta à mão
        // — a barra de rolagem do sistema, o cursor de texto, o menu de
        // contexto. Se ele ficasse no claro com a paleta escura, essas peças
        // apareceriam brancas no meio da noite.
        app.RequestedThemeVariant =
            Paleta.EhNoite(hora) ? ThemeVariant.Dark : ThemeVariant.Light;

        Mudou?.Invoke();
    }

    // ------------------------------------------------------------ preferência
    // Um arquivo de uma linha, ao lado do espelho. Não vai para o servidor de
    // propósito: é preferência desta máquina, não da pessoa — o mesmo usuário
    // pode querer o escuro no computador do escritório e o relógio no de casa.

    private static Momento Ler()
    {
        try
        {
            if (File.Exists(Arquivo) &&
                Enum.TryParse<Momento>(File.ReadAllText(Arquivo).Trim(), out var m))
                return m;
        }
        catch { /* preferência ilegível não pode impedir o aplicativo de abrir */ }
        return Momento.Relogio;
    }

    private static void Gravar(Momento m)
    {
        try { File.WriteAllText(Arquivo, m.ToString()); }
        catch { /* idem: no pior caso ela volta ao relógio na próxima abertura */ }
    }
}
