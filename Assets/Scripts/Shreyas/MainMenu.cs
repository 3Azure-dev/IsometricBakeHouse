using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
using UnityEngine.UI;

public class MainMenu : MonoBehaviour
{
    public GameObject mainMenuUI;
    public GameObject howToPlayBackdrop;
    public GameObject howToPlayPanel;

    [Header("Play / Continue / New Game")]
    public GameObject continueButton;        // the main Play button object
    public TMP_Text playButtonLabel;         // the text on that button ("Play" / "Continue")
    public GameObject newGameButton;         // the New Game button (only with a save)
    public GameObject newGameConfirmPanel;   // the "are you sure" popup (starts inactive)
    private static bool hasPlayedThisSession;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSessionFlag()
    {
        hasPlayedThisSession = false;   // keeps the Editor correct even without a domain reload
    }

    private void Start()
    {
        RefreshButtons();
        if (newGameConfirmPanel != null) newGameConfirmPanel.SetActive(false);
    }

    private void OnEnable()
    {
        RefreshButtons();
    }

    // First time: "Play" only. With a save: "Continue" + "New Game".
    // "Play" every time the game starts. "Continue" only after coming back from the game.
    // New Game shows whenever a save exists.
    private void RefreshButtons()
    {
        if (continueButton != null)
            continueButton.SetActive(true);

        if (playButtonLabel != null)
            playButtonLabel.text = hasPlayedThisSession ? "Continue" : "Play";

        if (newGameButton != null)
            newGameButton.SetActive(SaveSystem.HasSave);
    }

    public void PlayGame()
    {
        // Came back from a hunt: let the player choose
        if (hasPlayedThisSession && ContinueTarget.IsHunt)
        {
            ShowContinueChoice();
            return;
        }

        GoToBakeryFromContinue();
    }

    private void GoToBakeryFromContinue()
    {
        // Continue (back from the game): keep the bag exactly as it is
        if (hasPlayedThisSession)
            IngredientShelf.SkipNextDeposit();

        EnterBakery();
    }

    private void ContinueHunt()
    {
        hasPlayedThisSession = true;
        SceneManager.LoadScene(ContinueTarget.LastScene);
    }

    // ---------- SCRUM-814: the "hunt or bakery?" popup, built in code ----------

    private GameObject choicePopup;

    private void ShowContinueChoice()
    {
        if (choicePopup != null)
        {
            choicePopup.SetActive(true);
            return;
        }

        choicePopup = new GameObject("ContinueChoiceCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

        Canvas canvas = choicePopup.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = choicePopup.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // Dark background that also blocks clicks on the menu behind it
        GameObject dim = new GameObject("Dim", typeof(RectTransform), typeof(Image));
        dim.transform.SetParent(choicePopup.transform, false);
        Stretch(dim.GetComponent<RectTransform>());
        dim.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.7f);

        GameObject box = new GameObject("Box", typeof(RectTransform), typeof(Image));
        box.transform.SetParent(choicePopup.transform, false);
        RectTransform boxRect = box.GetComponent<RectTransform>();
        boxRect.sizeDelta = new Vector2(760f, 480f);
        box.GetComponent<Image>().color = new Color(0.18f, 0.12f, 0.08f, 1f);

        string hunt = ContinueTarget.LastScene.Replace("IngredientWorld_", "");
        MakeLabel(box.transform, "Where do you want to go?", new Vector2(0f, 170f), 44f);
        MakeLabel(box.transform, "You left the " + hunt + " hunt.", new Vector2(0f, 110f), 30f);

        MakeButton(box.transform, "Continue Hunt", new Vector2(0f, 20f), ContinueHunt);
        MakeButton(box.transform, "Go to Bakery", new Vector2(0f, -85f), GoToBakeryFromContinue);
        MakeButton(box.transform, "Back", new Vector2(0f, -190f), () => choicePopup.SetActive(false));
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private static void MakeLabel(Transform parent, string text, Vector2 pos, float size)
    {
        GameObject go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(700f, 60f);
        rt.anchoredPosition = pos;

        TMP_Text t = go.GetComponent<TMP_Text>();
        t.text = text;
        t.fontSize = size;
        t.alignment = TextAlignmentOptions.Center;
        t.color = Color.white;
        t.raycastTarget = false;
    }

    private static void MakeButton(Transform parent, string label, Vector2 pos, UnityEngine.Events.UnityAction onClick)
    {
        GameObject go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(420f, 80f);
        rt.anchoredPosition = pos;

        go.GetComponent<Image>().color = new Color(0.95f, 0.72f, 0.25f, 1f);
        go.GetComponent<Button>().onClick.AddListener(onClick);

        GameObject textGO = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        textGO.transform.SetParent(go.transform, false);
        Stretch(textGO.GetComponent<RectTransform>());

        TMP_Text t = textGO.GetComponent<TMP_Text>();
        t.text = label;
        t.fontSize = 38f;
        t.alignment = TextAlignmentOptions.Center;
        t.color = new Color(0.2f, 0.1f, 0.05f, 1f);
        t.raycastTarget = false;
    }

    private void EnterBakery()
    {
        hasPlayedThisSession = true;
        SceneManager.LoadScene("Bakery");
    }

    // New Game button: ask first (it only shows when a save exists)
    public void OnNewGamePressed()
    {
        if (SaveSystem.HasSave && newGameConfirmPanel != null)
            newGameConfirmPanel.SetActive(true);
        else
            StartNewGame();
    }

    // "Yes" on the popup
    public void StartNewGame()
    {
        if (newGameConfirmPanel != null) newGameConfirmPanel.SetActive(false);

        if (SaveSystem.Instance != null)
            SaveSystem.Instance.NewGame();
        ContinueTarget.LastScene = "Bakery";
        EnterBakery();
    }

    // "No" on the popup
    public void CancelNewGame()
    {
        if (newGameConfirmPanel != null) newGameConfirmPanel.SetActive(false);
    }

    public void OpenHowToPlay()
    {
        mainMenuUI.SetActive(false);
        howToPlayBackdrop.SetActive(true);
        howToPlayPanel.SetActive(true);
    }

    public void CloseHowToPlay()
    {
        mainMenuUI.SetActive(true);
        howToPlayBackdrop.SetActive(false);
        howToPlayPanel.SetActive(false);
    }

    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}