/// <summary>
/// Oblivion - StoryData
/// Todos os textos da história num lugar só, para a equipe editar sem mexer
/// na lógica. Baseado no documento do jogo (Harpia Studio):
/// o labirinto é a mente do protagonista em luto, e cada lembrança
/// representa um estágio: Negação, Raiva, Barganha, Depressão e Aceitação.
/// "O jogo não é sobre quem ele perdeu. É sobre quem ele deixou de ser."
/// </summary>
public static class StoryData
{
    public const int StageCount = 5;

    public static readonly string[] StageNames =
    {
        "Negação", "Raiva", "Barganha", "Depressão", "Aceitação"
    };

    public static readonly string[] Roman = { "I", "II", "III", "IV", "V" };

    // ── Fragmentos de memória (um por estágio) ───────────────────────────
    public static readonly string[] FragmentTitles =
    {
        "A xícara trincada",
        "O retrato rasgado",
        "O relógio parado",
        "A carta não enviada",
        "A chave"
    };

    public static readonly string[] FragmentTexts =
    {
        "Duas xícaras na mesa. Todas as manhãs eu ainda sirvo as duas.\n" +
        "Se eu não olhar para a cadeira vazia, ela continua ocupada.",

        "Rasguei a foto ao meio e joguei fora a sua metade.\n" +
        "Guardei a minha... e não reconheço o homem que sorri nela.",

        "Se eu tivesse saído cinco minutos antes. Se eu tivesse atendido.\n" +
        "Fico negociando com um relógio que não anda mais.",

        "Escrevi \"sinto sua falta\" trinta vezes.\n" +
        "Na última percebi: sinto falta de quem eu era quando você estava aqui.",

        "Não preciso esquecer você para sair daqui.\n" +
        "Só preciso parar de esperar que a porta volte a abrir para trás."
    };

    /// <summary>Pensamento curto depois de ENCARAR a lembrança.</summary>
    public static readonly string[] FacedThoughts =
    {
        "...não. Isso não aconteceu. Não pode ter acontecido.",
        "Por que você me deixou sozinho aqui?",
        "Eu daria qualquer coisa. Qualquer coisa.",
        "Talvez fosse mais fácil ficar aqui para sempre.",
        "Eu me lembro. E tudo bem lembrar."
    };

    /// <summary>Pensamento curto depois de FUGIR da lembrança.</summary>
    public static readonly string[] FledThoughts =
    {
        "Não é nada. Só uma xícara.",
        "Não quero ver. Não agora.",
        "Depois eu penso nisso. Depois.",
        "Se eu não ler, ainda não é verdade.",
        "Ainda não estou pronto."
    };

    // ── Abertura (sala central) ──────────────────────────────────────────
    public static readonly string[] IntroThoughts =
    {
        "Onde... eu estou?",
        "Duas cadeiras. Por que tem duas cadeiras?",
        "Preciso sair daqui antes que eu me esqueça de mim."
    };

    // ── Avisos ───────────────────────────────────────────────────────────
    public const string PromptFragment = "[E] Encarar a lembrança     [Q] Deixar para lá";
    public const string PromptClose = "[E] Fechar";
}
