using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Oblivion - MiniMap
/// Minimapa circular no canto superior direito. O jogador fica sempre no centro
/// (seta vermelha) e o mapa desliza e gira junto com ele.
///
///  - Só mostra o que o jogador já explorou (dá para desligar em "Reveal Only Explored").
///  - Com sanidade baixa o mapa falha: treme, pisca e some por instantes.
///  - A interface é criada sozinha quando o jogo começa; o editor só preenche
///    os dados do labirinto (Oblivion > Gerar Labirinto).
/// </summary>
public class MiniMap : MonoBehaviour
{
    [Header("Dados do labirinto (preenchidos pelo editor)")]
    [Tooltip("'#' parede, '.' corredor, 'E' saída")]
    [SerializeField] private string[] mazeRows;
    [SerializeField] private float cellSize = 4f;
    [SerializeField] private int centerCol = 6;
    [SerializeField] private Transform player;

    [Header("Aparência")]
    [SerializeField] private float diameter = 250f;
    [Tooltip("Quantas células do labirinto cabem no diâmetro do minimapa.")]
    [SerializeField] private float cellsAcross = 5.5f;
    [SerializeField] private Vector2 margin = new Vector2(30f, 30f);
    [Tooltip("true = o mapa gira (frente do jogador sempre para cima). false = norte fixo.")]
    [SerializeField] private bool rotateWithPlayer = true;
    [SerializeField] private Color wallColor  = new Color(0.55f, 0.52f, 0.48f, 1f);
    [SerializeField] private Color floorColor = new Color(0.10f, 0.09f, 0.09f, 0.95f);
    [SerializeField] private Color exitColor  = new Color(0.75f, 0.85f, 1f, 1f);
    [SerializeField] private Color playerColor = new Color(0.9f, 0.15f, 0.12f, 1f);

    [Header("Exploração")]
    [SerializeField] private bool revealOnlyExplored = true;
    [SerializeField] private int revealRadius = 1;

    [Header("Sanidade")]
    [SerializeField] private bool glitchOnLowSanity = true;
    [SerializeField, Range(0f, 1f)] private float glitchBelow = 0.3f;

    [Header("Esquecimento (quanto menos sanidade, menos memória)")]
    [Tooltip("As áreas visitadas vão se apagando do mapa enquanto o jogador está longe delas.")]
    [SerializeField] private bool forgetOverTime = true;
    [Tooltip("Segundos que uma área fica na memória com sanidade cheia.")]
    [SerializeField] private float memorySecondsAtFullSanity = 140f;
    [Tooltip("Segundos que uma área fica na memória com sanidade quase zero.")]
    [SerializeField] private float memorySecondsAtZeroSanity = 10f;
    [Tooltip("Abaixo desta memória (0-1) a célula começa a tremeluzir antes de sumir.")]
    [SerializeField, Range(0f, 1f)] private float fadeStart = 0.35f;
    [SerializeField] private float forgetTick = 0.2f;

    private const int Ppc = 16; // pixels de textura por célula

    private int rows, cols;
    private char[,] grid;
    private float[,] memory;          // 0 = nunca visto/esquecido, 1 = lembrança fresca
    private bool[,] everSeen;         // já passou por aqui alguma vez (para "lembrar de novo")
    private Color32[] pixels;
    private float forgetTimer;
    private Texture2D tex;
    private float cellPx;

    private RectTransform root, rotator, mapRect;
    private CanvasGroup group;
    private int lastR = -1, lastC = -1;
    private float glitchTimer;

    // ═════════════════════════════════════════════════════════════════════
    void Start()
    {
        if (!Parse())
        {
            Debug.LogWarning("[MiniMap] Sem dados do labirinto. Rode: Oblivion > Gerar Labirinto.");
            enabled = false;
            return;
        }

        if (player == null)
        {
            var p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }

        BuildTexture();
        BuildUI();
    }

    void OnDestroy()
    {
        if (tex != null) Destroy(tex);
    }

