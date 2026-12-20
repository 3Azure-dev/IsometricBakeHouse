using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// One line in the shop list: icon, name, price + coin/diamond icon, status, Buy button.
// It sets up its own layout in code, so no Layout Element values are needed in the prefab.
public class ShopItemRow : MonoBehaviour
{
    [SerializeField] private Image iconImage;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text priceText;
    [SerializeField] private Image currencyIcon;
    [SerializeField] private TMP_Text priceText2;
    [SerializeField] private Image currencyIcon2;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Button buyButton;

    [Header("Size")]
    [Tooltip("1 = the old small size. 1.6 = bigger rows for the 1920x1080 canvas")]
    [SerializeField] private float scale = 1.6f;
    private Color normalPriceColor = Color.white;

    private void Awake()
    {
        if (priceText != null) normalPriceColor = priceText.color;

        BuildLayout();
    }

    private void BuildLayout()
    {
        float s = scale;

        // Row height
        LayoutElement rowSize = GetOrAdd<LayoutElement>(gameObject);
        rowSize.minHeight = 80f * s;
        rowSize.preferredHeight = 80f * s;

        // Left to right
        HorizontalLayoutGroup group = GetOrAdd<HorizontalLayoutGroup>(gameObject);
        group.spacing = 10f * s;
        group.padding = new RectOffset(
            Mathf.RoundToInt(10f * s), Mathf.RoundToInt(10f * s),
            Mathf.RoundToInt(5f * s), Mathf.RoundToInt(5f * s));
        group.childAlignment = TextAnchor.MiddleLeft;
        group.childControlWidth = true;
        group.childControlHeight = true;
        group.childForceExpandWidth = false;
        group.childForceExpandHeight = true;

        // Fixed widths, and the name takes all the space that is left
        SetWidth(iconImage, 50f * s, 0f);
        SetWidth(nameText, 0f, 1f);
        SetWidth(priceText, 50f * s, 0f);
        SetWidth(currencyIcon, 30f * s, 0f);
        SetWidth(priceText2, 50f * s, 0f);
        SetWidth(currencyIcon2, 30f * s, 0f);
        SetWidth(statusText, 150f * s, 0f);
        SetWidth(buyButton, 90f * s, 0f);

        FitText(nameText, 14f * s, 24f * s, TextAlignmentOptions.MidlineLeft);
        FitText(priceText, 14f * s, 24f * s, TextAlignmentOptions.MidlineRight);
        FitText(priceText2, 14f * s, 24f * s, TextAlignmentOptions.MidlineRight);
        FitText(statusText, 12f * s, 18f * s, TextAlignmentOptions.MidlineLeft);

        KeepShape(iconImage);
        KeepShape(currencyIcon);
        KeepShape(currencyIcon2);
    }

    private static void KeepShape(Image image)
    {
        if (image == null) return;
        image.preserveAspect = true;
    }
    public void SetSecondPrice(int price, Sprite currencySprite)
    {
        bool show = price > 0;
        if (priceText2 != null) { priceText2.gameObject.SetActive(show); priceText2.text = price.ToString(); }
        if (currencyIcon2 != null) { currencyIcon2.gameObject.SetActive(show); currencyIcon2.sprite = currencySprite; }
    }
    private static void SetWidth(Component part, float preferred, float flexible)
    {
        if (part == null) return;

        LayoutElement element = GetOrAdd<LayoutElement>(part.gameObject);
        element.preferredWidth = preferred;
        element.flexibleWidth = flexible;
        element.minWidth = 0f;
    }

    private static void FitText(TMP_Text text, float min, float max, TextAlignmentOptions align)
    {
        if (text == null) return;

        text.enableAutoSizing = true;
        text.fontSizeMin = min;
        text.fontSizeMax = max;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.alignment = align;   // vertical middle, so the text lines up with the icons
    }

    private static T GetOrAdd<T>(GameObject target) where T : Component
    {
        T found = target.GetComponent<T>();
        return found != null ? found : target.AddComponent<T>();
    }

    public void Setup(string title, Sprite icon, int price, Sprite currencySprite, Action onBuy)
    {
        if (nameText != null) nameText.text = title;
        if (priceText != null) priceText.text = price.ToString();

        if (iconImage != null)
        {
            iconImage.sprite = icon;
            iconImage.enabled = icon != null;
        }

        if (currencyIcon != null)
        {
            currencyIcon.sprite = currencySprite;
            currencyIcon.enabled = currencySprite != null;
        }

        if (buyButton != null)
        {
            buyButton.onClick.RemoveAllListeners();
            buyButton.onClick.AddListener(() => onBuy());
        }
    }

    // canBuy false = the button is greyed out
    // canBuy false = the button is greyed out. priceRed = the player cannot afford it
    public void SetState(string status, bool canBuy, bool priceRed)
    {
        if (statusText != null) statusText.text = status;
        if (buyButton != null) buyButton.interactable = canBuy;
        if (priceText != null) priceText.color = priceRed ? Color.red : normalPriceColor;
        if (priceText2 != null) priceText2.color = priceRed ? Color.red : normalPriceColor;
    }
}