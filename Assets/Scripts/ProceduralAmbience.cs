using UnityEngine;

/// <summary>
/// Oblivion - ProceduralAmbience
/// Som de terror 100% gerado por código (não precisa importar nenhum áudio):
///  - Drone grave e contínuo, com vento abafado, em loop.
///  - Eventos aleatórios em 3D ao redor do jogador: goteiras, batidas,
///    rangidos e sussurros (os sussurros só aparecem com a sanidade baixa).
///  - Batimento cardíaco que acelera e fica mais alto conforme a sanidade cai.
///  - "Sting" (susto) chamado pela Apparition quando ela some.
///
/// Os eventos ficam mais frequentes quanto menor a sanidade.
/// Convive com o AudioManager: se você importar clips de verdade, os dois tocam.
/// </summary>
public class ProceduralAmbience : MonoBehaviour
{
    public static ProceduralAmbience Instance { get; private set; }

    [Header("Volumes")]
    [SerializeField, Range(0f, 1f)] private float droneVolume = 0.3f;
    [SerializeField, Range(0f, 1f)] private float eventVolume = 0.6f;
    [SerializeField, Range(0f, 1f)] private float heartbeatMaxVolume = 0.55f;
    [SerializeField, Range(0f, 1f)] private float stingVolume = 0.8f;

    [Header("Eventos aleatórios")]
    [SerializeField] private Vector2 eventInterval = new Vector2(8f, 20f);
    [SerializeField] private Vector2 eventDistance = new Vector2(6f, 15f);

    [Header("Batimento cardíaco")]
    [Tooltip("Abaixo desta sanidade (0-1) o coração começa a ser ouvido.")]
    [SerializeField, Range(0f, 1f)] private float heartbeatStartsAt = 0.6f;

    const int SR = 44100;

    private AudioSource drone, heart, stingSource;
    private AudioSource[] pool;
    private int poolIndex;
    private AudioClip drip, knock, creak, whisper, sting, heartbeat;
    private float nextEventTime, nextBeatTime;
    private System.Random rng = new System.Random(1234);

    // ═════════════════════════════════════════════════════════════════════
    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        drip      = MakeClip("Drip",      GenDrip());
        knock     = MakeClip("Knock",     GenKnock());
        creak     = MakeClip("Creak",     GenCreak());
        whisper   = MakeClip("Whisper",   GenWhisper());
        sting     = MakeClip("Sting",     GenSting());
        heartbeat = MakeClip("Heartbeat", GenHeartbeat());

        drone = NewSource("Drone", false);
        drone.clip = MakeClip("Drone", GenDrone(20f));
        drone.loop = true;
        drone.volume = droneVolume;

        heart = NewSource("Heartbeat", false);
        heart.clip = heartbeat;

        stingSource = NewSource("Sting", true);
        stingSource.spatialBlend = 0.6f;

        pool = new AudioSource[4];
        for (int i = 0; i < pool.Length; i++)
        {
            pool[i] = NewSource("Event" + i, true);
            var reverb = pool[i].gameObject.AddComponent<AudioReverbFilter>();
            reverb.reverbPreset = AudioReverbPreset.Cave;
        }

        nextEventTime = Time.time + 4f;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        bool playing = GameController.Instance == null
            || GameController.Instance.State == GameController.GameState.Playing;

        if (!playing)
        {
            if (drone.isPlaying) drone.Pause();
            heart.volume = 0f;
            return;
        }
        if (!drone.isPlaying) drone.Play();

        Transform listener = Camera.main != null ? Camera.main.transform : transform;
        float sanity = SanitySystem.Instance != null ? SanitySystem.Instance.GetSanityNormalized() : 1f;

        // Drone fica um pouco mais alto quando a sanidade cai
        drone.volume = droneVolume * Mathf.Lerp(1.5f, 1f, sanity);

        // ── Eventos aleatórios ──────────────────────────────────────────
        if (Time.time >= nextEventTime)
        {
            PlayRandomEvent(listener.position, sanity);
            float wait = Mathf.Lerp(eventInterval.x, eventInterval.y, (float)rng.NextDouble());
            nextEventTime = Time.time + wait * Mathf.Lerp(0.45f, 1f, sanity);
        }

