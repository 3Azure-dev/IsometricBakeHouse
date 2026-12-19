using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// SCRUM-805: swaps the white-box "Visual" for a random approved model every time the customer spawns.
// Put it on the customer ROOT (NormalCostomer / VIPCustomer prefab), not on the child.
public class CustomerVisualPicker : MonoBehaviour
{
    [Tooltip("The white-box 'Visual' child that gets hidden")]
    [SerializeField] private GameObject placeholder;

    [Tooltip("The model prefabs for this customer type (3 normal OR 3 VIP)")]
    [SerializeField] private GameObject[] models;

    [Tooltip("Move the model up or down so the feet touch the floor")]
    [SerializeField] private Vector3 visualOffset = Vector3.zero;

    [Tooltip("Turn the model if it faces the wrong way (degrees around Y)")]
    [SerializeField] private float yaw = 0f;

    private GameObject[] spawned;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetBags()
    {
        bags.Clear();
        lastPicked.Clear();
    }

    private void Awake()
    {
        if (models == null || models.Length == 0) return;

        // Keep "Visual" ACTIVE: VisualMotion (bob, squash, breathing) lives on it.
        // Only its white-box mesh is hidden. The models are placed inside it.
        Transform parent = transform;

        if (placeholder != null)
        {
            parent = placeholder.transform;

            MeshRenderer box = placeholder.GetComponent<MeshRenderer>();
            if (box != null) box.enabled = false;
        }

        // Build every model once, hidden. Pool reuse then only switches them on and off.
        spawned = new GameObject[models.Length];

        for (int i = 0; i < models.Length; i++)
        {
            if (models[i] == null) continue;

            GameObject m = Instantiate(models[i], parent);
            m.name = models[i].name;
            m.transform.localPosition = Vector3.zero;
            m.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            AlignFeet(m);                                   // feet on the floor, whatever the model's pivot is
            m.transform.localPosition += visualOffset;      // your own extra nudge, if any

            // The customer root already has the collider and NavMeshAgent. The model must not add its own.
            foreach (Collider c in m.GetComponentsInChildren<Collider>()) c.enabled = false;

            m.SetActive(false);
            spawned[i] = m;
        }
    }


    // SCRUM-805: moves the model up or down so its lowest point (the feet) touches the floor.
    // The floor is Base Offset below the customer's root point.
    private void AlignFeet(GameObject model)
    {
        float floorY = 0f;

        NavMeshAgent agent = GetComponent<NavMeshAgent>();
        if (agent != null) floorY = -agent.baseOffset;

        Matrix4x4 toRoot = transform.worldToLocalMatrix;
        float lowest = float.MaxValue;

        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
        {
            Bounds b;

            if (r is SkinnedMeshRenderer skinned)
            {
                b = skinned.localBounds;
            }
            else
            {
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                b = mf.sharedMesh.bounds;
            }

            Matrix4x4 rendererToRoot = toRoot * r.transform.localToWorldMatrix;

            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3(
                    (i & 1) == 0 ? -1f : 1f,
                    (i & 2) == 0 ? -1f : 1f,
                    (i & 4) == 0 ? -1f : 1f));

                float y = rendererToRoot.MultiplyPoint3x4(corner).y;
                if (y < lowest) lowest = y;
            }
        }

        if (lowest == float.MaxValue) return;

        model.transform.localPosition += new Vector3(0f, floorY - lowest, 0f);
    }
    // The pool calls SetActive(true) on every spawn, so this runs each time, including reused customers
    private void OnEnable()
    {
        PickRandom();
    }

    // One shuffled "bag" per customer type, shared by every pooled customer of that type
    private static readonly Dictionary<string, List<int>> bags = new Dictionary<string, List<int>>();
    private static readonly Dictionary<string, int> lastPicked = new Dictionary<string, int>();

    private void PickRandom()
    {
        if (spawned == null || spawned.Length == 0) return;

        foreach (GameObject m in spawned)
            if (m != null) m.SetActive(false);

        // All customers of this type share the same source prefab, so they share a bag
        string key = models[0] != null ? models[0].name : "none";

        if (!bags.TryGetValue(key, out List<int> bag))
        {
            bag = new List<int>();
            bags[key] = bag;
        }

        if (bag.Count == 0)
        {
            for (int i = 0; i < spawned.Length; i++) bag.Add(i);

            // Shuffle
            for (int i = bag.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                int tmp = bag[i]; bag[i] = bag[j]; bag[j] = tmp;
            }

            // Don't start the new round with the one we just showed
            if (lastPicked.TryGetValue(key, out int last) && bag.Count > 1 && bag[bag.Count - 1] == last)
            {
                int tmp = bag[bag.Count - 1];
                bag[bag.Count - 1] = bag[0];
                bag[0] = tmp;
            }
        }

        int index = bag[bag.Count - 1];
        bag.RemoveAt(bag.Count - 1);
        lastPicked[key] = index;

        if (spawned[index] != null)
        {
            spawned[index].SetActive(true);
            Debug.Log("CustomerVisualPicker: " + name + " is now " + spawned[index].name);
        }
    }
}