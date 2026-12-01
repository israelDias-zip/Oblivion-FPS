using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Qualquer coisa que o jogador pode usar olhando para ela (lembranças, portas, altar).</summary>
public interface IInteractable
{
    /// <summary>Texto mostrado na parte de baixo da tela quando o jogador mira no objeto.</summary>
    string Prompt { get; }
    bool CanInteract { get; }
    /// <summary>secondary = tecla Q (ex.: "deixar para lá"); false = tecla E.</summary>
    void Interact(bool secondary);
}

/// <summary>
/// Oblivion - StoryManager
/// Narrativa do jogo:
///  - Interação: mira + [E] / [Q] em qualquer IInteractable.
///  - Pensamentos do protagonista (legenda em itálico).
///  - Painel de lembrança quando um fragmento de memória é encarado.
///  - Guarda quais lembranças foram encaradas ou evitadas (usado pelo altar
///    da saída e pelo final).
/// A interface é criada sozinha no GameCanvas quando o jogo começa.
/// </summary>
public class StoryManager : MonoBehaviour
{
    public static StoryManager Instance { get; private set; }

    [Header("Interação")]
    [SerializeField] private float interactDistance = 2.8f;
    [SerializeField] private KeyCode interactKey = KeyCode.E;
    [SerializeField] private KeyCode secondaryKey = KeyCode.Q;

    [Header("Lembranças")]
    [Tooltip("Sanidade recuperada ao encarar uma lembrança (lembrar devolve um pedaço de si).")]
    [SerializeField] private float faceSanityGain = 8f;
    [Tooltip("Sanidade recuperada ao fugir de uma lembrança (alívio maior, mas apaga o mapa).")]
    [SerializeField] private float fleeSanityGain = 18f;
    [Tooltip("Quanto do mapa é esquecido ao fugir de uma lembrança (0-1).")]
    [SerializeField] private float fleeMapLoss = 0.6f;
    [SerializeField] private float memoryPanelSeconds = 10f;

    public enum MemoryState { Unknown, Faced, Fled }

    private readonly MemoryState[] memories = new MemoryState[StoryData.StageCount];
    public int FacedCount { get; private set; }
    public int FledCount { get; private set; }
    public int CollectedCount => FacedCount + FledCount;

    /// <summary>(estágio, encarou?)</summary>
    public event System.Action<int, bool> OnMemoryResolved;

    // UI
    private RectTransform uiRoot;
    private Text promptText, thoughtText, panelStage, panelTitle, panelBody, chapterText;
    private CanvasGroup thoughtGroup, panelGroup, chapterGroup;
    private Coroutine chapterRoutine;
    private Font font;

    private Camera cam;
    private AudioSource sfx;
    private AudioClip chime;
    private IInteractable focused;
    private readonly Queue<KeyValuePair<string, float>> thoughts = new Queue<KeyValuePair<string, float>>();
    private Coroutine thoughtRoutine, panelRoutine;
    private bool panelOpen, introPlayed;

    // ═════════════════════════════════════════════════════════════════════
    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    void Start()
    {
        cam = Camera.main;
        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0f;
        chime = ProceduralAmbience.MakeHumClip();
        BuildUI();
    }

    void Update()
    {
        bool playing = GameController.Instance == null
            || GameController.Instance.State == GameController.GameState.Playing;
        if (uiRoot != null && uiRoot.gameObject.activeSelf != playing) uiRoot.gameObject.SetActive(playing);
        if (!playing) return;

        if (!introPlayed)
        {
            introPlayed = true;
            foreach (var line in StoryData.IntroThoughts) Think(line, 3f);
        }

        // Painel aberto: o aviso de fechar fica dentro do próprio painel; E fecha
        if (panelOpen)
        {
            SetPrompt("");
            if (Input.GetKeyDown(interactKey)) ClosePanel();
            return;
        }

        focused = FindInteractable();
        SetPrompt(focused != null ? focused.Prompt : "");

        if (focused != null)
        {
            if (Input.GetKeyDown(interactKey)) focused.Interact(false);
            else if (Input.GetKeyDown(secondaryKey)) focused.Interact(true);
        }
    }