        // ── Coração ─────────────────────────────────────────────────────
        float fear = Mathf.Clamp01((heartbeatStartsAt - sanity) / Mathf.Max(0.01f, heartbeatStartsAt));
        heart.volume = heartbeatMaxVolume * fear;
        if (fear > 0f && Time.time >= nextBeatTime)
        {
            float bpm = Mathf.Lerp(65f, 140f, fear);
            heart.Play();
            nextBeatTime = Time.time + 60f / bpm;
        }
    }

    // ── API pública ──────────────────────────────────────────────────────
    public enum Sfx { Drip, Knock, Creak, Whisper, Sting }

    public void PlaySting(Vector3 position)
    {
        stingSource.transform.position = position;
        stingSource.PlayOneShot(sting, stingVolume);
    }

    /// <summary>Toca um dos sons gerados num ponto do mundo (portas, sustos, eventos da história).</summary>
    public void PlaySfx(Sfx kind, Vector3 position, float volume = 1f, float pitch = 1f)
    {
        if (kind == Sfx.Sting) { PlaySting(position); return; }
        AudioClip clip = kind == Sfx.Drip ? drip : kind == Sfx.Knock ? knock : kind == Sfx.Creak ? creak : whisper;
        var src = pool[poolIndex];
        poolIndex = (poolIndex + 1) % pool.Length;
        src.transform.position = position;
        src.pitch = pitch;
        src.clip = clip;
        src.volume = eventVolume * volume;
        src.Play();
    }

    /// <summary>Zumbido etéreo em loop (usado pela luz da saída).</summary>
    public static AudioClip MakeHumClip()
    {
        float seconds = 4f; // frequências múltiplas de 0.25 Hz => loop sem emenda
        int n = (int)(SR * seconds);
        var d = new float[n];
        float[] f = { 110f, 164.75f, 220f, 277.25f, 329.5f };
        float[] a = { 0.30f, 0.22f, 0.18f, 0.10f, 0.07f };
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / SR;
            float trem = 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 0.5f * t);
            float s = 0f;
            for (int k = 0; k < f.Length; k++)
                s += a[k] * Mathf.Sin(2f * Mathf.PI * f[k] * t + k);
            d[i] = s * trem;
        }
        return MakeClip("ExitHum", d);
    }

    // ── Internos ─────────────────────────────────────────────────────────
    void PlayRandomEvent(Vector3 around, float sanity)
    {
        double roll = rng.NextDouble();
        AudioClip clip;
        if (roll < 0.35) clip = drip;
        else if (roll < 0.55) clip = knock;
        else if (roll < 0.80) clip = creak;
        else clip = sanity < 0.7f ? whisper : drip;

        float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
        float dist = Mathf.Lerp(eventDistance.x, eventDistance.y, (float)rng.NextDouble());
        Vector3 pos = around + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * dist;
        pos.y = clip == drip ? 3.5f : 1.5f;

        var src = pool[poolIndex];
        poolIndex = (poolIndex + 1) % pool.Length;
        src.transform.position = pos;
        src.pitch = Mathf.Lerp(0.85f, 1.15f, (float)rng.NextDouble());
        src.clip = clip;
        src.volume = eventVolume;
        src.Play();
    }

    AudioSource NewSource(string name, bool spatial)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.spatialBlend = spatial ? 1f : 0f;
        s.rolloffMode = AudioRolloffMode.Logarithmic;
        s.minDistance = 3f;
        s.maxDistance = 40f;
        s.dopplerLevel = 0f;
        return s;
    }

    static AudioClip MakeClip(string name, float[] data)
    {
        float peak = 0f;
        for (int i = 0; i < data.Length; i++) peak = Mathf.Max(peak, Mathf.Abs(data[i]));
        if (peak > 0.0001f)
        {
            float g = 0.9f / peak;
            for (int i = 0; i < data.Length; i++) data[i] *= g;
        }
        var clip = AudioClip.Create(name, data.Length, 1, SR, false);
        clip.SetData(data, 0);
        return clip;
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Síntese
    // ═════════════════════════════════════════════════════════════════════
    float White() { return (float)rng.NextDouble() * 2f - 1f; }

    float[] GenDrone(float seconds)
    {
        int n = (int)(SR * seconds);
        int fade = SR; // 1 s de crossfade => o ruído também fecha o loop sem estalo
        var noise = new float[n + fade];
        float brown = 0f, lp = 0f;
        for (int i = 0; i < noise.Length; i++)
        {
            brown = 0.997f * brown + 0.03f * White();
            lp += 0.02f * (brown - lp);
            noise[i] = lp;
        }

        var d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / SR;
            // frequências múltiplas de 1/20 Hz => o loop de 20 s não tem emenda
            float lfo1 = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 0.1f * t);
            float lfo2 = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 0.15f * t + 1f);
            float tone =
                0.30f * Mathf.Sin(2f * Mathf.PI * 41.2f * t) * lfo1 +
                0.16f * Mathf.Sin(2f * Mathf.PI * 55.05f * t) +
                0.10f * Mathf.Sin(2f * Mathf.PI * 77.8f * t) * lfo2 +   // trítono: inquietante
                0.05f * Mathf.Sin(2f * Mathf.PI * 155.6f * t) * lfo2;

            float nz = noise[i];
            if (i < fade)
            {
                float k = (float)i / fade;
                nz = noise[i] * k + noise[n + i] * (1f - k);
            }
            d[i] = tone + nz * 2.2f;
        }
        return d;
    }

    float[] GenDrip()
    {
        int n = (int)(SR * 1.6f); // inclui cauda para o reverb
        var d = new float[n];
        float phase = 0f;
        for (int i = 0; i < (int)(SR * 0.35f); i++)
        {
            float t = (float)i / SR;
            float f = 500f + 1100f * Mathf.Exp(-t * 30f);
            phase += 2f * Mathf.PI * f / SR;
            d[i] = Mathf.Sin(phase) * Mathf.Exp(-t * 22f);
        }
        return d;
    }

    float[] GenKnock()
    {
        int n = (int)(SR * 2.4f);
        var d = new float[n];
        int hits = 2 + rng.Next(2);
        for (int h = 0; h < hits; h++)
        {
            int start = (int)(SR * (0.05f + h * 0.42f));
            float amp = h == hits - 1 ? 1f : 0.8f;
            for (int i = 0; i < (int)(SR * 0.3f) && start + i < n; i++)
            {
                float t = (float)i / SR;
                float f = 55f + 45f * Mathf.Exp(-t * 30f);
                float s = Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 16f)
                        + White() * Mathf.Exp(-t * 70f) * 0.35f;
                d[start + i] += s * amp;
            }
        }
        return d;
    }

    float[] GenCreak()
    {
        float len = 1.6f;
        int n = (int)(SR * (len + 1f));
        var d = new float[n];
        float phase = 0f;
        for (int i = 0; i < (int)(SR * len); i++)
        {
            float t = (float)i / SR;
            float env = Mathf.Clamp01(t / 0.2f) * Mathf.Clamp01((len - t) / 0.4f);
            float f = 170f + 60f * Mathf.Sin(2f * Mathf.PI * 0.6f * t) + 8f * White();
            phase += 2f * Mathf.PI * f / SR;
            // "agarra e solta" da madeira
            float stick = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 21f * t), 3f);
            float s = Mathf.Sin(phase) + 0.5f * Mathf.Sin(phase * 2f) + 0.3f * Mathf.Sin(phase * 3.01f);
            d[i] = s * stick * env * 0.5f;
        }
        return d;
    }

    float[] GenWhisper()
    {
        float len = 2.4f;
        int n = (int)(SR * (len + 1f));
        var d = new float[n];
        float x1 = 0, x2 = 0, y1 = 0, y2 = 0;
        float b0 = 0, b2 = 0, a0 = 1, a1 = 0, a2 = 0;
        for (int i = 0; i < (int)(SR * len); i++)
        {
            float t = (float)i / SR;
            if (i % 64 == 0)
            {
                // centro do filtro passeia: parece "sílabas"
                float fc = 1800f + 1400f * Mathf.Sin(2f * Mathf.PI * 1.7f * t) * Mathf.Sin(2f * Mathf.PI * 0.6f * t);
                float w0 = 2f * Mathf.PI * fc / SR;
                float alpha = Mathf.Sin(w0) / (2f * 6f);
                b0 = alpha; b2 = -alpha;
                a0 = 1f + alpha; a1 = -2f * Mathf.Cos(w0); a2 = 1f - alpha;
            }
            float x = White();
            float y = (b0 * x + b2 * x2 - a1 * y1 - a2 * y2) / a0;
            x2 = x1; x1 = x; y2 = y1; y1 = y;

            float syll = Mathf.Abs(Mathf.Sin(2f * Mathf.PI * 2.6f * t));
            float env = Mathf.Clamp01(t / 0.3f) * Mathf.Clamp01((len - t) / 0.6f);
            d[i] = y * syll * env;
        }
        return d;
    }

    float[] GenSting()
    {
        int n = (int)(SR * 2.6f);
        var d = new float[n];
        float[] f = { 587.3f, 622.3f, 932.3f, 987.8f, 1244.5f };
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / SR;
            float env = Mathf.Clamp01(t / 0.03f) * Mathf.Exp(-t * 1.3f);
            float trem = 0.7f + 0.3f * Mathf.Sin(2f * Mathf.PI * 9f * t);
            float s = 0f;
            for (int k = 0; k < f.Length; k++)
                s += Mathf.Sin(2f * Mathf.PI * f[k] * t * (1f + 0.002f * Mathf.Sin(t * 13f + k)));
            s = s / f.Length * env * trem;
            s += Mathf.Sin(2f * Mathf.PI * 43f * t) * Mathf.Exp(-t * 2.5f) * 0.9f;   // pancada grave
            s += White() * Mathf.Exp(-t * 9f) * 0.25f;
            d[i] = s;
        }
        return d;
    }

    float[] GenHeartbeat()
    {
        int n = (int)(SR * 0.7f);
        var d = new float[n];
        AddBeat(d, 0, 1f, 48f);
        AddBeat(d, (int)(SR * 0.26f), 0.7f, 58f);
        return d;
    }

    static void AddBeat(float[] d, int start, float amp, float f)
    {
        for (int i = 0; i < (int)(SR * 0.18f) && start + i < d.Length; i++)
        {
            float t = (float)i / SR;
            float s = Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 22f)
                    + 0.5f * Mathf.Sin(2f * Mathf.PI * f * 1.8f * t) * Mathf.Exp(-t * 35f);
            d[start + i] += s * amp;
        }
    }
}
