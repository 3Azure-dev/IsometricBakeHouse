using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Run after CameraFollow2D so the indicators match the picture rendered this frame.
[DefaultExecutionOrder(100)]
public sealed class HuntEdgeIndicators : MonoBehaviour
{
    [SerializeField] private Sprite badgeBackground;
    [SerializeField] private Sprite zoneIcon;
    [SerializeField] private TMP_FontAsset countFont;

    private readonly Dictionary<IngredientCreature1, SpriteRenderer> _creatures = new();
    private readonly Plane[] _viewPlanes = new Plane[6];
    private MouldZone[] _zones;
    private Camera _huntCamera;
    private Transform _player;
    private float _startX;
    private float _furthestX;
    private RectTransform _hud;
    private CompassEdge[] _edges;

    private const float BadgeSpacing = 132f;

    private enum Side { Left, Right, Top, Bottom }

    private void Awake()
    {
        _hud = GetComponent<RectTransform>();
        _edges = new CompassEdge[]
        {
            new(_hud, Side.Left, zoneIcon, badgeBackground, countFont),
            new(_hud, Side.Right, zoneIcon, badgeBackground, countFont),
            new(_hud, Side.Top, zoneIcon, badgeBackground, countFont),
            new(_hud, Side.Bottom, zoneIcon, badgeBackground, countFont)
        };
        _zones = FindObjectsByType<MouldZone>();

        foreach (IngredientCreature1 creature in FindObjectsByType<IngredientCreature1>())
            TrackCreature(creature);

        // Mould spawns count towards the hunt. The temporary Dough decoys do not.
        MouldZone.CreatureSpawned += TrackCreature;
        IngredientCreature1.CreatureCaught += RemoveCreature;
        IngredientCreature1.CreatureEscaped += RemoveCreature;
    }

    private void OnDestroy()
    {
        MouldZone.CreatureSpawned -= TrackCreature;
        IngredientCreature1.CreatureCaught -= RemoveCreature;
        IngredientCreature1.CreatureEscaped -= RemoveCreature;
    }

    private void TrackCreature(IngredientCreature1 creature)
    {
        if (creature.gameObject.scene == gameObject.scene)
            _creatures[creature] = creature.GetComponentInChildren<SpriteRenderer>();
    }

    private void RemoveCreature(IngredientCreature1 creature) => _creatures.Remove(creature);

    private void LateUpdate()
    {
        if (_huntCamera == null || !_huntCamera.isActiveAndEnabled)
        {
            _huntCamera = Camera.main;
            if (_huntCamera != null && _huntCamera.TryGetComponent(out CameraFollow2D follow)
                && follow.Target != _player)
            {
                _player = follow.Target;
                if (_player != null)
                    _startX = _furthestX = _player.position.x;
            }
        }

        foreach (CompassEdge edge in _edges)
            edge.ResetCounts();

        Vector2 size = _hud.rect.size;
        CompassView view = new(size);
        if (_huntCamera != null && _huntCamera.gameObject.scene == gameObject.scene
            && _player != null && size.x > 0f && size.y > 0f)
        {
            Vector3 playerPosition = _player.position;
            view.SetPlayerPosition(playerPosition, _huntCamera.WorldToViewportPoint(playerPosition));
            GeometryUtility.CalculateFrustumPlanes(_huntCamera, _viewPlanes);
            CountCreatures(view);
            CountMissedZones(view);
        }

        LayoutBadges(view);
    }

    private void LayoutBadges(CompassView view)
    {
        CompassEdge left = _edges[(int)Side.Left];
        CompassEdge right = _edges[(int)Side.Right];
        left.Layout(view.Min.x, view.Min.y, view.Max.y);
        right.Layout(view.Max.x, view.Min.y, view.Max.y);

        // Leave room at a corner when a badge on the adjoining vertical edge has used it.
        float reserve = Mathf.Min(BadgeSpacing, (view.Max.x - view.Min.x) * 0.5f);
        _edges[(int)Side.Top].Layout(view.Max.y,
            view.Min.x + (left.HasBadgeNear(view.Max.y) ? reserve : 0f),
            view.Max.x - (right.HasBadgeNear(view.Max.y) ? reserve : 0f));
        _edges[(int)Side.Bottom].Layout(view.Min.y,
            view.Min.x + (left.HasBadgeNear(view.Min.y) ? reserve : 0f),
            view.Max.x - (right.HasBadgeNear(view.Min.y) ? reserve : 0f));
    }

    private void CountCreatures(CompassView view)
    {
        foreach (var entry in _creatures)
        {
            IngredientCreature1 creature = entry.Key;
            if (!creature || !creature.isActiveAndEnabled || creature.Data == null)
                continue;

            SpriteRenderer visual = entry.Value;
            Bounds bounds = visual != null && visual.sprite != null
                ? visual.bounds
                : new Bounds(creature.transform.position, Vector3.zero);
            if (GeometryUtility.TestPlanesAABB(_viewPlanes, bounds))
                continue;

            // Aim at the creature itself so animation or an oversized sprite can't skew the bearing.
            Vector3 center = creature.transform.position;
            CountTarget(view, center, _huntCamera.WorldToViewportPoint(center), creature.Data);
        }
    }

