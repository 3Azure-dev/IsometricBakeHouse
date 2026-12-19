using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using TMPro;
using UnityEngine.Rendering;

// SCRUM-393 / 818: move a furniture ghost around, click to place the blueprint.
// B = start placing, B again = next owned blueprint, R = rotate, Left click = place, Right click = cancel.
// Tables go on the floor. Decorations can also go on top of things, and paintings on walls.
public class BuildPlacer : MonoBehaviour
{
    [Header("Every buildable item (Tables, Decorations)")]
    [SerializeField] private FurnitureData[] catalogue;

    [Header("Floor and blocking")]
    [SerializeField] private LayerMask floorLayer;
    [Tooltip("Things a blueprint can't overlap: walls, tables, counter. NOT the floor.")]
    [SerializeField] private LayerMask blockingLayers;
    [SerializeField, Min(0.1f)] private float gridSize = 1f;
    [Tooltip("How far the visible wall sits behind its collider. Paintings sit this far back, and furniture can overlap walls by this much.")]
    [SerializeField, Min(0f)] private float wallInset = 1f;

    [Header("Ghost look")]
    [SerializeField] private Material ghostOk;
    [SerializeField] private Material ghostBlocked;
    [Tooltip("Look of a placed blueprint that is waiting for materials.")]
    [SerializeField] private Material ghostPlaced;

    [Header("Hint (optional)")]
    [Tooltip("A TMP text for the key hint. Leave empty to use a simple on-screen hint.")]
    [SerializeField] private TMP_Text hintLabel;

    private Camera cam;
    private FurnitureData item;
    private GameObject ghost;
    private DecorVariants ghostDecor;
    private int floorVariant;
    private Renderer[] ghostRenderers;
    private Material currentGhostMat;
    private Bounds ghostBounds;
    private bool canPlace;
    private float yaw;
    private string hint;
    private GameObject placementGridObject;
    private Mesh placementGridMesh;
    private Material placementGridMaterial;

    // State: Placing while a ghost exists, Idle otherwise
    public bool IsPlacing => ghost != null;
    public FurnitureData[] Catalogue => catalogue;

    private void Awake()
    {
        cam = Camera.main;
    }

    private void Update()
    {
        var keyboard = Keyboard.current;

        if (!IsPlacing)
        {
            SetHint(HasAnyBlueprint() ? "<b>B</b>  Place furniture" : null);

            if (keyboard != null && keyboard.bKey.wasPressedThisFrame)
                StartPlacingNext(null);

            return;
        }

        SetHint($"Placing <b>{item.furnitureName}</b>    <b>B</b> Next   <b>R</b> Rotate   <b>LMB</b> Place   <b>RMB</b> Cancel");

        var mouse = Mouse.current;
        if (mouse == null || cam == null)
        {
            canPlace = false;
            return;
        }

        if (keyboard != null && keyboard.bKey.wasPressedThisFrame)
        {
            StartPlacingNext(item);
            return;
        }

        if (keyboard != null && keyboard.rKey.wasPressedThisFrame)
            yaw = (yaw + 90f) % 360f;

        MoveGhost(mouse.position.ReadValue());

        if (mouse.leftButton.wasPressedThisFrame && canPlace)
            Place();
        else if (mouse.rightButton.wasPressedThisFrame)
            Cancel();
    }

    private bool HasAnyBlueprint()
    {
        if (BakeryProgress.Instance == null) return false;

        foreach (FurnitureData data in catalogue)
            if (data != null && BakeryProgress.Instance.HasBlueprint(data.itemId)) return true;

        return false;
    }

    // B: place the next blueprint the player owns, after the current one (loops round)
    private void StartPlacingNext(FurnitureData current)
    {
        if (BakeryProgress.Instance == null) return;

        int start = System.Array.IndexOf(catalogue, current);
        for (int step = 1; step <= catalogue.Length; step++)
        {
            FurnitureData data = catalogue[(start + step + catalogue.Length) % catalogue.Length];
            if (data != null && data.prefab != null && BakeryProgress.Instance.HasBlueprint(data.itemId))
            {
                if (data != current) StartPlacing(data);
                return;
            }
        }

        Debug.Log("BuildPlacer: no blueprints. Collect one from a delivery box first.");
    }

