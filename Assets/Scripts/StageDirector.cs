using UnityEngine;

/// <summary>
/// Oblivion - StageDirector
/// "Cada fase representa um estágio: Negação, Raiva, Barganha, Depressão, Aceitação."
/// A fase avança a cada lembrança resolvida (encarada ou evitada) e muda o
/// labirinto aos poucos:
///  - Negação:   cinza-azulado, o labirinto "normal".
///  - Raiva:     neblina avermelhada, sanidade cai mais rápido, passo apressado.
///  - Barganha:  neblina amarelada e doentia.
///  - Depressão: quase escuro, visão curta, passo pesado.
///  - Aceitação: neblina mais clara, sanidade cai devagar.
/// Ao entrar numa fase aparece o título do capítulo e um pensamento.
/// </summary>
public class StageDirector : MonoBehaviour
{
    [SerializeField] private float transitionSeconds = 6f;

    // Valores por fase:              Negação                       Raiva                          Barganha                       Depressão                      Aceitação
    static readonly Color[] FogColors = { new Color(0.012f, 0.013f, 0.017f), new Color(0.030f, 0.008f, 0.007f), new Color(0.022f, 0.020f, 0.010f), new Color(0.006f, 0.007f, 0.010f), new Color(0.040f, 0.045f, 0.055f) };
    static readonly float[] FogDensity  = { 0.075f, 0.080f, 0.085f, 0.110f, 0.055f };
    static readonly Color[] Ambient   = { new Color(0.045f, 0.045f, 0.055f), new Color(0.060f, 0.030f, 0.028f), new Color(0.050f, 0.048f, 0.030f), new Color(0.025f, 0.027f, 0.035f), new Color(0.070f, 0.072f, 0.080f) };
    static readonly float[] Drain       = { 1.00f, 1.10f, 1.15f, 1.25f, 0.60f };
    static readonly float[] Speed       = { 1.00f, 1.05f, 1.00f, 0.82f, 1.00f };

    public int Phase { get; private set; }

    private float blend = 1f;
    private Color fromFog, fromAmb;
    private float fromDensity, fromDrain, fromSpeed;
    private bool announced;
    private Camera cam;
    private PlayerController player;

    void Start()
    {
        cam = Camera.main;
        player = FindObjectOfType<PlayerController>();
        if (StoryManager.Instance != null) StoryManager.Instance.OnMemoryResolved += OnMemory;
        Apply(Phase, 1f);
    }

    void OnDestroy()
    {
        if (StoryManager.Instance != null) StoryManager.Instance.OnMemoryResolved -= OnMemory;
    }

    void Update()
    {
        bool playing = GameController.Instance == null
            || GameController.Instance.State == GameController.GameState.Playing;
        if (!playing) return;

        if (!announced)
        {
            announced = true;
            StoryManager.Instance?.ShowChapter(ChapterTitle(0));
        }

        if (blend < 1f)
        {
            blend = Mathf.Min(1f, blend + Time.deltaTime / Mathf.Max(0.1f, transitionSeconds));
            Apply(Phase, Mathf.SmoothStep(0f, 1f, blend));
        }
    }

    void OnMemory(int stage, bool faced)
    {
        int next = Mathf.Min(StoryManager.Instance.CollectedCount, StoryData.StageCount - 1);
        if (next == Phase) return;

        fromFog = RenderSettings.fogColor;
        fromDensity = RenderSettings.fogDensity;
        fromAmb = RenderSettings.ambientLight;
        fromDrain = SanitySystem.Instance != null ? SanitySystem.Instance.DrainMultiplier : 1f;
        fromSpeed = player != null ? player.SpeedMultiplier : 1f;
        Phase = next;
        blend = 0f;

        // espera o painel da lembrança antes de anunciar o novo capítulo
        Invoke(nameof(Announce), 4f);
    }

    void Announce()
    {
        var sm = StoryManager.Instance;
        if (sm == null) return;
        sm.ShowChapter(ChapterTitle(Phase));
        sm.Think(StoryData.PhaseThoughts[Phase], 3.5f);
        // Raiva: o labirinto responde com pancadas nas paredes
        if (Phase == 1 && ProceduralAmbience.Instance != null && cam != null)
            for (int i = 0; i < 3; i++)
                ProceduralAmbience.Instance.PlaySfx(ProceduralAmbience.Sfx.Knock,
                    cam.transform.position + Quaternion.Euler(0f, i * 120f, 0f) * Vector3.forward * 5f, 1f, 0.6f + i * 0.1f);
    }

    static string ChapterTitle(int phase) =>
        StoryData.Roman[phase] + "  ·  " + StoryData.StageNames[phase].ToUpperInvariant();

    void Apply(int phase, float k)
    {
        if (k >= 1f) // fase estável: o "de" vira o próprio alvo
        {
            fromFog = FogColors[phase]; fromDensity = FogDensity[phase]; fromAmb = Ambient[phase];
            fromDrain = Drain[phase]; fromSpeed = Speed[phase];
        }
        Color fog = Color.Lerp(fromFog, FogColors[phase], k);
        RenderSettings.fogColor = fog;
        RenderSettings.fogDensity = Mathf.Lerp(fromDensity, FogDensity[phase], k);
        RenderSettings.ambientLight = Color.Lerp(fromAmb, Ambient[phase], k);
        if (cam != null && cam.clearFlags == CameraClearFlags.SolidColor) cam.backgroundColor = fog;
        if (SanitySystem.Instance != null) SanitySystem.Instance.DrainMultiplier = Mathf.Lerp(fromDrain, Drain[phase], k);
        if (player != null) player.SpeedMultiplier = Mathf.Lerp(fromSpeed, Speed[phase], k);
    }
}