    private void CountMissedZones(CompassView view)
    {
        // Remember which zones the player has passed so a skipped zone can still
        // appear directly above or below the player at the same X position.
        _furthestX = Mathf.Max(_furthestX, view.PlayerPosition.x);
        foreach (MouldZone zone in _zones)
        {
            if (!zone || !zone.isActiveAndEnabled || zone.IsUsed || zone.gameObject.scene != gameObject.scene)
                continue;

            Vector3 center = zone.PlacementCenter;
            // A previously skipped zone ahead of the player's current position is still ahead.
            if (center.x < _startX || center.x >= _furthestX || center.x > view.PlayerPosition.x)
                continue;

            Vector3 viewport = _huntCamera.WorldToViewportPoint(center);
            if (viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f)
                continue;

            CountTarget(view, center, viewport, null);
        }
    }

    private void CountTarget(CompassView view, Vector3 center, Vector3 viewport, IngredientData ingredient)
    {
        Vector2 direction = Vector2.Scale((Vector2)viewport - view.PlayerViewport, view.Size);
        if (viewport.z <= 0f || direction.sqrMagnitude < 0.001f)
            return;

        Side side = FindCompassPosition(view.Origin, direction, view.Min, view.Max, out Vector2 position);
        _edges[(int)side].CountTarget(ingredient, position, direction.normalized,
            (center - view.PlayerPosition).sqrMagnitude);
    }

    private static Side FindCompassPosition(Vector2 origin, Vector2 direction, Vector2 min, Vector2 max,
        out Vector2 position)
    {
        // Intersect the player-to-target ray with the inset HUD rectangle.
        float tx = direction.x == 0f ? float.PositiveInfinity
            : ((direction.x < 0f ? min.x : max.x) - origin.x) / direction.x;
        float ty = direction.y == 0f ? float.PositiveInfinity
            : ((direction.y < 0f ? min.y : max.y) - origin.y) / direction.y;
        position = origin + direction * Mathf.Min(tx, ty);
        if (tx < ty)
            return direction.x < 0f ? Side.Left : Side.Right;
        return direction.y > 0f ? Side.Top : Side.Bottom;
    }

    private struct CompassView
    {
        public readonly Vector2 Size;
        public readonly Vector2 Min;
        public readonly Vector2 Max;
        public Vector3 PlayerPosition { get; private set; }
        public Vector2 PlayerViewport { get; private set; }
        public Vector2 Origin { get; private set; }

        public CompassView(Vector2 size)
        {
            Size = size;
            Vector2 halfSize = size * 0.5f;
            float sidePadding = Mathf.Min(72f, halfSize.x * 0.5f);
            Min = -halfSize + new Vector2(sidePadding, Mathf.Min(72f, halfSize.y * 0.5f));
            Max = halfSize - new Vector2(sidePadding, Mathf.Min(126f, halfSize.y * 0.5f));
            PlayerPosition = default;
            PlayerViewport = default;
            Origin = default;
        }

        public void SetPlayerPosition(Vector3 position, Vector2 viewport)
        {
            PlayerPosition = position;
            PlayerViewport = viewport;
            Vector2 hudPosition = Vector2.Scale(viewport - Vector2.one * 0.5f, Size);
            Origin = new Vector2(Mathf.Clamp(hudPosition.x, Min.x, Max.x), Mathf.Clamp(hudPosition.y, Min.y, Max.y));
        }
    }

    private sealed class CompassEdge
    {
        private readonly Transform _root;
        private readonly bool _isVertical;
        private readonly Sprite _background;
        private readonly TMP_FontAsset _font;
        private readonly Dictionary<IngredientData, Badge> _byIngredient = new();
        private readonly List<Badge> _badges = new();
        private readonly List<Badge> _visible = new();
        private readonly Badge _zones;
        private float _firstPosition;
        private float _lastPosition;

        public CompassEdge(Transform hud, Side side, Sprite zoneIcon, Sprite background, TMP_FontAsset font)
        {
            _isVertical = side == Side.Left || side == Side.Right;
            _background = background;
            _font = font;
            _root = new GameObject("Hunt compass " + side, typeof(RectTransform)).transform;
            _root.SetParent(hud, false);
            _zones = AddBadge("Missed mould zones", zoneIcon);
        }

        public void CountTarget(IngredientData ingredient, Vector2 position, Vector2 direction, float distanceSquared)
        {
            Badge badge = _zones;
            if (ingredient != null && !_byIngredient.TryGetValue(ingredient, out badge))
            {
                badge = AddBadge(ingredient.ingredientName, ingredient.icon);
                _byIngredient.Add(ingredient, badge);
            }
            badge.CountTarget(_isVertical ? position.y : position.x, direction, distanceSquared);
        }

