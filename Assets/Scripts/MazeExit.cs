using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Oblivion - MazeExit (versão 3D, "a porta")
/// A saída é uma passagem de pedra com uma porta velha entreaberta. Do outro
/// lado vaza uma luz fria e pálida, acompanhada de um zumbido etéreo que fica
/// mais forte conforme o jogador se aproxima.
///
/// Ao atravessar a porta (trigger), a tela é tomada por um clarão branco e
/// só então o GameController registra a vitória.
///
/// Tudo é montado pelo  Oblivion > Gerar Labirinto.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class MazeExit : MonoBehaviour
{
    [Header("Luz que vaza da porta")]
    [SerializeField] private Light exitLight;
    [SerializeField] private Color exitColor = new Color(0.75f, 0.85f, 1f, 1f);
    [SerializeField] private float baseIntensity = 2.2f;
    [SerializeField] private Renderer[] glowRenderers;
    [SerializeField] private float glowStrength = 2.5f;

    [Header("Porta")]
    [SerializeField] private Transform door;
    [SerializeField] private float doorOpenAngle = 70f;
    [Tooltip("A porta balança um pouco sozinha, como se houvesse vento do outro lado.")]
    [SerializeField] private float doorSwayAngle = 3f;

    [Header("Som")]
    [SerializeField] private bool playHum = true;
    [SerializeField, Range(0f, 1f)] private float humVolume = 0.45f;

    [Header("Fuga")]
    [SerializeField] private Image fadeImage;
    [SerializeField] private float fadeDuration = 1.6f;

    private AudioSource hum;
    private Transform player;
    private bool escaping;
    private Material[] glowMats;

    void Awake()
    {
        GetComponent<BoxCollider>().isTrigger = true;

        if (exitLight != null) exitLight.color = exitColor;

        if (glowRenderers != null)
        {
            glowMats = new Material[glowRenderers.Length];
            for (int i = 0; i < glowRenderers.Length; i++)
            {
                if (glowRenderers[i] == null) continue;
                glowMats[i] = glowRenderers[i].material; // instância própria
                glowMats[i].EnableKeyword("_EMISSION");
            }
        }

        if (playHum)
        {
            hum = gameObject.AddComponent<AudioSource>();
            hum.clip = ProceduralAmbience.MakeHumClip();
            hum.loop = true;
            hum.playOnAwake = false;
            hum.spatialBlend = 1f;
            hum.rolloffMode = AudioRolloffMode.Linear;
            hum.minDistance = 2f;
            hum.maxDistance = 18f;
            hum.volume = humVolume;
            hum.dopplerLevel = 0f;
        }

        if (fadeImage != null)
        {
            var c = fadeImage.color;
            c.a = 0f;
            fadeImage.color = c;
        }
    }

    void Start()
    {
        var p = GameObject.FindGameObjectWithTag("Player");
        if (p != null) player = p.transform;
    }

    void Update()
    {
        bool playing = GameController.Instance == null
            || GameController.Instance.State == GameController.GameState.Playing;

        if (hum != null)
        {
            if (playing && !hum.isPlaying) hum.Play();
            else if (!playing && !escaping && hum.isPlaying) hum.Pause();
        }

        // Quanto mais perto, mais "viva" a luz fica
        float near = 0f;
        if (player != null)
            near = 1f - Mathf.Clamp01(Vector3.Distance(player.position, transform.position) / 16f);

        float t = Time.time;
        float breathe = 0.85f + 0.15f * Mathf.Sin(t * 1.3f) + 0.08f * (Mathf.PerlinNoise(t * 3f, 0.5f) - 0.5f);
        float k = breathe * (1f + near * 0.6f);
        if (escaping) k = 4f;

        if (exitLight != null) exitLight.intensity = baseIntensity * k;

        if (glowMats != null)
        {
            Color e = exitColor * glowStrength * k;
            foreach (var m in glowMats)
                if (m != null) m.SetColor("_EmissionColor", e);
        }

        if (door != null)
        {
            float sway = Mathf.Sin(t * 0.7f) * doorSwayAngle + (Mathf.PerlinNoise(t * 0.5f, 3f) - 0.5f) * doorSwayAngle;
            door.localRotation = Quaternion.Euler(0f, doorOpenAngle + sway, 0f);
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (escaping || !other.CompareTag("Player") || FinalChoice.LookingBack) return;
        if (GameController.Instance != null && GameController.Instance.State != GameController.GameState.Playing) return;
        StartCoroutine(Escape());
    }

    /// <summary>Atravessa a porta (chamado pela escolha final "Seguir em frente").</summary>
    public void Leave()
    {
        if (escaping) return;
        if (GameController.Instance != null && GameController.Instance.State != GameController.GameState.Playing) return;
        StartCoroutine(Escape());
    }

    IEnumerator Escape()
    {
        escaping = true;
        float e = 0f;
        while (e < fadeDuration)
        {
            e += Time.unscaledDeltaTime;
            if (fadeImage != null)
            {
                var c = fadeImage.color;
                c.a = Mathf.SmoothStep(0f, 1f, e / fadeDuration);
                fadeImage.color = c;
            }
            if (hum != null) hum.volume = Mathf.Lerp(humVolume, 1f, e / fadeDuration);
            yield return null;
        }

        // O final depende das lembranças encaradas (StoryManager); sem história, vitória simples
        if (StoryManager.Instance != null) StoryManager.Instance.FinishGame(false);
        else GameController.Instance?.TriggerWin();

        // Depois da vitória o clarão vira escuridão aos poucos
        e = 0f;
        while (e < 2f)
        {
            e += Time.unscaledDeltaTime;
            if (fadeImage != null)
                fadeImage.color = Color.Lerp(Color.white, Color.black, e / 2f);
            if (hum != null) hum.volume = Mathf.Lerp(1f, 0f, e / 2f);
            yield return null;
        }
        if (hum != null) hum.Stop();
    }

#if UNITY_EDITOR
    void OnDrawGizmos()
    {
        var col = GetComponent<BoxCollider>();
        if (col == null) return;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.7f, 0.85f, 1f, 0.25f);
        Gizmos.DrawCube(col.center, col.size);
        Gizmos.color = new Color(0.7f, 0.85f, 1f, 1f);
        Gizmos.DrawWireCube(col.center, col.size);
    }
#endif
}