    void LateUpdate()
    {
        if (player == null || root == null) return;

        bool playing = GameController.Instance == null
            || GameController.Instance.State == GameController.GameState.Playing;
        if (root.gameObject.activeSelf != playing) root.gameObject.SetActive(playing);
        if (!playing) return;

        // Revela as células ao redor do jogador
        int pr, pc;
        PlayerCell(out pr, out pc);
        if (pr != lastR || pc != lastC)
        {
            lastR = pr; lastC = pc;
            Reveal(pr, pc);
        }

        // Posição: o ponto do jogador no mapa fica no centro do círculo
        Vector3 p = player.position;
        float mx = (p.x / cellSize + centerCol + 0.5f) * cellPx;
        float my = (p.z / cellSize + 0.5f) * cellPx;
        mapRect.anchoredPosition = new Vector2(-mx, -my);

        float yaw = rotateWithPlayer ? player.eulerAngles.y : 0f;
        rotator.localEulerAngles = new Vector3(0f, 0f, yaw);

        if (forgetOverTime && revealOnlyExplored)
        {
            forgetTimer -= Time.deltaTime;
            if (forgetTimer <= 0f)
            {
                Forget(forgetTick - forgetTimer, pr, pc);
                forgetTimer = forgetTick;
            }
        }

        ApplyGlitch();
    }

    // ── Revelação ────────────────────────────────────────────────────────
    void Reveal(int pr, int pc)
    {
        bool changed = false;
        for (int dr = -revealRadius; dr <= revealRadius; dr++)
        {
            for (int dc = -revealRadius; dc <= revealRadius; dc++)
            {
                int r = pr + dr, c = pc + dc;
                if (r < 0 || r >= rows || c < 0 || c >= cols || memory[r, c] >= 1f) continue;
                memory[r, c] = 1f;
                everSeen[r, c] = true;
                PaintCell(r, c);
                changed = true;
            }
        }
        if (changed) ApplyTexture();
    }