    public void StartPlacing(FurnitureData data)
    {
        if (data == null || data.prefab == null)
        {
            Debug.LogWarning("BuildPlacer: item has no prefab");
            return;
        }

        Vector3 keepPosition = ghost != null ? ghost.transform.position : Vector3.zero;

        Cancel();
        item = data;
        currentGhostMat = null;

        ghost = Instantiate(data.prefab, keepPosition, Quaternion.Euler(0f, yaw, 0f));
        ghost.name = "Ghost_" + data.furnitureName;

        ghostDecor = ghost.GetComponent<DecorVariants>();
        if (ghostDecor != null) floorVariant = ghostDecor.PickFloorVariant();

        // The ghost is only a picture: no collisions, no scripts running
        foreach (Collider c in ghost.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (Behaviour b in ghost.GetComponentsInChildren<Behaviour>(true)) b.enabled = false;

        ghostRenderers = ghost.GetComponentsInChildren<Renderer>(true);
        ShowPlacementGrid();
    }

    private void MoveGhost(Vector2 cursorPosition)
    {
        Ray ray = cam.ScreenPointToRay(cursorPosition);

        bool usesSurfaces = ghostDecor != null && (ghostDecor.AllowOnTop || ghostDecor.CanHangOnWalls);
        LayerMask mask = usesSurfaces ? (floorLayer | blockingLayers) : floorLayer;

        if (!FindSurface(ray, mask, out RaycastHit hit))
        {
            canPlace = false;
            SetGhostMaterial(ghostBlocked);
            return;
        }

        bool onFloor = (floorLayer.value & (1 << hit.collider.gameObject.layer)) != 0;
        bool isWall = Mathf.Abs(hit.normal.y) < 0.3f;
        bool isTop = hit.normal.y > 0.7f;
        bool surfaceOk;
        Collider wallHit = null;

        if (isWall && ghostDecor != null && ghostDecor.CanHangOnWalls)
        {
            // Painting: flat on the wall, facing out
            ghostDecor.Show(ghostDecor.WallVariant);
            Vector3 outward = new Vector3(hit.normal.x, 0f, hit.normal.z).normalized;
            ghost.transform.SetPositionAndRotation(hit.point - outward * wallInset, Quaternion.LookRotation(outward));
            wallHit = hit.collider;
            surfaceOk = true;
        }
        else
        {
            if (ghostDecor != null) ghostDecor.Show(floorVariant);

            Vector3 p = hit.point;
            if (onFloor)
            {
                p.x = Mathf.Round(p.x / gridSize) * gridSize;
                p.z = Mathf.Round(p.z / gridSize) * gridSize;
            }
            ghost.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f));

            bool topAllowed = ghostDecor != null && ghostDecor.AllowOnTop;
            surfaceOk = isTop && (onFloor || topAllowed);
        }