        public void ResetCounts()
        {
            foreach (Badge badge in _badges)
                badge.Reset();
        }

        public bool HasBadgeNear(float position) => _visible.Count > 0
            && Mathf.Min(Mathf.Abs(position - _firstPosition), Mathf.Abs(position - _lastPosition)) < BadgeSpacing;

        public void Layout(float edgePosition, float min, float max)
        {
            _visible.Clear();
            foreach (Badge badge in _badges)
            {
                if (badge.HasTargets)
                    _visible.Add(badge);
                else
                    badge.Refresh(Vector2.zero);
            }

            _visible.Sort(Badge.ComparePosition);
            float spacing = Mathf.Min(BadgeSpacing, (max - min) / Mathf.Max(1, _visible.Count - 1));
            float earliest = min;
            for (int i = 0; i < _visible.Count; i++)
            {
                Badge badge = _visible[i];
                float latest = max - (_visible.Count - 1 - i) * spacing;
                float position = Mathf.Clamp(badge.DesiredPosition, earliest, latest);
                badge.Refresh(_isVertical ? new Vector2(edgePosition, position) : new Vector2(position, edgePosition));
                if (i == 0)
                    _firstPosition = position;
                _lastPosition = position;
                earliest = position + spacing;
            }
        }

        private Badge AddBadge(string label, Sprite icon)
        {
            Badge badge = new(_root, label, icon, _background, _font, _badges.Count);
            _badges.Add(badge);
            return badge;
        }
    }

    private sealed class Badge
    {
        private readonly RectTransform _rect;
        private readonly RectTransform _pointer;
        private readonly RectTransform _icon;
        private readonly TextMeshProUGUI _countText;
        private readonly int _creationOrder;
        private float _nearestDistanceSquared;
        private Vector2 _direction;
        private int _count;
        private int _displayedCount;

        public bool HasTargets => _count > 0;
        public float DesiredPosition { get; private set; }

        public Badge(Transform parent, string label, Sprite icon, Sprite background,
            TMP_FontAsset font, int creationOrder)
        {
            _creationOrder = creationOrder;
            Reset();
            _rect = new GameObject(label, typeof(RectTransform)).GetComponent<RectTransform>();
            _rect.SetParent(parent, false);
            _rect.sizeDelta = new Vector2(100f, 84f);

            _pointer = AddImage("Pointer", _rect, background, _rect.sizeDelta).rectTransform;
            _icon = AddImage("Icon", _rect, icon, new Vector2(52f, 52f)).rectTransform;

            _countText = new GameObject("Count", typeof(RectTransform), typeof(TextMeshProUGUI))
                .GetComponent<TextMeshProUGUI>();
            _countText.rectTransform.SetParent(_rect, false);
            _countText.rectTransform.sizeDelta = new Vector2(70f, 25f);
            _countText.font = font;
            _countText.fontSize = 24f;
            _countText.fontStyle = FontStyles.Bold;
            _countText.alignment = TextAlignmentOptions.Center;
            _countText.color = new Color32(255, 240, 204, 255);
            _countText.raycastTarget = false;
            _rect.gameObject.SetActive(false);
        }

        public static int ComparePosition(Badge a, Badge b)
        {
            int order = a.DesiredPosition.CompareTo(b.DesiredPosition);
            return order == 0 ? a._creationOrder.CompareTo(b._creationOrder) : order;
        }

        public void Reset()
        {
            _count = 0;
            _nearestDistanceSquared = float.PositiveInfinity;
        }

        public void CountTarget(float position, Vector2 direction, float distanceSquared)
        {
            _count++;
            if (distanceSquared >= _nearestDistanceSquared)
                return;

            _nearestDistanceSquared = distanceSquared;
            DesiredPosition = position;
            _direction = direction;
        }

        public void Refresh(Vector2 position)
        {
            if (_displayedCount != _count)
            {
                _displayedCount = _count;
                _rect.gameObject.SetActive(HasTargets);
                if (HasTargets)
                    _countText.text = _count.ToString();
            }

            if (!HasTargets)
                return;

            _pointer.localRotation = Quaternion.Euler(0f, 0f, Vector2.SignedAngle(Vector2.left, _direction));
            Vector2 inset = -_direction * 6f;
            _icon.anchoredPosition = inset + Vector2.up * 11f;
            _countText.rectTransform.anchoredPosition = inset + Vector2.down * 24f;

            if (_rect.anchoredPosition != position)
                _rect.anchoredPosition = position;
        }

        private static Image AddImage(string name, RectTransform parent, Sprite sprite, Vector2 size)
        {
            Image image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(parent, false);
            image.rectTransform.sizeDelta = size;
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }
    }
}
