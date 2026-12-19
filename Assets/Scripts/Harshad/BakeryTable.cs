using System.Collections.Generic;
using UnityEngine;

// One table. It knows its seats, which seats are taken, and whether it has dirty plates.
public class BakeryTable : MonoBehaviour
{
    [Header("Seats and plates (same order: plate 1 belongs to seat 1)")]
    [Tooltip("The seat positions of this table (2 chairs = 2 seats). Put them on the floor, on the NavMesh.")]
    [SerializeField] private Transform[] seats;

    [Tooltip("One dirty plate object for each seat. They start hidden and show when a customer leaves.")]
    [SerializeField] private GameObject[] dirtyPlates;
   

    private readonly List<Transform> takenSeats = new List<Transform>();

    // Seat transforms in the table prefabs are chair parents. The chair mesh
    // can be offset from that parent, so locate the actual sitting surface.
    private readonly Dictionary<Transform, Vector3> seatSurfaces = new Dictionary<Transform, Vector3>();

    public Vector3 GetSeatSurface(Transform seat)
    {
        if (seatSurfaces.TryGetValue(seat, out Vector3 local))
            return seat.TransformPoint(local);

        Collider chair = null;
        float largest = 0f;
        foreach (Collider c in seat.GetComponentsInChildren<Collider>())
        {
            if (!c.enabled || c.isTrigger) continue;
            float area = c.bounds.size.x * c.bounds.size.z;
            if (area > largest) { largest = area; chair = c; }
        }

        Vector3 surface = seat.position;
        if (chair != null)
        {
            Bounds b = chair.bounds;
            // Find the broad horizontal surface in the middle of the chair.
            // Raycast against this chair alone so the table cannot hide it.
            const int bins = 12;
            int[] counts = new int[bins];
            List<Vector3> points = new List<Vector3>();
            List<int> levels = new List<int>();
            for (int x = 0; x < 21; x++)
            for (int z = 0; z < 21; z++)
            {
                float px = Mathf.Lerp(b.min.x, b.max.x, (x + 0.5f) / 21f);
                float pz = Mathf.Lerp(b.min.z, b.max.z, (z + 0.5f) / 21f);
                Ray ray = new Ray(new Vector3(px, b.max.y + 0.1f, pz), Vector3.down);
                if (!chair.Raycast(ray, out RaycastHit hit, b.size.y + 0.2f) || hit.normal.y < 0.75f)
                    continue;
                float h = (hit.point.y - b.min.y) / Mathf.Max(b.size.y, 0.001f);
                if (h < 0.25f || h > 0.75f) continue;
                int level = Mathf.Clamp(Mathf.FloorToInt((h - 0.25f) / 0.5f * bins), 0, bins - 1);
                counts[level]++;
                points.Add(hit.point);
                levels.Add(level);
            }

            int best = 0;
            for (int i = 1; i < bins; i++)
                if (counts[i] > counts[best]) best = i;

            if (counts[best] > 0)
            {
                Vector3 sum = Vector3.zero;
                int count = 0;
                for (int i = 0; i < points.Count; i++)
                {
                    if (Mathf.Abs(levels[i] - best) > 1) continue;
                    sum += points[i];
                    count++;
                }
                surface = sum / count;
            }
            else
            {
                surface = new Vector3(b.center.x, b.min.y + b.size.y * 0.48f, b.center.z);
            }
        }

        seatSurfaces[seat] = seat.InverseTransformPoint(surface);
        return surface;
    }

    public Vector3 GetSeatFacing(Transform seat)
    {
        Vector3 facing = transform.position - GetSeatSurface(seat);
        facing.y = 0f;
        if (facing.sqrMagnitude < 0.001f)
        {
            facing = seat.forward;
            facing.y = 0f;
        }
        return facing.sqrMagnitude > 0.001f ? facing.normalized : Vector3.forward;
    }

    public float GetSeatClearance(Transform seat, Vector3 surface, Vector3 direction)
    {
        float extent = 0.2f;
        foreach (Collider c in seat.GetComponentsInChildren<Collider>())
        {
            if (!c.enabled || c.isTrigger) continue;
            Bounds b = c.bounds;
            float edge = Vector3.Dot(b.center - surface, direction)
                + Mathf.Abs(direction.x) * b.extents.x + Mathf.Abs(direction.z) * b.extents.z;
            extent = Mathf.Max(extent, edge);
        }
        return extent;
    }

