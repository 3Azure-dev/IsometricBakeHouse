using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// SCRUM-763: a vertical stack of ingredient icons and counts at the bottom right of the Bakery.
// It shows what is in the player's BAG (Inventory1). Ingredients at zero are hidden.
// Built in code and created automatically when the Bakery loads.
public class IngredientHudUI : MonoBehaviour
{
    private const string BakerySceneName = "Bakery";
    private const float RowWidth = 150f;
    private const float RowHeight = 52f;
    private const float IconSize = 44f;
    private const float Spacing = 6f;
    private const float Margin = 40f;
    private const bool HideZeroCounts = true;

    private class RowRefs
    {
        public GameObject root;
        public Image icon;
        public TMP_Text count;
    }

    private readonly Dictionary<IngredientData, RowRefs> rows = new Dictionary<IngredientData, RowRefs>();
    private RectTransform list;
    private Canvas hudCanvas;
    private Inventory1 subscribed;

    // ---------- auto-create in the Bakery ----------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != BakerySceneName) return;
        if (FindFirstObjectByType<IngredientHudUI>() != null) return;

        new GameObject("IngredientHud", typeof(IngredientHudUI));
    }

    // ---------- build ----------

    private void Awake()
    {
        GameObject canvasGO = new GameObject("IngredientHudCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvasGO.transform.SetParent(transform, false);

        hudCanvas = canvasGO.GetComponent<Canvas>();
        hudCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        hudCanvas.sortingOrder = 5;

        CanvasScaler scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // The list grows upward from the bottom-right corner
        GameObject listGO = new GameObject("List",
            typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        listGO.transform.SetParent(canvasGO.transform, false);

        list = listGO.GetComponent<RectTransform>();
        list.anchorMin = new Vector2(1f, 0f);
        list.anchorMax = new Vector2(1f, 0f);
        list.pivot = new Vector2(1f, 0f);
        list.anchoredPosition = new Vector2(-Margin, Margin);

        VerticalLayoutGroup layout = listGO.GetComponent<VerticalLayoutGroup>();
        layout.spacing = Spacing;
        layout.childAlignment = TextAnchor.LowerRight;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = listGO.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
    }

    private void Start()
    {
        // One row for every ingredient the shelf knows, in the shelf's order
        IngredientShelf shelf = FindFirstObjectByType<IngredientShelf>();

        if (shelf != null && shelf.KnownIngredients != null)
        {
            foreach (IngredientData data in shelf.KnownIngredients)
                EnsureRow(data);
        }

        Refresh();
    }

    private RowRefs EnsureRow(IngredientData data)
    {
        if (data == null) return null;
        if (rows.TryGetValue(data, out RowRefs existing)) return existing;

        GameObject rowGO = new GameObject(data.ingredientName,
            typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        rowGO.transform.SetParent(list, false);

        Image bg = rowGO.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.45f);
        bg.raycastTarget = false;

        LayoutElement rowElement = rowGO.GetComponent<LayoutElement>();
        rowElement.preferredWidth = RowWidth;
        rowElement.preferredHeight = RowHeight;

        HorizontalLayoutGroup h = rowGO.GetComponent<HorizontalLayoutGroup>();
        h.padding = new RectOffset(8, 12, 4, 4);
        h.spacing = 8f;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = true;
        h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = false;

        // Icon
        GameObject iconGO = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        iconGO.transform.SetParent(rowGO.transform, false);

        LayoutElement iconElement = iconGO.GetComponent<LayoutElement>();
        iconElement.preferredWidth = IconSize;
        iconElement.preferredHeight = IconSize;

        Image icon = iconGO.GetComponent<Image>();
        icon.sprite = data.icon;
        icon.enabled = data.icon != null;
        icon.preserveAspect = true;
        icon.raycastTarget = false;

        // Count
        GameObject countGO = new GameObject("Count", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
        countGO.transform.SetParent(rowGO.transform, false);
        countGO.GetComponent<LayoutElement>().flexibleWidth = 1f;

        TMP_Text count = countGO.GetComponent<TMP_Text>();
        count.alignment = TextAlignmentOptions.MidlineRight;
        count.fontSize = 30f;
        count.fontStyle = FontStyles.Bold;
        count.color = Color.white;
        count.raycastTarget = false;

        RowRefs refs = new RowRefs { root = rowGO, icon = icon, count = count };
        rows[data] = refs;
        return refs;
    }

    // ---------- listen to the bag ----------

    private void Update()
    {
        // Inventory1 may wake up after this UI, so keep trying until it exists
        if (subscribed == null && Inventory1.Instance != null)
        {
            subscribed = Inventory1.Instance;
            subscribed.OnChanged += OnBagChanged;
            Refresh();
        }

        // Hide while a full-screen menu (World Map) is open, like the food tray (SCRUM-762)
        if (hudCanvas != null)
            hudCanvas.enabled = !BlocksPlayerWhileOpen.IsBlocked;
    }

    private void OnDestroy()
    {
        if (subscribed != null)
            subscribed.OnChanged -= OnBagChanged;
    }

    private void OnBagChanged(IngredientData ingredient, int newCount)
    {
        Refresh();
    }

    private void Refresh()
    {
        if (subscribed == null)
        {
            foreach (RowRefs row in rows.Values)
                row.root.SetActive(!HideZeroCounts);
            return;
        }

        // Make sure an ingredient that is not in the shelf's list still gets a row
        foreach (KeyValuePair<IngredientData, int> pair in subscribed.GetAllCounts())
            EnsureRow(pair.Key);

        foreach (KeyValuePair<IngredientData, RowRefs> pair in rows)
        {
            int amount = subscribed.GetCount(pair.Key);
            pair.Value.count.text = amount.ToString();
            pair.Value.root.SetActive(!HideZeroCounts || amount > 0);
        }
    }
}