using System.Collections;
using UnityEngine;

/// <summary>
/// Oblivion - AltarPuzzle
/// Puzzle da área-chave: a porta da saída está trancada. No altar há cinco
/// velas, uma para cada lembrança, em ordem embaralhada. É preciso acendê-las
/// na ordem dos estágios do luto (Negação, Raiva, Barganha, Depressão, Aceitação).
///  - A ordem aparece no painel de cada lembrança ENCARADA (I, II, III...).
///    Quem fugiu das lembranças precisa adivinhar: fugir tem preço.
///  - Vela de uma lembrança ainda não encontrada não acende.
///  - Ordem errada: todas apagam, susto curto e perda de sanidade.
///  - Perto do altar a sanidade cai mais rápido (pressão constante).
///  - Ao concluir: susto final e a porta se abre.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class AltarPuzzle : MonoBehaviour
{
    [SerializeField] private AltarCandle[] candles;
    [SerializeField] private SpookyDoor exitDoor;
    [SerializeField] private float wrongSanityLoss = 6f;
    [SerializeField] private float extraDrainPerSecond = 0.5f;

    public bool Solved { get; private set; }
    public event System.Action OnSolved;

    private int next;
    private bool playerInside, introduced;
    private Transform player;

    void Update()
    {
        if (Solved || !playerInside) return;
        if (GameController.Instance != null && GameController.Instance.State != GameController.GameState.Playing) return;
        SanitySystem.Instance?.DrainSanity(extraDrainPerSecond * Time.deltaTime);
    }

    void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player")) return;
        playerInside = true;
        player = other.transform;
        if (!introduced && !Solved)
        {
            introduced = true;
            var sm = StoryManager.Instance;
            if (sm == null) return;
            sm.Think("Cinco velas. Uma porta que não abre.", 3f);
            sm.Think("Tem algo escrito na pedra: \"Primeiro eu neguei. Depois odiei.", 3.5f);
            sm.Think("Depois implorei. Depois afundei. Só então...\"", 3.5f);
            if (sm.CollectedCount < StoryData.StageCount)
                sm.Think("Ainda faltam lembranças. Eu preciso encontrar todas.", 3f);
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player")) playerInside = false;
    }

    public void TryLight(AltarCandle candle)
    {
        if (Solved || candle.Lit) return;
        var sm = StoryManager.Instance;

        if (sm != null && !sm.HasMemory(candle.Stage))
        {
            sm.Think("Não lembro o que essa vela significa.", 2.5f);
            ProceduralAmbience.Instance?.PlaySfx(ProceduralAmbience.Sfx.Whisper, candle.transform.position + Vector3.up, 0.6f, 1.2f);
            return;
        }

        if (candle.Stage != next)
        {
            StartCoroutine(Fail(candle));
            return;
        }

        candle.SetLit(true);
        ProceduralAmbience.Instance?.PlaySfx(ProceduralAmbience.Sfx.Drip, candle.transform.position, 0.8f, 1.6f);
        next++;
        if (next >= StoryData.StageCount) StartCoroutine(Solve());
    }

    IEnumerator Fail(AltarCandle candle)
    {
        candle.SetLit(true);
        yield return new WaitForSeconds(0.25f);
        foreach (var c in candles) c.SetLit(false);
        next = 0;
        if (JumpscareDirector.Instance != null)
            JumpscareDirector.Instance.Punish(candle.transform.position + Vector3.up, wrongSanityLoss, 0.15f);
        else
            SanitySystem.Instance?.DrainSanity(wrongSanityLoss);
        StoryManager.Instance?.Think("Não... não foi assim que aconteceu.", 3f);
    }

    IEnumerator Solve()
    {
        Solved = true;
        StoryManager.Instance?.Think("Eu lembro de tudo agora.", 3f);
        yield return new WaitForSeconds(1.5f);

        // susto ao concluir o puzzle: ela está diante da porta... e se afasta
        if (JumpscareDirector.Instance != null && exitDoor != null && player != null)
        {
            Vector3 spot = exitDoor.transform.position - exitDoor.transform.forward * 0.8f;
            JumpscareDirector.Instance.Scare(spot, player.position, 0.7f, 8f, 0.2f);
            yield return new WaitForSeconds(1f);
        }

        if (exitDoor != null) exitDoor.ForceOpen();
        StoryManager.Instance?.Think("A porta... está aberta.", 3f);
        OnSolved?.Invoke();
    }

    public void Setup(AltarCandle[] c, SpookyDoor door)
    {
        candles = c;
        exitDoor = door;
    }
}
