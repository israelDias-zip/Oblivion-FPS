using System.Collections;
using UnityEngine;

/// <summary>
/// Oblivion - ScareZone
/// Área do labirinto que dispara um evento de terror uma única vez quando
/// o jogador entra ("ao entrar em salas específicas"):
///  - Blackout: as velas por perto se apagam, sussurros, e quando a luz
///    volta a figura está no corredor, na frente do jogador.
///  - BehindYou: um sussurro logo atrás. Se o jogador virar a tempo, a
///    figura está ali. Se não virar, só se ouve uma batida... e ela some.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class ScareZone : MonoBehaviour
{
    public enum Kind { Blackout, BehindYou }

    [SerializeField] private Kind kind = Kind.Blackout;
    [SerializeField] private float blackoutSeconds = 5f;
    [SerializeField] private float sanityLoss = 8f;
    [SerializeField] private float lookWindow = 4f;

    private bool fired;

    void Reset() { GetComponent<BoxCollider>().isTrigger = true; }

    void OnTriggerEnter(Collider other)
    {
        if (fired || !other.CompareTag("Player")) return;
        if (GameController.Instance != null && GameController.Instance.State != GameController.GameState.Playing) return;
        if (JumpscareDirector.Instance == null) return;
        fired = true;
        StartCoroutine(kind == Kind.Blackout ? BlackoutRoutine(other.transform) : BehindRoutine(other.transform));
    }

    IEnumerator BlackoutRoutine(Transform player)
    {
        var dir = JumpscareDirector.Instance;
        dir.Blackout(player.position, 14f, blackoutSeconds);
        StoryManager.Instance?.Think("As velas... quem apagou as velas?", 3f);
        yield return new WaitForSeconds(1.2f);
        ProceduralAmbience.Instance?.PlaySfx(ProceduralAmbience.Sfx.Whisper, player.position + player.right * 1.5f + Vector3.up * 1.6f, 1f, 0.9f);
        yield return new WaitForSeconds(blackoutSeconds - 1.2f);

        // a luz volta... e ela está no fim do corredor, na frente do jogador
        var cam = Camera.main;
        Vector3 fwd = cam != null ? cam.transform.forward : player.forward;
        Vector3 spot = JumpscareDirector.FreeSpot(player.position, fwd, 3.5f);
        dir.Scare(spot, player.position, 0.6f, sanityLoss, 0.4f);
    }

    IEnumerator BehindRoutine(Transform player)
    {
        var dir = JumpscareDirector.Instance;
        var cam = Camera.main;
        Vector3 back = cam != null ? -cam.transform.forward : -player.forward;
        Vector3 spot = JumpscareDirector.FreeSpot(player.position, back, 1.6f);

        ProceduralAmbience.Instance?.PlaySfx(ProceduralAmbience.Sfx.Whisper, spot + Vector3.up * 1.6f, 1f, 1.1f);
        StoryManager.Instance?.Think("Tem alguém atrás de mim.", 2.5f);
        dir.ShowFigure(spot, player.position);

        for (float t = 0f; t < lookWindow; t += Time.deltaTime)
        {
            if (cam != null)
            {
                Vector3 to = (spot + Vector3.up * 1.6f) - cam.transform.position;
                if (Vector3.Dot(cam.transform.forward, to.normalized) > 0.75f)
                {
                    dir.Scare(spot, player.position, 0.35f, sanityLoss, 0.4f);
                    yield break;
                }
            }
            yield return null;
        }

        // não olhou: ela vai embora... mas deixa um aviso
        dir.HideFigure();
        ProceduralAmbience.Instance?.PlaySfx(ProceduralAmbience.Sfx.Knock, spot + Vector3.up * 1.4f, 1f, 0.6f);
        SanitySystem.Instance?.DrainSanity(sanityLoss * 0.3f);
    }

    public void Setup(Kind k) { kind = k; }
}