        canPlace = surfaceOk && !IsBlocked(wallHit);
        SetGhostMaterial(canPlace ? ghostOk : ghostBlocked);
    }

    // Closest solid surface under the cursor, skipping moving things (player, customers)
    private bool FindSurface(Ray ray, LayerMask mask, out RaycastHit result)
    {
        RaycastHit[] hits = Physics.RaycastAll(ray, 200f, mask, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit h in hits)
        {
            if (h.collider.attachedRigidbody != null) continue;
            if (h.collider.transform.IsChildOf(ghost.transform)) continue;
            result = h;
            return true;
        }

        result = default;
        return false;
    }

    // Does the ghost overlap anything solid? The wall a painting hangs on doesn't count.
    private bool IsBlocked(Collider hangingOn)
    {
        bool found = false;
        foreach (Renderer r in ghostRenderers)
        {
            if (!r.gameObject.activeInHierarchy || r is ParticleSystemRenderer) continue;
            if (!found) { ghostBounds = r.bounds; found = true; }
            else ghostBounds.Encapsulate(r.bounds);
        }
        if (!found) return false;

        // Shrink a little, and by the wall inset on the sides, so items can stand right against the visible wall
        Vector3 half = ghostBounds.extents * 0.9f;
        half.x = Mathf.Max(0.01f, half.x - wallInset);
        half.z = Mathf.Max(0.01f, half.z - wallInset);

        Collider[] hits = Physics.OverlapBox(ghostBounds.center, half, Quaternion.identity,
            blockingLayers, QueryTriggerInteraction.Ignore);

        foreach (Collider c in hits)
        {
            if (c == hangingOn) continue;
            if (c.transform.IsChildOf(ghost.transform)) continue;
            return true;
        }
        return false;
    }

    private void SetGhostMaterial(Material mat)
    {
        if (mat == null || mat == currentGhostMat) return;
        currentGhostMat = mat;

        foreach (Renderer r in ghostRenderers)
        {
            Material[] mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = mat;
            r.sharedMaterials = mats;
        }
    }

    // Show the same world-space grid as placement snapping while a furniture ghost is active.
    // Each segment is clipped against an active floor collider, so locked plots stay clear.
    private void ShowPlacementGrid()
    {
        HidePlacementGrid();
        if (gridSize <= 0f) return;

        Collider[] colliders = FindObjectsByType<Collider>();
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        var drawnSegments = new HashSet<Vector3Int>();
        const int segmentsPerCell = 4;
        float segmentLength = gridSize / segmentsPerCell;

        foreach (Collider floor in colliders)
        {
            if (floor == null || !floor.enabled || !floor.gameObject.activeInHierarchy || floor.isTrigger)
                continue;
            if ((floorLayer.value & (1 << floor.gameObject.layer)) == 0)
                continue;

            Bounds bounds = floor.bounds;
            int minX = Mathf.CeilToInt(bounds.min.x / gridSize);
            int maxX = Mathf.FloorToInt(bounds.max.x / gridSize);
            int minZ = Mathf.CeilToInt(bounds.min.z / gridSize);
            int maxZ = Mathf.FloorToInt(bounds.max.z / gridSize);
            float lineY = bounds.max.y + 5f;
            float rayDistance = Mathf.Max(10f, bounds.size.y + 10f);

            // Lines parallel to Z, sampled so irregular floor colliders clip at their edges.
            for (int xIndex = minX; xIndex <= maxX; xIndex++)
            {
                float x = xIndex * gridSize;
                for (int zCell = minZ; zCell < maxZ; zCell++)
                {
                    for (int part = 0; part < segmentsPerCell; part++)
                    {
                        float z0 = zCell * gridSize + part * segmentLength;
                        float z1 = z0 + segmentLength;
                        var key = new Vector3Int(xIndex * segmentsPerCell, zCell * segmentsPerCell + part, 0);
                        if (drawnSegments.Contains(key)) continue;
                        if (TryGetFloorPoint(floor, x, z0, lineY, rayDistance, out Vector3 a) &&
                            TryGetFloorPoint(floor, x, z1, lineY, rayDistance, out Vector3 b))
                        {
                            drawnSegments.Add(key);
                            AddGridRibbon(a, b, Vector3.up, vertices, triangles);
                        }
                    }
                }
            }

            // Lines parallel to X.
            for (int zIndex = minZ; zIndex <= maxZ; zIndex++)
            {
                float z = zIndex * gridSize;
                for (int xCell = minX; xCell < maxX; xCell++)
                {
                    for (int part = 0; part < segmentsPerCell; part++)
                    {
                        float x0 = xCell * gridSize + part * segmentLength;
                        float x1 = x0 + segmentLength;
                        var key = new Vector3Int(xCell * segmentsPerCell + part, zIndex * segmentsPerCell, 1);
                        if (drawnSegments.Contains(key)) continue;
                        if (TryGetFloorPoint(floor, x0, z, lineY, rayDistance, out Vector3 a) &&
                            TryGetFloorPoint(floor, x1, z, lineY, rayDistance, out Vector3 b))
                        {
                            drawnSegments.Add(key);
                            AddGridRibbon(a, b, Vector3.up, vertices, triangles);
                        }
                    }
                }
            }
        }

        if (vertices.Count == 0) return;

        placementGridObject = new GameObject("Furniture Placement Grid")
        {
            hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSave
        };
        placementGridObject.layer = 2; // Ignore Raycast; the overlay must not affect placement checks.

        placementGridMesh = new Mesh
        {
            name = "Furniture Placement Grid Mesh",
            indexFormat = IndexFormat.UInt32
        };
        placementGridMesh.SetVertices(vertices);
        placementGridMesh.SetTriangles(triangles, 0, true);
        placementGridMesh.RecalculateBounds();

        var filter = placementGridObject.AddComponent<MeshFilter>();
        filter.sharedMesh = placementGridMesh;
        var renderer = placementGridObject.AddComponent<MeshRenderer>();
        placementGridMaterial = CreatePlacementGridMaterial();
        renderer.sharedMaterial = placementGridMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    private static bool TryGetFloorPoint(Collider floor, float x, float z, float originY,
        float distance, out Vector3 point)
    {
        Ray ray = new Ray(new Vector3(x, originY, z), Vector3.down);
        if (floor.Raycast(ray, out RaycastHit hit, distance))
        {
            point = hit.point + hit.normal * 0.035f;
            return true;
        }

        point = default;
        return false;
    }

    private static void AddGridRibbon(Vector3 a, Vector3 b, Vector3 normal,
        List<Vector3> vertices, List<int> triangles)
    {
        Vector3 side = Vector3.Cross(normal, b - a).normalized * 0.0125f;
        int first = vertices.Count;
        vertices.Add(a - side);
        vertices.Add(a + side);
        vertices.Add(b + side);
        vertices.Add(b - side);
        triangles.Add(first);
        triangles.Add(first + 2);
        triangles.Add(first + 1);
        triangles.Add(first);
        triangles.Add(first + 3);
        triangles.Add(first + 2);
    }

    private static Material CreatePlacementGridMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) return null;

        var material = new Material(shader) { name = "Furniture Placement Grid Material" };
        Color color = new Color(0.12f, 0.72f, 0.96f, 0.95f);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        material.renderQueue = (int)RenderQueue.Geometry + 1;
        return material;
    }

    private void HidePlacementGrid()
    {
        if (placementGridObject != null) Destroy(placementGridObject);
        if (placementGridMesh != null) Destroy(placementGridMesh);
        if (placementGridMaterial != null) Destroy(placementGridMaterial);
        placementGridObject = null;
        placementGridMesh = null;
        placementGridMaterial = null;
    }

    private void Place()
    {
        // Colliders back on (only the shown look's), so the next ghost can't overlap this blueprint
        foreach (Collider c in ghost.GetComponentsInChildren<Collider>(true)) c.enabled = true;

        // A placed blueprint looks different from the ghost, so the player knows it's down
        SetGhostMaterial(ghostPlaced);

        int variant = ghostDecor != null ? ghostDecor.Current : 0;
        ghost.AddComponent<Blueprint>().Init(item, variant);
        Debug.Log($"BuildPlacer: placed {item.furnitureName} blueprint at {ghost.transform.position}");

        BakeryProgress.Instance.TakeBlueprint(item.itemId);
        ghost = null;
        ghostDecor = null;
        HidePlacementGrid();
        item = null;
    }

    private void Cancel()
    {
        if (ghost != null) Destroy(ghost);
        HidePlacementGrid();
        ghost = null;
        ghostDecor = null;
        item = null;
    }

    private void SetHint(string text)
    {
        hint = text;
        if (hintLabel == null) return;

        hintLabel.gameObject.SetActive(!string.IsNullOrEmpty(text));
        if (text != null) hintLabel.text = text;
    }

    // Fallback hint when no TMP label is assigned
    private void OnGUI()
    {
        if (hintLabel != null || string.IsNullOrEmpty(hint)) return;

        GUIStyle style = new GUIStyle(GUI.skin.box)
        {
            richText = true,
            fontSize = Mathf.RoundToInt(Screen.height * 0.022f),
            alignment = TextAnchor.MiddleCenter
        };
        float w = Screen.width * 0.6f, h = Screen.height * 0.05f;
        GUI.Box(new Rect((Screen.width - w) / 2f, Screen.height - h - Screen.height * 0.04f, w, h), hint, style);
    }

    private void OnDrawGizmos()
    {
        if (!IsPlacing) return;
        Gizmos.color = canPlace ? Color.green : Color.red;
        Gizmos.DrawWireCube(ghostBounds.center, ghostBounds.size);
    }
}