    // Built and restored tables are absent from the baked NavMesh.
    public void EnableBuiltNavigation()
    {
        if (GetComponentInChildren<UnityEngine.AI.NavMeshObstacle>() != null) return;

        Bounds localBounds = new Bounds();
        bool found = false;
        foreach (Collider c in GetComponentsInChildren<Collider>())
        {
            if (!c.enabled || c.isTrigger) continue;
            Bounds b = c.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3(
                    (i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                Vector3 p = transform.InverseTransformPoint(corner);
                if (!found) { localBounds = new Bounds(p, Vector3.zero); found = true; }
                else localBounds.Encapsulate(p);
            }
        }

        if (!found) return;
        var obstacle = gameObject.AddComponent<UnityEngine.AI.NavMeshObstacle>();
        obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
        obstacle.center = localBounds.center;
        obstacle.size = localBounds.size;
        obstacle.carving = true;
        obstacle.carveOnlyStationary = true;
    }

    // plateOnSeat[i] is true while a dirty plate is showing at seat i
    private bool[] plateOnSeat;
   
    private int[] plateCoins;
    private int[] plateDiamonds;

    public bool HasDirtyPlates
    {
        get
        {
            if (plateOnSeat == null)
            {
                return false;
            }

            foreach (bool shown in plateOnSeat)
            {
                if (shown)
                {
                    return true;
                }
            }

            return false;
        }
    }

    // A table with dirty plates is NOT clear: nobody can sit there
    public bool IsClear
    {
        get { return !HasDirtyPlates; }
    }

    private void Awake()
    {
        plateOnSeat = new bool[seats != null ? seats.Length : 0];
        plateCoins = new int[plateOnSeat.Length];
        plateDiamonds = new int[plateOnSeat.Length];

        // Plates only appear after a customer leaves one
        if (dirtyPlates != null)
        {
            foreach (GameObject plate in dirtyPlates)
            {
                if (plate != null)
                {
                    plate.SetActive(false);
                }
            }
        }
    }

    // --------------------------------------------------
    // SEATS
    // --------------------------------------------------

    // Tries to give out a free seat. Only works while the table is clear.
    public bool TryTakeSeat(int maxSeats, System.Predicate<Transform> canReach, out Transform seat)
    {
        seat = null;

        if (!IsClear)
        {
            return false;
        }

        int usableSeats = Mathf.Min(maxSeats, seats.Length);

        for (int i = 0; i < usableSeats; i++)
        {
            if (seats[i] != null && !takenSeats.Contains(seats[i]) && (canReach == null || canReach(seats[i])))
            {
                takenSeats.Add(seats[i]);
                seat = seats[i];
                return true;
            }
        }

        return false;
    }

    public bool OwnsSeat(Transform seat)
    {
        if (seat == null)
        {
            return false;
        }

        return System.Array.IndexOf(seats, seat) >= 0;
    }

    public void ReleaseSeat(Transform seat)
    {
        takenSeats.Remove(seat);
    }

    // --------------------------------------------------
    // DIRTY PLATES
    // --------------------------------------------------

    // A customer finished eating at this seat: the plate stays on the table
    public void LeaveDirtyPlate(Transform seat, int coins = 0, int diamonds = 0)
    {
        if (seat == null)
        {
            return;
        }

        int index = System.Array.IndexOf(seats, seat);

        if (index < 0)
        {
            return;
        }

        plateOnSeat[index] = true;
        plateCoins[index] = coins;
        plateDiamonds[index] = diamonds;

        if (dirtyPlates != null && index < dirtyPlates.Length && dirtyPlates[index] != null)
        {
            dirtyPlates[index].SetActive(true);
        }

        Debug.Log(name + ": dirty plate at seat " + (index + 1) + ". The table is NOT clear.");
    }

    // The player presses E at the table
    public void Interact()
    {
        if (!HasDirtyPlates)
        {
            Debug.Log(name + ": no dirty plates to clear.");
            return;
        }

        ClearPlates();
    }

    [ContextMenu("Test: clear")]

    // SCRUM-754: pay what this plate carries. Zeroed first, so it can never pay twice.
    private void PayPlate(int index)
    {
        int coins = plateCoins[index];
        int diamonds = plateDiamonds[index];

        plateCoins[index] = 0;
        plateDiamonds[index] = 0;

        if (coins <= 0 && diamonds <= 0) return;

        if (Wallet.Instance != null)
        {
            if (coins > 0) Wallet.Instance.AddCoins(coins);
            if (diamonds > 0) Wallet.Instance.AddDiamonds(diamonds);
        }

        if (coins > 0 && BakeryFX.Instance != null)
        {
            Vector3 at = (dirtyPlates != null && index < dirtyPlates.Length && dirtyPlates[index] != null)
                ? dirtyPlates[index].transform.position
                : transform.position;

            BakeryFX.Instance.CoinSparkle(at);
        }

        Debug.Log(name + ": plate " + (index + 1) + " collected. Paid " + coins + " coins" +
                  (diamonds > 0 ? " and " + diamonds + " diamonds" : "") + ".");
    }
    public void ClearPlates()
    {
        if (plateOnSeat == null)
        {
            return;
        }

        bool hadPlate = false;

        for (int i = 0; i < plateOnSeat.Length; i++)
        {
            if (plateOnSeat[i])
            {
                hadPlate = true;
                PayPlate(i);
            }

            plateOnSeat[i] = false;

            if (dirtyPlates != null && i < dirtyPlates.Length && dirtyPlates[i] != null)
            {
                dirtyPlates[i].SetActive(false);
            }
        }

        if (hadPlate && BakeryAudioManager.Instance != null)
        {
            BakeryAudioManager.Instance.PlayDirtyPlatePickup();
        }

        if (BakeryFX.Instance != null) BakeryFX.Instance.PlatePuff(transform.position);

        Debug.Log(name + ": plates cleared. The table is clear.");
    }

    [ContextMenu("Test: mark dirty")]
    public void MarkDirty()
    {
        if (seats != null && seats.Length > 0)
        {
            LeaveDirtyPlate(seats[0]);
        }
    }

    // True while a dirty plate is showing at this index (same order as the Seats list)
    public bool IsPlateDirty(int index)
    {
        return plateOnSeat != null && index >= 0 && index < plateOnSeat.Length && plateOnSeat[index];
    }

    // Index of the dirty plate closest to a position (ground distance), or -1 if no plate is dirty.
    public int NearestDirtyPlateIndex(Vector3 position)
    {
        if (plateOnSeat == null || dirtyPlates == null)
        {
            return -1;
        }

        int best = -1;
        float bestSqr = float.MaxValue;

        for (int i = 0; i < plateOnSeat.Length && i < dirtyPlates.Length; i++)
        {
            if (!plateOnSeat[i] || dirtyPlates[i] == null)
            {
                continue;
            }

            Vector3 p = dirtyPlates[i].transform.position;
            float dx = p.x - position.x;
            float dz = p.z - position.z;
            float sqr = dx * dx + dz * dz;

            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                best = i;
            }
        }

        return best;
    }