    IInteractable FindInteractable()
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return null;

        var ray = new Ray(cam.transform.position, cam.transform.forward);
        // SphereCast para não exigir mira perfeita. Gatilhos invisíveis (zonas de
        // susto, armadilhas) são ignorados; paredes e objetos sólidos param a busca.
        var hits = Physics.SphereCastAll(ray, 0.2f, interactDistance, ~0, QueryTriggerInteraction.Collide);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var hit in hits)
        {
            if (hit.collider.GetComponentInParent<PlayerController>() != null) continue;
            var it = hit.collider.GetComponentInParent<IInteractable>();
            if (it != null && it.CanInteract) return it;
            if (!hit.collider.isTrigger) return null; // sólido (parede, porta já usada) bloqueia
        }
        return null;
    }

    // ── API pública ──────────────────────────────────────────────────────
    public MemoryState GetMemory(int stage) =>
        stage >= 0 && stage < memories.Length ? memories[stage] : MemoryState.Unknown;

    public bool HasMemory(int stage) => GetMemory(stage) != MemoryState.Unknown;

    /// <summary>Chamado pelo MemoryFragment. faced = encarou (E) ou fugiu (Q).</summary>
    public void ResolveMemory(int stage, bool faced)
    {
        if (stage < 0 || stage >= memories.Length || memories[stage] != MemoryState.Unknown) return;
        memories[stage] = faced ? MemoryState.Faced : MemoryState.Fled;

        var map = FindObjectOfType<MiniMap>();
        if (faced)
        {
            FacedCount++;
            // Dói lembrar... mas a mente fica mais inteira: o mapa volta.
            SanitySystem.Instance?.RestoreSanity(faceSanityGain);
            if (map != null) map.RecallAll();
            if (chime != null) sfx.PlayOneShot(chime, 0.4f);
            ShowMemory(stage);
            Think(StoryData.FacedThoughts[stage], 4f);
        }
        else
        {
            FledCount++;
            // Alívio na hora, mas fugir apaga um pedaço de quem ele é.
            SanitySystem.Instance?.RestoreSanity(fleeSanityGain);
            if (map != null) map.ShatterMemory(fleeMapLoss);
            ProceduralAmbience.Instance?.PlaySting(cam != null ? cam.transform.position + cam.transform.forward : transform.position);
            Think(StoryData.FledThoughts[stage], 4f);
        }

        OnMemoryResolved?.Invoke(stage, faced);
    }

    /// <summary>
    /// Encerra o jogo com o final certo:
    ///  - olhou para trás  -> Esquecimento
    ///  - seguiu em frente encarando quase todas as lembranças -> Aceitação (final verdadeiro)
    ///  - seguiu em frente fugindo das lembranças -> Fuga
    /// </summary>
    public void FinishGame(bool lookedBack)
    {
        var gc = GameController.Instance;
        if (gc == null) return;
        if (lookedBack)
            gc.TriggerEnding(StoryData.EndingForgetTitle, StoryData.EndingForgetText);
        else if (FacedCount >= StoryData.FacedForTrueEnding)
            gc.TriggerEnding(StoryData.EndingTrueTitle, StoryData.EndingTrueText);
        else
            gc.TriggerEnding(StoryData.EndingEscapeTitle, StoryData.EndingEscapeText);
    }

    // Regras para não poluir a tela:
    //  - só uma coisa por vez: painel > título de capítulo > pensamento;
    //  - no máximo 2 pensamentos na fila (os mais antigos são descartados);
    //  - pensamento repetido é ignorado.
    private const int MaxQueuedThoughts = 2;
    private string lastThought;
    private string pendingChapter;
    private bool chapterShowing;

    /// <summary>Mostra um pensamento do protagonista na parte de baixo da tela.</summary>
    public void Think(string line, float seconds = 3.5f)
    {
        if (string.IsNullOrEmpty(line) || line == lastThought) return;
        foreach (var q in thoughts) if (q.Key == line) return;
        while (thoughts.Count >= MaxQueuedThoughts) thoughts.Dequeue();
        thoughts.Enqueue(new KeyValuePair<string, float>(line, seconds));
        if (thoughtRoutine == null && thoughtText != null) thoughtRoutine = StartCoroutine(ThoughtLoop());
    }

    /// <summary>Título de capítulo no alto da tela (fases do luto). Espera o painel e o pensamento atual.</summary>
    public void ShowChapter(string title)
    {
        if (chapterGroup == null) return;
        pendingChapter = title;
        if (chapterRoutine == null) chapterRoutine = StartCoroutine(ChapterLoop());
    }

    IEnumerator ChapterLoop()
    {
        while (panelOpen || panelGroup.alpha > 0.01f || thoughtGroup.alpha > 0.01f) yield return null;
        chapterShowing = true;
        chapterText.text = pendingChapter;
        pendingChapter = null;
        yield return Fade(chapterGroup, 0f, 1f, 1f);
        yield return new WaitForSeconds(2.5f);
        yield return Fade(chapterGroup, 1f, 0f, 1.2f);
        chapterShowing = false;
        chapterRoutine = null;
        if (pendingChapter != null) ShowChapter(pendingChapter);
    }

    public void ShowMemory(int stage)
    {
        ShowPanel(StoryData.Roman[stage] + "  ·  " + StoryData.StageNames[stage].ToUpperInvariant(),
                  StoryData.FragmentTitles[stage], StoryData.FragmentTexts[stage]);
    }

    /// <summary>Painel central para textos longos (lembranças, inscrições). E fecha.</summary>
    public void ShowPanel(string header, string title, string body)
    {
        if (panelGroup == null) return;
        panelStage.text = header;
        panelTitle.text = title;
        panelBody.text = body;
        if (panelRoutine != null) StopCoroutine(panelRoutine);
        panelRoutine = StartCoroutine(PanelLoop());
    }

    // ── Rotinas de UI ────────────────────────────────────────────────────
    IEnumerator ThoughtLoop()
    {
        while (thoughts.Count > 0)
        {
            // espera painel e título saírem da tela
            while (panelOpen || panelGroup.alpha > 0.01f || chapterShowing) yield return null;
            if (thoughts.Count == 0) break;
            var t = thoughts.Dequeue();
            lastThought = t.Key;
            thoughtText.text = "<i>" + t.Key + "</i>";
            yield return Fade(thoughtGroup, 0f, 1f, 0.4f);
            yield return new WaitForSeconds(t.Value);
            yield return Fade(thoughtGroup, 1f, 0f, 0.5f);
            yield return new WaitForSeconds(0.6f);
        }
        lastThought = null;
        thoughtRoutine = null;
    }

    IEnumerator PanelLoop()
    {
        panelOpen = true;
        yield return Fade(panelGroup, panelGroup.alpha, 1f, 0.8f);
        float t = 0f;
        while (panelOpen && t < memoryPanelSeconds) { t += Time.deltaTime; yield return null; }
        panelOpen = false;
        yield return Fade(panelGroup, panelGroup.alpha, 0f, 0.8f);
        panelRoutine = null;
    }

    void ClosePanel() { panelOpen = false; }

    static IEnumerator Fade(CanvasGroup g, float from, float to, float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            g.alpha = Mathf.Lerp(from, to, t / seconds);
            yield return null;
        }
        g.alpha = to;
    }

    void SetPrompt(string text)
    {
        if (promptText != null && promptText.text != text) promptText.text = text;
    }

    // ── Interface criada em tempo de execução ────────────────────────────
    void BuildUI()
    {
        var canvasGO = GameObject.Find("GameCanvas");
        if (canvasGO == null)
        {
            Debug.LogWarning("[StoryManager] GameCanvas não encontrado; textos da história desativados.");
            return;
        }
        Transform cv = canvasGO.transform;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        uiRoot = NewRect("StoryUI", cv);
        uiRoot.anchorMin = Vector2.zero; uiRoot.anchorMax = Vector2.one;
        uiRoot.offsetMin = uiRoot.offsetMax = Vector2.zero;
        // fica abaixo do menu e do painel de vitória
        var menu = cv.Find("MainMenuPanel");
        if (menu != null) uiRoot.SetSiblingIndex(menu.GetSiblingIndex());

        // Mira discreta no centro
        var dot = NewText("Crosshair", uiRoot, "·", 28, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.35f));
        Place(dot.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f));

        // Layout (de baixo para cima): aviso de tecla, pensamento; no centro o
        // painel; no alto o título do capítulo. Nunca aparecem juntos (ver ThoughtLoop).
        promptText = NewText("Prompt", uiRoot, "", 20, TextAnchor.MiddleCenter, new Color(0.8f, 0.8f, 0.76f, 0.75f));
        Place(promptText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(900f, 30f));

        thoughtText = NewText("Thought", uiRoot, "", 26, TextAnchor.MiddleCenter, new Color(0.78f, 0.8f, 0.86f));
        Place(thoughtText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 120f), new Vector2(1100f, 50f));
        thoughtGroup = thoughtText.gameObject.AddComponent<CanvasGroup>();
        thoughtGroup.alpha = 0f;

        // Título do capítulo (fase do luto)
        chapterText = NewText("Chapter", uiRoot, "", 44, TextAnchor.MiddleCenter, new Color(0.75f, 0.76f, 0.82f));
        Place(chapterText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -120f), new Vector2(1000f, 70f));
        chapterGroup = chapterText.gameObject.AddComponent<CanvasGroup>();
        chapterGroup.alpha = 0f;

        // Painel central (lembranças e inscrições)
        var panel = NewRect("MemoryPanel", uiRoot);
        Place(panel, new Vector2(0.5f, 0.5f), new Vector2(0f, 30f), new Vector2(900f, 310f));
        var bg = panel.gameObject.AddComponent<Image>();
        bg.color = new Color(0.01f, 0.01f, 0.015f, 0.85f);
        bg.raycastTarget = false;
        panelGroup = panel.gameObject.AddComponent<CanvasGroup>();
        panelGroup.alpha = 0f;
        panelGroup.blocksRaycasts = false;

        panelStage = NewText("Stage", panel, "", 18, TextAnchor.MiddleCenter, new Color(0.55f, 0.57f, 0.65f));
        Place(panelStage.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(820f, 30f));
        panelTitle = NewText("Title", panel, "", 36, TextAnchor.MiddleCenter, new Color(0.9f, 0.9f, 0.95f));
        Place(panelTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -72f), new Vector2(820f, 50f));
        panelBody = NewText("Body", panel, "", 24, TextAnchor.UpperCenter, new Color(0.8f, 0.8f, 0.82f));
        panelBody.fontStyle = FontStyle.Italic;
        panelBody.lineSpacing = 1.15f;
        Place(panelBody.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -128f), new Vector2(800f, 130f));
        var hint = NewText("Hint", panel, StoryData.PromptClose, 16, TextAnchor.MiddleCenter, new Color(0.6f, 0.6f, 0.6f, 0.8f));
        Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 22f), new Vector2(400f, 24f));
    }

    Text NewText(string name, Transform parent, string text, int size, TextAnchor anchor, Color color)
    {
        var rt = NewRect(name, parent);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.alignment = anchor;
        t.color = color;
        t.supportRichText = true;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        var sh = rt.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.9f);
        sh.effectDistance = new Vector2(2f, -2f);
        return t;
    }

    static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }
}
