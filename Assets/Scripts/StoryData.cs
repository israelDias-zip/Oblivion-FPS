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

    // ── Fases do luto (mudam a cada lembrança resolvida) ─────────────────
    /// <summary>Pensamento ao entrar em cada fase (a fase 0 usa a abertura).</summary>
    public static readonly string[] PhaseThoughts =
    {
        "",
        "Isso não é justo. NÃO É JUSTO.",
        "Se eu achar a saída, talvez eu ainda possa consertar.",
        "Para que sair? Não tem ninguém me esperando lá fora.",
        "Dói. Mas eu ainda consigo respirar."
    };

    // ── Abertura (sala central) ──────────────────────────────────────────
    public static readonly string[] IntroThoughts =
    {
        "Onde... eu estou?",
        "Duas cadeiras. Por que tem duas cadeiras?",
        "Preciso sair daqui antes que eu me esqueça de mim."
    };

    // ── Altar da saída ───────────────────────────────────────────────────
    public const string AltarHeader = "INSCRIÇÃO NA PEDRA";
    public const string AltarTitle = "Cinco velas";
    public const string AltarText =
        "Primeiro eu neguei. Depois odiei. Depois implorei.\n" +
        "Depois afundei. Só então...";
    public const string AltarMissing = "Ainda faltam lembranças. Eu preciso encontrar todas.";

    // ── Decisão final e finais ───────────────────────────────────────────
    /// <summary>Quantas lembranças encaradas (de 5) para o final verdadeiro.</summary>
    public const int FacedForTrueEnding = 4;

    public const string PromptThreshold = "E  Seguir em frente      Q  Olhar para trás";

    public static readonly string[] ThresholdThoughts =
    {
        "Se eu atravessar, deixo tudo isso para trás.",
        "Mas não preciso deixar você."
    };

    public const string EndingTrueTitle = "ACEITAÇÃO";
    public const string EndingTrueText =
        "Ele atravessou a porta lembrando de tudo.\n" +
        "O luto não acabou. Mas agora ele sabe quem é sem você.";

    public const string EndingEscapeTitle = "VOCÊ ESCAPOU";
    public const string EndingEscapeText =
        "...mas deixou lembranças para trás.\n" +
        "O labirinto ainda guarda o que você não quis ver.";

    public const string EndingForgetTitle = "ESQUECIMENTO";
    public const string EndingForgetText =
        "Ele voltou para a mesa e serviu as duas xícaras.\n" +
        "E esqueceu, mais uma vez, que estava sozinho.";

    // ── Avisos ───────────────────────────────────────────────────────────
    public const string PromptFragment = "E  Encarar      Q  Deixar para lá";
    public const string PromptClose = "E  fechar";

    // ── Estúdio, controles e créditos (edital: IA e ativos registrados nos créditos) ──
    public const string StudioName = "HARPIA STUDIO";
    public const string StudioFooter = "Harpia Studio  ·  2026  ·  harpiastudio.com.br";
    public const string ControlsLine =
        "WASD mover   ·   Shift correr   ·   Mouse olhar   ·   F lanterna   ·   Tab mapa   ·   E / Q interagir   ·   Esc pausa";

    public const string CreditsText =
        "<size=64><b>OBLIVION</b></size>\n" +
        "<size=26>um jogo da Harpia Studio</size>\n\n" +
        "<b>EQUIPE</b>\n" +
        "Valcio   ·   Carlos   ·   João Paulo   ·   Israel   ·   Lucas\n\n" +
        "<b>FERRAMENTAS</b>\n" +
        "Unity 2022.3 LTS (Built-in Render Pipeline)   ·   C#   ·   Git e GitHub (Git LFS)\n\n" +
        "<b>ARTE 3D E ÁUDIO</b>\n" +
        "Labirinto, móveis, objetos e texturas gerados por código no editor.\n" +
        "Ambiência e efeitos sonoros sintetizados em tempo real (sem arquivos de áudio).\n" +
        "Fonte: LegacyRuntime (Unity).\n\n" +
        "<b>INTELIGÊNCIA ARTIFICIAL</b>\n" +
        "Claude (Anthropic): apoio em programação C#, depuração, geração procedural\n" +
        "de malhas, texturas e sons, e revisão de textos. Todo o material foi revisado pela equipe.\n\n" +
        "<size=22><i>Obrigado por jogar. Universidade Alfredo Nasser (UNIFAN), Jogos Digitais II, 2026.</i></size>";
}