    // Which dirty plate should the player's prompt be for?
    // Normally the nearest one. But when the player is "in the middle" (two dirty plates are almost
    // the same distance away, within tieDistance), the plate he is FACING wins.
    // facing = the player's forward direction (height is ignored).
    public int PreferredDirtyPlateIndex(Vector3 position, Vector3 facing, float tieDistance)
    {
        if (plateOnSeat == null || dirtyPlates == null)
        {
            return -1;
        }

        facing.y = 0f;
        bool hasFacing = facing.sqrMagnitude > 0.0001f;
        if (hasFacing)
        {
            facing.Normalize();
        }

        // 1) distance to the nearest dirty plate
        float nearest = float.MaxValue;

        for (int i = 0; i < plateOnSeat.Length && i < dirtyPlates.Length; i++)
        {
            if (!plateOnSeat[i] || dirtyPlates[i] == null)
            {
                continue;
            }

            float dist = GroundDistance(position, dirtyPlates[i].transform.position);

            if (dist < nearest)
            {
                nearest = dist;
            }
        }

        if (nearest == float.MaxValue)
        {
            return -1;
        }

        // 2) among the plates that are about as near as the nearest one, pick the one he faces most
        int best = -1;
        float bestScore = float.MinValue;

        for (int i = 0; i < plateOnSeat.Length && i < dirtyPlates.Length; i++)
        {
            if (!plateOnSeat[i] || dirtyPlates[i] == null)
            {
                continue;
            }

            Vector3 plate = dirtyPlates[i].transform.position;
            float dist = GroundDistance(position, plate);

            if (dist > nearest + tieDistance)
            {
                continue;
            }

            float score;

            if (hasFacing && dist > 0.001f)
            {
                Vector3 toPlate = new Vector3(plate.x - position.x, 0f, plate.z - position.z) / dist;
                score = Vector3.Dot(facing, toPlate) - dist * 0.01f;   // tiny bonus for the nearer plate on a tie
            }
            else
            {
                score = -dist;
            }

            if (score > bestScore)
            {
                bestScore = score;
                best = i;
            }
        }

        return best;
    }

    private static float GroundDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    // Cleans ONE plate (the old version only logged and cleaned nothing).
    public void CleanSpecificPlate(int plateIndex)
    {
        if (!IsPlateDirty(plateIndex))
        {
            return;
        }

        plateOnSeat[plateIndex] = false;
        PayPlate(plateIndex);

        if (dirtyPlates != null && plateIndex < dirtyPlates.Length && dirtyPlates[plateIndex] != null)
        {
            dirtyPlates[plateIndex].SetActive(false);
        }

        if (BakeryAudioManager.Instance != null)
        {
            BakeryAudioManager.Instance.PlayDirtyPlatePickup();
        }

        Debug.Log(name + ": cleaned plate at index " + plateIndex + ".");

        if (!HasDirtyPlates)
        {
            Debug.Log(name + ": plates cleared. The table is clear.");
        }
    }
}