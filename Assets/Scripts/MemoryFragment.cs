using System.Collections;
using UnityEngine;

/// <summary>
/// Oblivion - MemoryFragment
/// Um objeto do passado do protagonista (xícara, retrato, relógio, carta, chave),
/// um por estágio do luto. Flutua num pedestal com uma luz fria.
///  [E] Encarar: lê a lembrança, perde um pouco de sanidade, mas o mapa volta inteiro.
///  [Q] Deixar para lá: recupera sanidade na hora, mas esquece parte do mapa.
/// A escolha fica guardada no StoryManager e muda o final.
/// </summary>
[RequireComponent(typeof(Collider))]
public class MemoryFragment : MonoBehaviour, IInteractable
{
    [SerializeField, Range(0, StoryData.StageCount - 1)] private int stage;
    [SerializeField] private Transform visual;
    [SerializeField] private Light glow;
    [Tooltip("Distância em que o fragmento começa a sussurrar o pensamento de aproximação.")]
    [SerializeField] private float noticeDistance = 6f;

    private bool taken, noticed;
    private Vector3 basePos;
    private float baseIntensity;
    private Transform player;

    public int Stage => stage;
    public string Prompt => StoryData.PromptFragment;
    public bool CanInteract => !taken;

    void Start()
    {
        if (visual != null) basePos = visual.localPosition;
        if (glow != null) baseIntensity = glow.intensity;
        var p = GameObject.FindGameObjectWithTag("Player");
        if (p != null) player = p.transform;
    }

    void Update()
    {
        if (taken) return;
        float t = Time.time;
        if (visual != null)
        {
            visual.localPosition = basePos + Vector3.up * Mathf.Sin(t * 1.3f + stage) * 0.05f;
            visual.Rotate(0f, 18f * Time.deltaTime, 0f, Space.World);
        }
        if (glow != null)
            glow.intensity = baseIntensity * (0.7f + 0.3f * Mathf.PerlinNoise(t * 1.7f, stage * 3.1f));

        // perto da lembrança: um sussurro e um pensamento
        if (!noticed && player != null && (player.position - transform.position).sqrMagnitude < noticeDistance * noticeDistance)
        {
            noticed = true;
            ProceduralAmbience.Instance?.PlaySfx(ProceduralAmbience.Sfx.Whisper, transform.position + Vector3.up * 1.2f, 0.5f, 1.15f);
            StoryManager.Instance?.Think("Isso... eu conheço isso.", 2.5f);
        }
    }

    public void Interact(bool secondary)
    {
        if (taken) return;
        taken = true;
        StoryManager.Instance?.ResolveMemory(stage, !secondary);
        StartCoroutine(Vanish(!secondary));
    }

    IEnumerator Vanish(bool faced)
    {
        foreach (var c in GetComponents<Collider>()) c.enabled = false;
        Vector3 s0 = visual != null ? visual.localScale : Vector3.one;
        float i0 = glow != null ? glow.intensity : 0f;
        // encarar: a luz cresce antes de sumir; fugir: apaga de uma vez, como uma porta batendo
        float dur = faced ? 1.6f : 0.35f;
        for (float t = 0f; t < dur; t += Time.deltaTime)
        {
            float k = t / dur;
            if (visual != null) visual.localScale = s0 * (1f - k);
            if (glow != null) glow.intensity = faced ? i0 * (1f + 2f * Mathf.Sin(k * Mathf.PI)) * (1f - k * 0.5f) : i0 * (1f - k);
            yield return null;
        }
        if (visual != null) visual.gameObject.SetActive(false);
        if (glow != null) glow.enabled = false;
    }

    // ── Chamado pelo editor ──────────────────────────────────────────────
    public void Setup(int stageIndex, Transform visualRoot, Light light)
    {
        stage = stageIndex;
        visual = visualRoot;
        glow = light;
    }
}
