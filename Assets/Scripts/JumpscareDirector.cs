using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Oblivion - JumpscareDirector
/// Centraliza os sustos do jogo. "O terror não é só visual, é mecânico":
/// todo susto custa sanidade e arranca um pedaço do mapa.
///  - Scare(): a figura surge num ponto, com clarão, tranco na câmera e som.
///  - ShowFigure()/HideFigure(): figura parada (para sustos de "olhe para trás").
///  - Blackout(): apaga as luzes ao redor por alguns segundos.
/// A figura é uma cópia do visual da Apparition (corpo negro, olhos pálidos).
/// </summary>
public class JumpscareDirector : MonoBehaviour
{
    public static JumpscareDirector Instance { get; private set; }

    [SerializeField] private float defaultSanityLoss = 10f;
    [SerializeField] private float defaultMapLoss = 0.3f;
    [SerializeField] private Color flashColor = new Color(0.5f, 0.02f, 0.02f, 0.85f);

    private Transform figure;
    private Image flash;
    private Coroutine flashRoutine, hideRoutine;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    void Start()
    {
        BuildFigure();
        BuildFlash();
    }

    // ── API ──────────────────────────────────────────────────────────────
    /// <summary>Susto completo: figura em "position" olhando para "lookAt".</summary>
    public void Scare(Vector3 position, Vector3 lookAt, float visibleSeconds = 0.45f,
                      float sanityLoss = -1f, float mapLoss = -1f)
    {
        ShowFigure(position, lookAt);
        if (hideRoutine != null) StopCoroutine(hideRoutine);
        hideRoutine = StartCoroutine(HideAfter(visibleSeconds));
        Punish(position, sanityLoss, mapLoss);
    }

    /// <summary>Só os efeitos (som, clarão, tranco, sanidade, mapa), sem figura.</summary>
    public void Punish(Vector3 soundAt, float sanityLoss = -1f, float mapLoss = -1f)
    {
        ProceduralAmbience.Instance?.PlaySting(soundAt);
        Flash();
        var cam = Camera.main;
        if (cam != null)
        {
            var fx = cam.GetComponent<CameraEffects>();
            if (fx != null) fx.Kick(0.14f, 0.5f);
        }
        SanitySystem.Instance?.DrainSanity(sanityLoss < 0f ? defaultSanityLoss : sanityLoss);
        var map = FindObjectOfType<MiniMap>();
        if (map != null) map.ShatterMemory(mapLoss < 0f ? defaultMapLoss : mapLoss);
    }

    public void ShowFigure(Vector3 position, Vector3 lookAt)
    {
        if (figure == null) return;
        Vector3 dir = lookAt - position; dir.y = 0f;
        figure.position = position;
        figure.rotation = dir.sqrMagnitude > 0.001f ? Quaternion.LookRotation(dir) : Quaternion.identity;
        figure.gameObject.SetActive(true);
    }

    public void HideFigure()
    {
        if (figure != null) figure.gameObject.SetActive(false);
    }

    public bool FigureVisible => figure != null && figure.gameObject.activeSelf;

    /// <summary>Apaga todas as luzes num raio por alguns segundos (a lanterna não conta).</summary>
    public void Blackout(Vector3 center, float radius, float seconds)
    {
        StartCoroutine(BlackoutRoutine(center, radius, seconds));
    }

    /// <summary>Um ponto livre a "distance" na direção dada, sem atravessar parede.</summary>
    public static Vector3 FreeSpot(Vector3 from, Vector3 dir, float distance)
    {
        dir.y = 0f; dir.Normalize();
        Vector3 origin = new Vector3(from.x, 1.2f, from.z);
        RaycastHit hit;
        if (Physics.SphereCast(origin, 0.35f, dir, out hit, distance, ~0, QueryTriggerInteraction.Ignore))
            distance = Mathf.Max(0.6f, hit.distance - 0.2f);
        Vector3 p = origin + dir * distance;
        p.y = 0f;
        return p;
    }

