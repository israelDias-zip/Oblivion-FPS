using UnityEngine;

/// <summary>
/// Oblivion - FlickerLight
/// Faz uma luz tremer como chama de vela, com "quedas" ocasionais em que ela
/// quase apaga. Usado nas velas das paredes e na luz da saída.
///
/// SETUP: coloque num GameObject com Light. (Opcional) arraste o Renderer da
/// chama em "Flame Renderer" para ela encolher junto com a luz.
/// </summary>
[RequireComponent(typeof(Light))]
public class FlickerLight : MonoBehaviour
{
    [SerializeField] private float baseIntensity = 0f; // 0 = usa a intensidade atual da Light
    [SerializeField, Range(0f, 1f)] private float flickerAmount = 0.3f;
    [SerializeField] private float flickerSpeed = 7f;
    [Tooltip("Chance (por segundo) da luz quase apagar por um instante.")]
    [SerializeField, Range(0f, 2f)] private float dropoutsPerSecond = 0.15f;
    [SerializeField] private Transform flameRenderer;

    private Light lightComp;
    private float seed;
    private float dropTimer;
    private Vector3 flameScale;

    public float BaseIntensity
    {
        get { return baseIntensity; }
        set { baseIntensity = value; }
    }

    void Awake()
    {
        lightComp = GetComponent<Light>();
        if (baseIntensity <= 0f) baseIntensity = lightComp.intensity;
        seed = Random.value * 100f;
        if (flameRenderer != null) flameScale = flameRenderer.localScale;
    }

    void Update()
    {
        float n = Mathf.PerlinNoise(seed, Time.time * flickerSpeed);
        float k = 1f - flickerAmount + n * flickerAmount * 2f;

        if (dropTimer > 0f)
        {
            dropTimer -= Time.deltaTime;
            k *= 0.12f;
        }
        else if (Random.value < dropoutsPerSecond * Time.deltaTime)
        {
            dropTimer = Random.Range(0.05f, 0.3f);
        }

        lightComp.intensity = baseIntensity * k;

        if (flameRenderer != null)
            flameRenderer.localScale = flameScale * Mathf.Lerp(0.6f, 1.1f, Mathf.Clamp01(k));
    }
}
