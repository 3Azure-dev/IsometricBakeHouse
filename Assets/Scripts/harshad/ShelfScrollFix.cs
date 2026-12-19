using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// SCRUM-826: fixes the shelf list. Faster wheel, no stretching, last row reachable.
[RequireComponent(typeof(ScrollRect))]
public class ShelfScrollFix : MonoBehaviour
{
    [Tooltip("Pixels per wheel notch. Raise it if scrolling still feels slow.")]
    [SerializeField] private float wheelSpeed = 90f;

    [Tooltip("Empty space under the last row so it is never hidden")]
    [SerializeField] private int bottomPadding = 40;

    private ScrollRect scroll;

    private void Awake()
    {
        scroll = GetComponent<ScrollRect>();
        Apply();
    }

    private void OnEnable()
    {
        if (scroll == null) scroll = GetComponent<ScrollRect>();

        Apply();
        StartCoroutine(ResetNextFrame());   // runs every time the shelf opens
    }

    private void Apply()
    {
        scroll.movementType = ScrollRect.MovementType.Clamped;   // no stretching
        scroll.scrollSensitivity = wheelSpeed;
        scroll.inertia = true;
        scroll.decelerationRate = 0.1f;

        RectTransform content = scroll.content;
        if (content == null) return;

        ContentSizeFitter fitter = content.GetComponent<ContentSizeFitter>();
        if (fitter == null) fitter = content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        VerticalLayoutGroup layout = content.GetComponent<VerticalLayoutGroup>();
        if (layout != null && layout.padding.bottom < bottomPadding)
            layout.padding.bottom = bottomPadding;
    }

    private IEnumerator ResetNextFrame()
    {
        yield return null;

        if (scroll.content != null)
            LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);

        Canvas.ForceUpdateCanvases();
        scroll.velocity = Vector2.zero;
        scroll.verticalNormalizedPosition = 1f;   // start at the top
    }
}