    // ── Esquecimento ─────────────────────────────────────────────────────
    /// <summary>
    /// Tira um pouco de memória de cada área longe do jogador. A velocidade
    /// depende da sanidade: com a mente sã o mapa dura minutos; perto do
    /// colapso, segundos. Áreas quase esquecidas tremeluzem antes de sumir.
    /// </summary>
    void Forget(float dt, int pr, int pc)
    {
        float sanity = SanitySystem.Instance != null ? SanitySystem.Instance.GetSanityNormalized() : 1f;
        float seconds = Mathf.Lerp(memorySecondsAtZeroSanity, memorySecondsAtFullSanity, sanity * sanity);
        float loss = dt / Mathf.Max(0.5f, seconds);

        bool changed = false;
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                if (memory[r, c] <= 0f) continue;
                if (Mathf.Abs(r - pr) <= revealRadius && Mathf.Abs(c - pc) <= revealRadius)
                {
                    if (memory[r, c] < 1f) { memory[r, c] = 1f; PaintCell(r, c); changed = true; }
                    continue;
                }
                // cada célula esquece num ritmo um pouco diferente: o mapa se desfaz em pedaços
                float jitter = 0.6f + 0.8f * Hash(r, c);
                memory[r, c] = Mathf.Max(0f, memory[r, c] - loss * jitter);
                PaintCell(r, c);
                changed = true;
            }
        }
        if (changed) ApplyTexture();
    }

    static float Hash(int r, int c)
    {
        uint h = (uint)(r * 73856093 ^ c * 19349663);
        h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
        return (h & 0xffff) / 65535f;
    }

    void ApplyTexture()
    {
        tex.SetPixels32(pixels);
        tex.Apply(false);
    }

    /// <summary>Memória (0-1) de uma célula. Útil para outros sistemas.</summary>
    public float GetMemory(int r, int c) =>
        (memory != null && r >= 0 && r < rows && c >= 0 && c < cols) ? memory[r, c] : 0f;

    /// <summary>Tudo o que o jogador já viu volta ao mapa (ao encarar uma lembrança).</summary>
    public void RecallAll()
    {
        if (memory == null) return;
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
                if (everSeen[r, c]) { memory[r, c] = 1f; PaintCell(r, c); }
        ApplyTexture();
    }

    /// <summary>Apaga de uma vez a memória de tudo que está longe do jogador (jumpscares, eventos).</summary>
    public void ShatterMemory(float amount)
    {
        if (memory == null || player == null) return;
        int pr, pc;
        PlayerCell(out pr, out pc);
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                if (memory[r, c] <= 0f) continue;
                if (Mathf.Abs(r - pr) <= revealRadius && Mathf.Abs(c - pc) <= revealRadius) continue;
                memory[r, c] = Mathf.Max(0f, memory[r, c] - amount * (0.5f + Hash(c, r)));
                PaintCell(r, c);
            }
        ApplyTexture();
    }

    void PlayerCell(out int r, out int c)
    {
        Vector3 p = player.position;
        c = Mathf.Clamp(Mathf.RoundToInt(p.x / cellSize) + centerCol, 0, cols - 1);
        r = Mathf.Clamp((rows - 1) - Mathf.RoundToInt(p.z / cellSize), 0, rows - 1);
    }

    // ── Sanidade baixa: o mapa "falha" ───────────────────────────────────
    void ApplyGlitch()
    {
        float sanity = SanitySystem.Instance != null ? SanitySystem.Instance.GetSanityNormalized() : 1f;
        if (!glitchOnLowSanity || sanity > glitchBelow)
        {
            group.alpha = 1f;
            return;
        }

        float fear = 1f - sanity / Mathf.Max(0.01f, glitchBelow); // 0..1
        glitchTimer -= Time.deltaTime;
        if (glitchTimer <= 0f && Random.value < fear * 0.08f)
            glitchTimer = Random.Range(0.08f, 0.45f);

        if (glitchTimer > 0f)
        {
            group.alpha = Random.value < 0.5f ? 0f : Random.Range(0.3f, 0.8f);
            mapRect.anchoredPosition += Random.insideUnitCircle * 12f * fear;
            rotator.localEulerAngles += new Vector3(0f, 0f, Random.Range(-25f, 25f) * fear);
        }
        else
        {
            group.alpha = Mathf.Lerp(1f, 0.75f, fear);
        }
    }

    // ── Textura do mapa ──────────────────────────────────────────────────
    bool Parse()
    {
        if (mazeRows == null || mazeRows.Length == 0) return false;
        rows = mazeRows.Length;
        cols = mazeRows[0].Length;
        grid = new char[rows, cols];
        memory = new float[rows, cols];
        everSeen = new bool[rows, cols];
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
                grid[r, c] = c < mazeRows[r].Length ? mazeRows[r][c] : '#';
        return true;
    }

    void BuildTexture()
    {
        tex = new Texture2D(cols * Ppc, rows * Ppc, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;

        pixels = new Color32[tex.width * tex.height];

        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                if (!revealOnlyExplored) { memory[r, c] = 1f; everSeen[r, c] = true; }
                PaintCell(r, c);
            }
        ApplyTexture();
    }

    void PaintCell(int r, int c)
    {
        float m = memory[r, c];
        Color col = Color.clear;
        if (m > 0f)
        {
            char ch = grid[r, c];
            col = ch == '#' ? wallColor : (ch == 'E' ? exitColor : floorColor);

            // lembrança se apagando: escurece, perde cor e tremeluze antes de sumir
            float fade = Mathf.Clamp01(m / Mathf.Max(0.01f, fadeStart));
            if (fade < 1f)
            {
                float gray = col.grayscale;
                col = Color.Lerp(new Color(gray, gray, gray, col.a) * 0.6f, col, fade);
                col.a *= fade * (0.55f + 0.45f * Random.value);
            }
        }

        int x0 = c * Ppc;
        int y0 = (rows - 1 - r) * Ppc; // linha 0 do mapa = topo da textura
        int w = cols * Ppc;
        float erode = 1f - Mathf.Clamp01(m / Mathf.Max(0.01f, fadeStart)); // 0 = inteira, 1 = esquecida
        for (int y = 0; y < Ppc; y++)
        {
            for (int x = 0; x < Ppc; x++)
            {
                Color px = col;
                // bordinha escura nas paredes: fica com cara de pedra
                if (grid[r, c] == '#' && col.a > 0f && (x == 0 || y == 0 || x == Ppc - 1 || y == Ppc - 1))
                    px = col * 0.7f;
                // pixels somem aos poucos: a lembrança "esfarela" em vez de só ficar transparente
                if (erode > 0f && Hash(x0 + x, y0 + y) < erode) px.a = 0f;
                pixels[(y0 + y) * w + x0 + x] = px;
            }
        }
    }

    // ── Interface (criada em tempo de execução) ──────────────────────────
    void BuildUI()
    {
        cellPx = diameter / cellsAcross;

        Transform canvas = GetComponentInParent<Canvas>() != null
            ? GetComponentInParent<Canvas>().transform
            : null;
        if (canvas == null)
        {
            var cv = GameObject.Find("GameCanvas");
            if (cv != null) canvas = cv.transform;
        }
        if (canvas == null)
        {
            Debug.LogWarning("[MiniMap] Nenhum Canvas encontrado.");
            enabled = false;
            return;
        }

        Sprite circle = MakeCircleSprite(128, 0f);
        Sprite ring = MakeCircleSprite(128, 0.06f);
        Sprite arrow = MakeArrowSprite(64);

        // Raiz: círculo escuro que funciona como máscara
        root = NewRect("MiniMapRoot", transform);
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(1f, 1f);
        root.anchoredPosition = new Vector2(-margin.x, -margin.y);
        root.sizeDelta = new Vector2(diameter, diameter);
        var bg = root.gameObject.AddComponent<Image>();
        bg.sprite = circle;
        bg.color = new Color(0f, 0f, 0f, 0.8f);
        bg.raycastTarget = false;
        var mask = root.gameObject.AddComponent<Mask>();
        mask.showMaskGraphic = true;
        group = root.gameObject.AddComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;

        // Gira em torno do centro do círculo
        rotator = NewRect("Rotator", root);
        rotator.anchorMin = rotator.anchorMax = new Vector2(0.5f, 0.5f);
        rotator.sizeDelta = Vector2.zero;

        mapRect = NewRect("Map", rotator);
        mapRect.anchorMin = mapRect.anchorMax = new Vector2(0.5f, 0.5f);
        mapRect.pivot = Vector2.zero;
        mapRect.sizeDelta = new Vector2(cols * cellPx, rows * cellPx);
        var raw = mapRect.gameObject.AddComponent<RawImage>();
        raw.texture = tex;
        raw.raycastTarget = false;

        // Seta do jogador (fixa no centro, sempre para cima)
        var arrowRT = NewRect("PlayerArrow", root);
        arrowRT.anchorMin = arrowRT.anchorMax = new Vector2(0.5f, 0.5f);
        arrowRT.sizeDelta = new Vector2(22f, 22f);
        var arrowImg = arrowRT.gameObject.AddComponent<Image>();
        arrowImg.sprite = arrow;
        arrowImg.color = playerColor;
        arrowImg.raycastTarget = false;

        // Moldura
        var ringRT = NewRect("Frame", root);
        ringRT.anchorMin = Vector2.zero;
        ringRT.anchorMax = Vector2.one;
        ringRT.offsetMin = ringRT.offsetMax = Vector2.zero;
        var ringImg = ringRT.gameObject.AddComponent<Image>();
        ringImg.sprite = ring;
        ringImg.color = new Color(0.35f, 0.32f, 0.3f, 1f);
        ringImg.raycastTarget = false;
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    /// <summary>Círculo cheio (ringWidth = 0) ou anel com a espessura dada (0-0.5 do raio).</summary>
    static Sprite MakeCircleSprite(int size, float ringWidth)
    {
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
        t.wrapMode = TextureWrapMode.Clamp;
        float rad = size / 2f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(rad, rad)) / rad;
                float outer = Mathf.Clamp01((1f - d) * size * 0.5f);           // borda suave
                float a = outer;
                if (ringWidth > 0f)
                    a *= Mathf.Clamp01((d - (1f - ringWidth)) * size * 0.5f);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        t.Apply();
        return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    static Sprite MakeArrowSprite(int size)
    {
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
        t.wrapMode = TextureWrapMode.Clamp;
        Vector2 a = new Vector2(size * 0.5f, size * 0.95f);  // ponta
        Vector2 b = new Vector2(size * 0.1f, size * 0.08f);
        Vector2 c = new Vector2(size * 0.5f, size * 0.3f);    // entalhe
        Vector2 d = new Vector2(size * 0.9f, size * 0.08f);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                bool inside = InTri(p, a, b, c) || InTri(p, a, c, d);
                t.SetPixel(x, y, inside ? Color.white : Color.clear);
            }
        t.Apply();
        return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = Sign(p, a, b), d2 = Sign(p, b, c), d3 = Sign(p, c, a);
        bool neg = d1 < 0 || d2 < 0 || d3 < 0;
        bool pos = d1 > 0 || d2 > 0 || d3 > 0;
        return !(neg && pos);
    }

    static float Sign(Vector2 p1, Vector2 p2, Vector2 p3)
    {
        return (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
    }

    // ── Chamado pelo editor ──────────────────────────────────────────────
    public void SetMazeData(string[] rowsData, float cell, int center, Transform playerTransform)
    {
        mazeRows = rowsData;
        cellSize = cell;
        centerCol = center;
        player = playerTransform;
    }
}
