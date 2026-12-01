using UnityEngine;

/// <summary>
/// Oblivion - Apparition
/// Uma silhueta escura de olhos pálidos que aparece no fim de corredores.
/// Quando o jogador a encara por um instante (ou chega perto demais), ela some
/// com um susto sonoro e tira um pouco de sanidade. Depois de um tempo ela
/// reaparece em outro ponto, sempre fora da vista do jogador.
///
/// Os pontos possíveis ("spots") são preenchidos pelo  Oblivion > Gerar Labirinto
/// (becos sem saída longe do início).
/// </summary>
public class Apparition : MonoBehaviour
{
    [Header("Onde pode aparecer (preenchido pelo editor)")]
    [SerializeField] private Vector3[] spots;

    [Header("Comportamento")]
    [Tooltip("Por quanto tempo o jogador precisa olhar para ela antes de sumir.")]
    [SerializeField] private float seenTime = 0.35f;
    [SerializeField] private float viewDistance = 18f;
    [Tooltip("Se o jogador chegar mais perto que isso, ela some na hora.")]
    [SerializeField] private float vanishDistance = 5f;
    [SerializeField] private float sanityDrain = 4f;
    [SerializeField] private Vector2 respawnDelay = new Vector2(25f, 55f);
    [Tooltip("Distância mínima do jogador para reaparecer.")]
    [SerializeField] private float minSpawnDistance = 12f;

    private Renderer[] renderers;
    private Transform player;
    private Camera cam;
    private bool visible;
    private float seenTimer;
    private float respawnAt;
    private int lastSpot = -1;

    void Start()
    {
        renderers = GetComponentsInChildren<Renderer>(true);
        var p = GameObject.FindGameObjectWithTag("Player");
        if (p != null) player = p.transform;
        cam = Camera.main;

        SetVisible(false);
        respawnAt = Time.time + Random.Range(15f, 30f); // primeira aparição demora um pouco
    }

    void Update()
    {
        if (player == null || cam == null || spots == null || spots.Length == 0) return;
        if (GameController.Instance != null && GameController.Instance.State != GameController.GameState.Playing) return;

        if (visible)
        {
            // Sempre "olhando" para o jogador
            Vector3 look = player.position - transform.position;
            look.y = 0f;
            if (look.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(look);

            float dist = Vector3.Distance(player.position, transform.position);
            if (dist < vanishDistance) { Vanish(); return; }

            seenTimer = IsSeen() ? seenTimer + Time.deltaTime : 0f;
            if (seenTimer >= seenTime) Vanish();
        }
        else if (Time.time >= respawnAt)
        {
            TrySpawn();
        }
    }

    bool IsSeen()
    {
        return IsVisibleFrom(transform.position + Vector3.up * 1.6f);
    }

    bool IsVisibleFrom(Vector3 point)
    {
        Vector3 vp = cam.WorldToViewportPoint(point);
        if (vp.z <= 0f || vp.z > viewDistance) return false;
        if (vp.x < 0.1f || vp.x > 0.9f || vp.y < 0.05f || vp.y > 0.95f) return false;
        // Linha de visão livre (paredes bloqueiam)
        return !Physics.Linecast(cam.transform.position, point, ~0, QueryTriggerInteraction.Ignore);
    }

    void TrySpawn()
    {
        for (int attempt = 0; attempt < 8; attempt++)
        {
            int i = Random.Range(0, spots.Length);
            if (i == lastSpot && spots.Length > 1) continue;

            Vector3 pos = spots[i];
            if (Vector3.Distance(pos, player.position) < minSpawnDistance) continue;
            if (IsVisibleFrom(pos + Vector3.up * 1.6f)) continue; // nunca surge na frente do jogador

            transform.position = pos;
            lastSpot = i;
            seenTimer = 0f;
            SetVisible(true);
            return;
        }
        respawnAt = Time.time + 3f; // tenta de novo daqui a pouco
    }

    void Vanish()
    {
        SetVisible(false);
        ProceduralAmbience.Instance?.PlaySting(transform.position + Vector3.up * 1.6f);
        SanitySystem.Instance?.DrainSanity(sanityDrain);
        // o susto arranca pedaços da memória do mapa
        var map = FindObjectOfType<MiniMap>();
        if (map != null) map.ShatterMemory(0.35f);
        respawnAt = Time.time + Random.Range(respawnDelay.x, respawnDelay.y);
    }

    void SetVisible(bool v)
    {
        visible = v;
        if (renderers == null) return;
        foreach (var r in renderers)
            if (r != null) r.enabled = v;
    }

    public void SetSpots(Vector3[] newSpots) { spots = newSpots; }
}
