using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Oblivion - GameMenus
/// Menus que um build final precisa ter, montados em tempo de execução
/// (não exige mexer na cena):
///  - Menu inicial / game over / vitória: botões CRÉDITOS e SAIR, linha de
///    controles e o nome do estúdio no rodapé.
///  - Esc durante o jogo: pausa (CONTINUAR, REINICIAR, CRÉDITOS, SAIR).
///  - Créditos: equipe, ferramentas, ativos e uso de IA (exigência do edital).
/// Ele aproveita o botão INICIAR da cena como modelo visual.
/// </summary>
public class GameMenus : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (FindObjectOfType<GameMenus>() != null) return;
        if (FindObjectOfType<GameController>() == null) return;
        new GameObject("GameMenus").AddComponent<GameMenus>();
    }

    private Transform canvas;
    private Button template;
    private Font font;
    private GameObject pausePanel, creditsPanel;

    void Start()
    {
        var cv = GameObject.Find("GameCanvas");
        if (cv == null) { enabled = false; return; }
        canvas = cv.transform;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        var menu = canvas.Find("MainMenuPanel");
        var start = menu != null ? menu.Find("StartButton") : null;
        template = start != null ? start.GetComponent<Button>() : null;

        if (menu != null)
        {
            AddButton(menu, "CRÉDITOS", new Vector2(0f, -160f), ShowCredits);
            AddButton(menu, "SAIR", new Vector2(0f, -250f), Quit);
            Label(menu, StoryData.ControlsLine, 22, new Vector2(0.5f, 0f), new Vector2(0f, 95f), new Vector2(1800f, 34f), new Color(0.75f, 0.75f, 0.75f, 0.85f));
            Label(menu, StoryData.StudioFooter, 20, new Vector2(0.5f, 0f), new Vector2(0f, 45f), new Vector2(1200f, 30f), new Color(0.55f, 0.55f, 0.6f, 0.8f));
        }

        var win = canvas.Find("WinPanel");
        if (win != null)
        {
            AddButton(win, "CRÉDITOS", new Vector2(0f, -140f), ShowCredits);
            AddButton(win, "SAIR", new Vector2(0f, -230f), Quit);
        }

        BuildPause();
        BuildCredits();
    }

    void Update()
    {
        if (!Input.GetKeyDown(KeyCode.Escape)) return;
        var gc = GameController.Instance;
        if (gc == null) return;

        if (creditsPanel.activeSelf) { HideCredits(); return; }
        if (gc.State == GameController.GameState.Playing)
        {
            if (gc.Pause()) pausePanel.SetActive(true);
        }
        else if (gc.State == GameController.GameState.Paused)
        {
            Resume();
        }
    }

    // ── Ações ────────────────────────────────────────────────────────────
    void Resume()
    {
        pausePanel.SetActive(false);
        GameController.Instance?.Resume();
    }

    void Restart() { GameController.Instance?.RestartGame(); }
    void Quit() { GameController.Instance?.QuitGame(); }

    void ShowCredits()
    {
        creditsPanel.transform.SetAsLastSibling();
        creditsPanel.SetActive(true);
    }

    void HideCredits() { creditsPanel.SetActive(false); }

    // ── Construção ───────────────────────────────────────────────────────
    void BuildPause()
    {
        pausePanel = Panel("PausePanel", new Color(0f, 0f, 0f, 0.82f));
        var p = pausePanel.transform;
        Label(p, "PAUSADO", 72, new Vector2(0.5f, 0.5f), new Vector2(0f, 220f), new Vector2(1000f, 110f), new Color(0.85f, 0.85f, 0.9f));
        AddButton(p, "CONTINUAR", new Vector2(0f, 80f), Resume);
        AddButton(p, "REINICIAR", new Vector2(0f, -10f), Restart);
        AddButton(p, "CRÉDITOS", new Vector2(0f, -100f), ShowCredits);
        AddButton(p, "SAIR DO JOGO", new Vector2(0f, -190f), Quit);
        Label(p, StoryData.ControlsLine, 22, new Vector2(0.5f, 0f), new Vector2(0f, 95f), new Vector2(1800f, 34f), new Color(0.75f, 0.75f, 0.75f, 0.85f));
        pausePanel.SetActive(false);
    }

    void BuildCredits()
    {
        creditsPanel = Panel("CreditsPanel", new Color(0.01f, 0.01f, 0.015f, 0.97f));
        var p = creditsPanel.transform;
        var t = Label(p, StoryData.CreditsText, 26, new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(1600f, 820f), new Color(0.82f, 0.82f, 0.86f));
        t.supportRichText = true;
        t.lineSpacing = 1.1f;
        AddButton(p, "VOLTAR", new Vector2(0f, -440f), HideCredits);
        creditsPanel.SetActive(false);
    }

    GameObject Panel(string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = canvas.gameObject.layer;
        go.transform.SetParent(canvas, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        var img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = true; // bloqueia cliques no que está atrás
        return go;
    }

    Text Label(Transform parent, string text, int size, Vector2 anchor, Vector2 pos, Vector2 box, Color color)
    {
        var go = new GameObject("Label", typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = box;
        var t = go.AddComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = color;
        t.text = text;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    void AddButton(Transform parent, string label, Vector2 pos, UnityEngine.Events.UnityAction onClick)
    {
        Button btn;
        if (template != null)
        {
            btn = Instantiate(template, parent, false);
            btn.onClick = new Button.ButtonClickedEvent(); // descarta o "Iniciar" copiado
        }
        else
        {
            var go = new GameObject("Button", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            ((RectTransform)go.transform).sizeDelta = new Vector2(300f, 70f);
            var img = go.AddComponent<Image>();
            img.color = new Color(0.85f, 0.85f, 0.85f);
            btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            var txt = Label(go.transform, label, 30, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300f, 70f), Color.black);
            txt.name = "Text";
        }
        btn.name = "Button_" + label;
        var rt = (RectTransform)btn.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        var text = btn.GetComponentInChildren<Text>();
        if (text != null) text.text = label;
        btn.onClick.AddListener(onClick);
    }
}