    // ── Internos ─────────────────────────────────────────────────────────
    IEnumerator HideAfter(float seconds)
    {
        // pisca duas vezes antes de sumir
        yield return new WaitForSeconds(seconds);
        for (int i = 0; i < 2 && figure != null; i++)
        {
            figure.gameObject.SetActive(false);
            yield return new WaitForSeconds(0.05f);
            figure.gameObject.SetActive(true);
            yield return new WaitForSeconds(0.04f);
        }
        HideFigure();
        hideRoutine = null;
    }

    IEnumerator BlackoutRoutine(Vector3 center, float radius, float seconds)
    {
        var off = new List<Light>();
        var camLights = Camera.main != null ? Camera.main.GetComponentsInChildren<Light>(true) : new Light[0];
        var keep = new HashSet<Light>(camLights);
        foreach (var l in FindObjectsOfType<Light>())
        {
            if (!l.enabled || keep.Contains(l) || l.type == LightType.Directional) continue;
            if (l.GetComponentInParent<PlayerController>() != null) continue;
            if ((l.transform.position - center).sqrMagnitude > radius * radius) continue;
            l.enabled = false;
            var fl = l.GetComponent<FlickerLight>();
            if (fl != null) fl.enabled = false;
            if (l.transform.parent != null)
            {
                var flame = l.transform.parent.Find("Flame");
                if (flame != null) flame.gameObject.SetActive(false);
            }
            off.Add(l);
        }
        yield return new WaitForSeconds(seconds);
        foreach (var l in off)
        {
            if (l == null) continue;
            l.enabled = true;
            var fl = l.GetComponent<FlickerLight>();
            if (fl != null) fl.enabled = true;
            if (l.transform.parent != null)
            {
                var flame = l.transform.parent.Find("Flame");
                if (flame != null) flame.gameObject.SetActive(true);
            }
        }
    }

    void Flash()
    {
        if (flash == null) return;
        if (flashRoutine != null) StopCoroutine(flashRoutine);
        flashRoutine = StartCoroutine(FlashRoutine());
    }

    IEnumerator FlashRoutine()
    {
        flash.color = flashColor;
        yield return new WaitForSeconds(0.06f);
        flash.color = new Color(0f, 0f, 0f, 0.9f);
        yield return new WaitForSeconds(0.05f);
        for (float t = 0f; t < 0.7f; t += Time.deltaTime)
        {
            flash.color = Color.Lerp(flashColor, Color.clear, t / 0.7f);
            yield return null;
        }
        flash.color = Color.clear;
        flashRoutine = null;
    }

    void BuildFigure()
    {
        var src = GameObject.Find("Apparition");
        figure = new GameObject("ScareFigure").transform;
        if (src != null)
        {
            foreach (Transform child in src.transform)
            {
                var copy = Instantiate(child.gameObject, figure);
                copy.name = child.name;
                copy.transform.localPosition = child.localPosition;
                copy.transform.localRotation = child.localRotation;
                copy.transform.localScale = child.localScale;
                copy.SetActive(true);
            }
        }
        else
        {
            // reserva: silhueta simples
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(figure, false);
            body.transform.localPosition = new Vector3(0f, 1.05f, 0f);
            body.transform.localScale = new Vector3(0.42f, 1.05f, 0.3f);
            body.GetComponent<Renderer>().material.color = Color.black;
        }
        foreach (var c in figure.GetComponentsInChildren<Collider>()) Destroy(c);
        // a Apparition esconde o próprio corpo desligando os renderers; a cópia precisa deles ligados
        foreach (var r in figure.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
        figure.gameObject.SetActive(false);
    }

    void BuildFlash()
    {
        var cv = GameObject.Find("GameCanvas");
        if (cv == null) return;
        var go = new GameObject("ScareFlash", typeof(RectTransform));
        go.layer = cv.layer;
        go.transform.SetParent(cv.transform, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        var menu = cv.transform.Find("MainMenuPanel");
        if (menu != null) rt.SetSiblingIndex(menu.GetSiblingIndex());
        flash = go.AddComponent<Image>();
        flash.color = Color.clear;
        flash.raycastTarget = false;
    }
}
