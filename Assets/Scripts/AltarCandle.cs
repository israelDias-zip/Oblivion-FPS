using UnityEngine;

/// <summary>
/// Oblivion - AltarCandle
/// Uma das cinco velas do altar da saída. Cada vela pertence a uma lembrança.
/// Só dá para acendê-la depois de encontrar a lembrança correspondente.
/// </summary>
public class AltarCandle : MonoBehaviour, IInteractable
{
    [SerializeField] private int stage;
    [SerializeField] private AltarPuzzle puzzle;
    [SerializeField] private GameObject flame;
    [SerializeField] private Light candleLight;

    public int Stage => stage;
    public bool Lit { get; private set; }

    public string Prompt
    {
        get
        {
            bool known = StoryManager.Instance != null && StoryManager.Instance.HasMemory(stage);
            return "[E] Acender a vela: " + (known ? StoryData.FragmentTitles[stage] : "???");
        }
    }

    public bool CanInteract => !Lit && puzzle != null && !puzzle.Solved;

    public void Interact(bool secondary)
    {
        if (CanInteract) puzzle.TryLight(this);
    }

    public void SetLit(bool lit)
    {
        Lit = lit;
        if (flame != null) flame.SetActive(lit);
        if (candleLight != null) candleLight.enabled = lit;
        var fl = candleLight != null ? candleLight.GetComponent<FlickerLight>() : null;
        if (fl != null) fl.enabled = lit;
    }

    void Start() { SetLit(false); }

    public void Setup(int stageIndex, AltarPuzzle owner, GameObject flameObj, Light l)
    {
        stage = stageIndex;
        puzzle = owner;
        flame = flameObj;
        candleLight = l;
    }
}
