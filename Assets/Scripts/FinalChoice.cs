using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Oblivion - FinalChoice
/// A decisão no limiar da porta da saída, depois que o altar a abre.
/// "O verdadeiro final só acontece quando o personagem aceita a perda
///  e aceita que precisa seguir."
///  [E] Seguir em frente: atravessa a luz. O final depende das lembranças
///      encaradas (Aceitação ou Fuga). Entrar na luz andando conta igual.
///  [Q] Olhar para trás: a porta bate, tudo escurece -> Esquecimento.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class FinalChoice : MonoBehaviour, IInteractable
{
    [SerializeField] private SpookyDoor exitDoor;
    [SerializeField] private MazeExit exit;
    [SerializeField] private float fadeSeconds = 2.5f;

    private bool decided, warned;

    /// <summary>true enquanto o jogador está "olhando para trás" (bloqueia a saída).</summary>
    public static bool LookingBack { get; private set; }

    void Awake() { LookingBack = false; }

    public string Prompt => StoryData.PromptThreshold;
    public bool CanInteract => !decided && exitDoor != null && exitDoor.IsOpen;

    void OnTriggerEnter(Collider other)
    {
        if (warned || !other.CompareTag("Player") || !CanInteract) return;
        warned = true;
        foreach (var line in StoryData.ThresholdThoughts) StoryManager.Instance?.Think(line, 3f);
    }

    public void Interact(bool secondary)
    {
        if (!CanInteract) return;
        decided = true;
        if (!secondary)
        {
            StoryManager.Instance?.Think("Eu sigo em frente.", 2f);
            if (exit != null) exit.Leave();
            else StoryManager.Instance?.FinishGame(false);
        }
        else
        {
            StartCoroutine(LookBack());
        }
    }

    IEnumerator LookBack()
    {
        LookingBack = true;
        StoryManager.Instance?.Think("Só mais uma vez... só para ver a mesa.", 2.5f);
        yield return new WaitForSeconds(1.2f);
        if (exitDoor != null) exitDoor.Slam();
        if (JumpscareDirector.Instance != null)
            JumpscareDirector.Instance.Blackout(transform.position, 30f, 99f);

        var black = MakeBlackOverlay();
        for (float t = 0f; t < fadeSeconds; t += Time.deltaTime)
        {
            if (black != null) black.color = new Color(0f, 0f, 0f, t / fadeSeconds);
            yield return null;
        }
        StoryManager.Instance?.FinishGame(true);
        if (black != null) Destroy(black.gameObject, 0.5f);
    }

    static Image MakeBlackOverlay()
    {
        var cv = GameObject.Find("GameCanvas");
        if (cv == null) return null;
        var go = new GameObject("ForgetFade", typeof(RectTransform));
        go.layer = cv.layer;
        go.transform.SetParent(cv.transform, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        var menu = cv.transform.Find("MainMenuPanel");
        if (menu != null) rt.SetSiblingIndex(menu.GetSiblingIndex());
        var img = go.AddComponent<Image>();
        img.color = Color.clear;
        img.raycastTarget = false;
        return img;
    }

    public void Setup(SpookyDoor door, MazeExit mazeExit)
    {
        exitDoor = door;
        exit = mazeExit;
    }
}
