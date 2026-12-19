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

    [Tooltip("Height above the chair surface for the seated hip.")]
    [SerializeField] private float seatedHeightOffset = 0.12f;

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


    // The customer models are static meshes. Keep the walking meshes intact and
    // build a seated copy for the lower body when the customer first sits.
    private sealed class SeatPose
    {
        public Vector3 hip;
        public readonly List<MeshFilter> filters = new List<MeshFilter>();
        public readonly List<Mesh> standing = new List<Mesh>();
        public readonly List<Mesh> seated = new List<Mesh>();
    }

    private readonly Dictionary<GameObject, SeatPose> seatPoses = new Dictionary<GameObject, SeatPose>();
    private GameObject seatedModel;
    private Vector3 standingPosition;
    private Quaternion standingRotation;

    public void SetSeated(Transform seat)
    {
        ClearSeated();
        if (seat == null || spawned == null) return;

        GameObject model = null;
        foreach (GameObject candidate in spawned)
            if (candidate != null && candidate.activeSelf) { model = candidate; break; }
        if (model == null) return;

        if (!seatPoses.TryGetValue(model, out SeatPose pose))
        {
            pose = BuildSeatPose(model);
            if (pose == null) return;
            seatPoses.Add(model, pose);
        }

        BakeryTable table = seat.GetComponentInParent<BakeryTable>();
        Vector3 surface = table != null ? table.GetSeatSurface(seat) : seat.position;
        Vector3 facing = table != null ? table.GetSeatFacing(seat) : seat.forward;
        facing.y = 0f;
        if (facing.sqrMagnitude < 0.001f) return;

        seatedModel = model;
        standingPosition = model.transform.localPosition;
        standingRotation = model.transform.localRotation;
        for (int i = 0; i < pose.filters.Count; i++)
            pose.filters[i].sharedMesh = pose.seated[i];

        model.transform.rotation = Quaternion.LookRotation(facing, Vector3.up) * Quaternion.Euler(0f, yaw, 0f);
        Vector3 hipTarget = surface + Vector3.up * seatedHeightOffset;
        model.transform.position += hipTarget - model.transform.TransformPoint(pose.hip);
    }

    public void ClearSeated()
    {
        if (seatedModel == null) return;
        if (seatPoses.TryGetValue(seatedModel, out SeatPose pose))
        {
            for (int i = 0; i < pose.filters.Count; i++)
                if (pose.filters[i] != null) pose.filters[i].sharedMesh = pose.standing[i];
        }
        seatedModel.transform.localPosition = standingPosition;
        seatedModel.transform.localRotation = standingRotation;
        seatedModel = null;
    }

    private static float SeatBlend(float start, float end, float value)
    {
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, value));
    }

    private SeatPose BuildSeatPose(GameObject model)
    {
        MeshFilter[] filters = model.GetComponentsInChildren<MeshFilter>(true);
        Bounds bounds = new Bounds();
        bool hasBounds = false;
        foreach (MeshFilter filter in filters)
        {
            Mesh mesh = filter.sharedMesh;
            if (mesh == null || !mesh.isReadable) continue;
            Matrix4x4 toModel = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            Bounds b = mesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3(
                    (i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                Vector3 p = toModel.MultiplyPoint3x4(corner);
                if (!hasBounds) { bounds = new Bounds(p, Vector3.zero); hasBounds = true; }
                else bounds.Encapsulate(p);
            }
        }
        if (!hasBounds || bounds.size.y < 0.001f) return null;

        float height = bounds.size.y;
        float hipY = bounds.min.y + height * 0.40f;
        float kneeY = bounds.min.y + height * 0.20f;
        SeatPose pose = new SeatPose();
        pose.hip = new Vector3(0f, hipY, 0f);
        Vector3 knee = new Vector3(0f, kneeY, 0f);

        foreach (MeshFilter filter in filters)
        {
            Mesh source = filter.sharedMesh;
            if (source == null || !source.isReadable) continue;
            Matrix4x4 toModel = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            Matrix4x4 fromModel = toModel.inverse;
            Matrix4x4 normalToModel = fromModel.transpose;
            Matrix4x4 normalFromModel = toModel.transpose;
            Vector3[] vertices = source.vertices;
            Vector3[] normals = source.normals;
            Vector4[] tangents = source.tangents;

            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = toModel.MultiplyPoint3x4(vertices[i]);
                // Blend at the hip and knee. Keep the arms outside the leg bend.
                float hipWeight = 1f - SeatBlend(hipY - height * 0.05f, hipY + height * 0.05f, p.y);
                float lateral = Mathf.Abs(p.x);
                float armMask = SeatBlend(height * 0.14f, height * 0.24f, lateral)
                    * SeatBlend(kneeY, hipY - height * 0.04f, p.y);
                hipWeight *= 1f - armMask;
                float kneeWeight = 1f - SeatBlend(kneeY - height * 0.04f, kneeY + height * 0.04f, p.y);
                Quaternion hipTurn = Quaternion.AngleAxis(-90f * hipWeight, Vector3.right);
                Vector3 bentKnee = pose.hip + hipTurn * (knee - pose.hip);
                Quaternion kneeTurn = Quaternion.AngleAxis(90f * hipWeight * kneeWeight, Vector3.right);
                p = pose.hip + hipTurn * (p - pose.hip);
                p = bentKnee + kneeTurn * (p - bentKnee);
                vertices[i] = fromModel.MultiplyPoint3x4(p);

                Quaternion turn = kneeTurn * hipTurn;
                if (normals.Length == vertices.Length)
                {
                    Vector3 n = normalToModel.MultiplyVector(normals[i]);
                    normals[i] = normalFromModel.MultiplyVector(turn * n).normalized;
                }
                if (tangents.Length == vertices.Length)
                {
                    Vector4 t = tangents[i];
                    Vector3 v = toModel.MultiplyVector(new Vector3(t.x, t.y, t.z));
                    v = fromModel.MultiplyVector(turn * v).normalized;
                    tangents[i] = new Vector4(v.x, v.y, v.z, t.w);
                }
            }

            Mesh seated = Instantiate(source);
            seated.name = source.name + " (Seated)";
            seated.vertices = vertices;
            if (normals.Length == vertices.Length) seated.normals = normals;
            if (tangents.Length == vertices.Length) seated.tangents = tangents;
            seated.RecalculateBounds();
            pose.filters.Add(filter);
            pose.standing.Add(source);
            pose.seated.Add(seated);
        }
        return pose;
    }

    private void OnDisable()
    {
        ClearSeated();
    }

    private void OnDestroy()
    {
        foreach (SeatPose pose in seatPoses.Values)
            foreach (Mesh mesh in pose.seated)
                if (mesh != null) Destroy(mesh);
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