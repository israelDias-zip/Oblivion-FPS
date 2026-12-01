using System.Collections;
using UnityEngine;

/// <summary>
/// Oblivion - SpookyDoor
/// Porta de madeira velha num batente de pedra. [E] abre (sempre para longe
/// do jogador, rangendo). Algumas portas escondem um susto do outro lado.
/// Também pode começar trancada e ser aberta por outro sistema (Unlock()).
/// </summary>
public class SpookyDoor : MonoBehaviour, IInteractable
{
    [SerializeField] private Transform pivot;
    [SerializeField] private float openAngle = 100f;
    [SerializeField] private float openSeconds = 1.1f;

    [Header("Susto")]
    [SerializeField] private bool scare;
    [SerializeField] private float scareDelay = 0.35f;
    [SerializeField] private float scareSanity = 10f;

    [Header("Tranca")]
    [SerializeField] private bool locked;
    [SerializeField] private string lockedThought = "Trancada. Do outro lado... alguém respira.";

    private bool open, busy;

    public string Prompt => locked ? "[E] Tentar abrir" : "[E] Abrir a porta";
    public bool CanInteract => !open && !busy;
    public bool IsOpen => open;

    public void Interact(bool secondary)
    {
        if (open || busy) return;
        if (locked)
        {
            ProceduralAmbience.Instance?.PlaySfx(ProceduralAmbience.Sfx.Knock, transform.position + Vector3.up * 1.4f, 0.8f, 0.7f);
            StoryManager.Instance?.Think(lockedThought, 3f);
            return;
        }
        StartCoroutine(Open());
    }

    public void Unlock() { locked = false; }

    /// <summary>Bate a porta com força e tranca de novo.</summary>
    public void Slam()
    {
        StopAllCoroutines();
        StartCoroutine(SlamRoutine());
    }

    IEnumerator SlamRoutine()
    {
        busy = true;
        Quaternion from = pivot.localRotation;
        for (float t = 0f; t < 0.25f; t += Time.deltaTime)
        {
            pivot.localRotation = Quaternion.Slerp(from, Quaternion.identity, t / 0.25f);
            yield return null;
        }
        pivot.localRotation = Quaternion.identity;
        ProceduralAmbience.Instance?.PlaySfx(ProceduralAmbience.Sfx.Knock, transform.position + Vector3.up * 1.4f, 1f, 0.5f);
        open = false;
        locked = true;
        busy = false;
    }

    /// <summary>Abre sem passar pelo jogador (ex.: o altar destranca a saída).</summary>
    public void ForceOpen()
    {
        locked = false;
        if (!open && !busy) StartCoroutine(Open());
    }

    IEnumerator Open()
    {
        busy = true;
        Vector3 center = transform.position + Vector3.up * 1.4f;
        ProceduralAmbience.Instance?.PlaySfx(ProceduralAmbience.Sfx.Creak, center, 1f, 0.8f);

        // abre para o lado oposto ao jogador
        var player = GameObject.FindGameObjectWithTag("Player");
        float side = 1f;
        if (player != null)
            side = Vector3.Dot(player.transform.position - transform.position, transform.forward) > 0f ? -1f : 1f;
        float target = openAngle * side;

        Quaternion from = pivot.localRotation;
        Quaternion to = Quaternion.Euler(0f, target, 0f);
        for (float t = 0f; t < openSeconds; t += Time.deltaTime)
        {
            // range: começa devagar, solta no fim
            float k = t / openSeconds;
            pivot.localRotation = Quaternion.Slerp(from, to, k * k * (3f - 2f * k));
            yield return null;
        }
        pivot.localRotation = to;
        open = true;
        busy = false;

        if (scare && JumpscareDirector.Instance != null && player != null)
        {
            yield return new WaitForSeconds(scareDelay);
            // a figura está logo depois do batente, do lado de lá
            Vector3 away = transform.forward * side; // side = lado oposto ao jogador
            Vector3 spot = JumpscareDirector.FreeSpot(transform.position, away, 1.4f);
            JumpscareDirector.Instance.Scare(spot, player.transform.position, 0.5f, scareSanity, 0.35f);
            StoryManager.Instance?.Think("NÃO. Não, não, não...", 2.5f);
        }
    }

    // ── Chamado pelo editor ──────────────────────────────────────────────
    public void Setup(Transform doorPivot, bool hasScare, bool startLocked)
    {
        pivot = doorPivot;
        scare = hasScare;
        locked = startLocked;
    }
}
