using UnityEngine;

// SCRUM-818: a decoration with more than one look.
// Small deco: painting on walls, pot plant on the floor or on top of things.
// Large deco: random bookshelf or cake stand.
public class DecorVariants : MonoBehaviour
{
    [Tooltip("The looks, each a child with its own collider.")]
    [SerializeField] private GameObject[] variants;
    [Tooltip("Which look hangs on walls (-1 = can't go on walls).")]
    [SerializeField] private int wallVariant = -1;
    [Tooltip("Can it go on top of tables, counters and shelves?")]
    [SerializeField] private bool allowOnTop;
    [Tooltip("Pick a random floor look each time it's placed.")]
    [SerializeField] private bool randomOnFloor;
    [Tooltip("Tick if the painting faces into the wall.")]
    [SerializeField] private bool flipWallVariant;
    [SerializeField, HideInInspector] private float wallThickness;

    public int Current { get; private set; }
    public int WallVariant => wallVariant;
    public bool CanHangOnWalls => wallVariant >= 0;
    public bool AllowOnTop => allowOnTop;

    private void Awake()
    {
        if (flipWallVariant && CanHangOnWalls && wallVariant < variants.Length)
        {
            Transform wall = variants[wallVariant].transform;
            wall.localRotation = Quaternion.Euler(0f, 180f, 0f);
            wall.localPosition = new Vector3(0f, 0f, wallThickness);
        }

        Show(Current);
    }

    public int PickFloorVariant()
    {
        int floorLooks = variants.Length - (CanHangOnWalls ? 1 : 0);
        if (floorLooks <= 0) return 0;

        int pick = randomOnFloor ? Random.Range(0, floorLooks) : 0;
        for (int i = 0; i < variants.Length; i++)
        {
            if (i == wallVariant) continue;
            if (pick-- == 0) return i;
        }
        return 0;
    }

    public void Show(int index)
    {
        if (variants == null || variants.Length == 0) return;

        Current = Mathf.Clamp(index, 0, variants.Length - 1);
        for (int i = 0; i < variants.Length; i++)
            if (variants[i] != null) variants[i].SetActive(i == Current);
    }
}
