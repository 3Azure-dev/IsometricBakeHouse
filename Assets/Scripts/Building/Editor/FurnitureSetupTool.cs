using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// SCRUM-818: one-click setup for buildable furniture. Open the Bakery scene first.
// Menu: Tiny Bake House > Set Up Furniture (SCRUM-818). Safe to run again.
public static class FurnitureSetupTool
{
    private const string Models = "Assets/Art/Models/PROP/";
    private const string OutDir = "Assets/Prefabs/Building/Furniture";
    private const string SODir = "Assets/ScriptableObjects/Furniture/";
    private const string BuildingDir = "Assets/Prefabs/Building/";

    private enum SizeBy { Height, Largest }

    private struct Look
    {
        public string model; public float size; public SizeBy by; public bool onWall;
        public Look(string model, float size, SizeBy by, bool onWall = false)
        { this.model = model; this.size = size; this.by = by; this.onWall = onWall; }
    }

    [MenuItem("Tiny Bake House/Set Up Furniture (SCRUM-818)")]
    private static void Run()
    {
        if (!AssetDatabase.IsValidFolder(OutDir))
            AssetDatabase.CreateFolder("Assets/Prefabs/Building", "Furniture");

        // Size reference: the Basic Table, which already looks right in the Bakery
        Bounds table = BasicTableBounds();
        float h = table.size.y, w = Mathf.Max(table.size.x, table.size.z);
        Debug.Log($"Furniture setup: Basic Table is {w:F2} wide, {h:F2} tall");

        // Sizes copy the ones already placed in the Bakery when there is one
        GameObject decoSmall = MakeDecor("Furniture_DecorationSmall", true, false, w, h,
            new Look("PROP_PotPlant", h * 1.3f, SizeBy.Height),
            new Look("PROP_Frame", Existing("PROP_Frame", SizeBy.Largest, h * 1.1f), SizeBy.Largest, true));

        GameObject decoLarge = MakeDecor("Furniture_DecorationLarge", false, false, w, h,
            new Look("PROP_BookShelf", Existing("PROP_BookShelf", SizeBy.Height, h * 2.4f), SizeBy.Height));

        GameObject niceTable = MakeNiceTable();

        SetPrefab("SO_Furniture_Decorationsmall", decoSmall);
        SetPrefab("SO_Furniture_DecorationLarge", decoLarge);
        SetPrefab("SO_Furniture_Tablenice", niceTable);
        RemoveCounter();

        Material placed = MakePlacedMaterial();
        SetUpPlacer(placed);

        AssetDatabase.SaveAssets();
        Debug.Log("<b>Furniture setup done.</b> Save the Bakery scene (Ctrl+S).");
    }

    // ---------------- DECORATIONS ----------------

    // Root with one child per look (each with its own collider), an E range zone, and DecorVariants
    private static GameObject MakeDecor(string name, bool allowOnTop, bool randomOnFloor, float tableW, float tableH, params Look[] looks)
    {
        GameObject root = new GameObject(name);
        List<GameObject> variants = new List<GameObject>();
        int wallIndex = -1;
        float wallThickness = 0f;
        bool hasAll = false;
        Bounds all = default;

        foreach (Look look in looks)
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(Models + look.model + ".fbx");
            if (model == null) { Debug.LogWarning("Furniture setup: missing model " + look.model); continue; }

            GameObject variant = new GameObject("Look_" + look.model.Replace("PROP_", ""));
            variant.transform.SetParent(root.transform, false);

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(model, variant.transform);
            inst.transform.localPosition = Vector3.zero;

            // Wall looks: turn the thinnest side to face along Z (out of the wall)
            Bounds b = GetBounds(inst);
            if (look.onWall)
            {
                if (b.size.x < b.size.z && b.size.x < b.size.y)
                    inst.transform.RotateAround(b.center, Vector3.up, 90f);
                else if (b.size.y < b.size.x && b.size.y < b.size.z)
                    inst.transform.RotateAround(b.center, Vector3.right, 90f);
            }

            b = GetBounds(inst);
            float current = look.by == SizeBy.Height ? b.size.y : Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (current > 0.0001f) inst.transform.localScale *= look.size / current;
            Debug.Log($"Furniture setup: {look.model} was {current:F2}, now {look.size:F2}");

            // Floor looks stand on y = 0. Wall looks are centred on the cursor with their back at z = 0.
            b = GetBounds(inst);
            inst.transform.position -= look.onWall
                ? new Vector3(b.center.x, b.center.y, b.min.z)
                : new Vector3(b.center.x, b.min.y, b.center.z);

            b = GetBounds(inst);
            BoxCollider box = variant.AddComponent<BoxCollider>();
            box.center = b.center;
            box.size = b.size;

            if (look.onWall) { wallIndex = variants.Count; wallThickness = b.size.z; }
            variants.Add(variant);

            if (!hasAll) { all = b; hasAll = true; }
            else all.Encapsulate(b);
        }

        // E range: the player's trigger only sees colliders tagged Interactable
        GameObject range = new GameObject("InteractRange");
        range.transform.SetParent(root.transform, false);
        range.tag = "Interactable";
        BoxCollider zone = range.AddComponent<BoxCollider>();
        zone.isTrigger = true;
        zone.center = all.center;
        zone.size = all.size + new Vector3(tableW * 0.8f, tableH, tableW * 0.8f);

        DecorVariants decor = root.AddComponent<DecorVariants>();
        SerializedObject s = new SerializedObject(decor);
        SerializedProperty list = s.FindProperty("variants");
        list.arraySize = variants.Count;
        for (int i = 0; i < variants.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = variants[i];
        s.FindProperty("wallVariant").intValue = wallIndex;
        s.FindProperty("allowOnTop").boolValue = allowOnTop;
        s.FindProperty("randomOnFloor").boolValue = randomOnFloor;
        s.FindProperty("wallThickness").floatValue = wallThickness;
        s.ApplyModifiedPropertiesWithoutUndo();

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, OutDir + "/" + name + ".prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    // Size of the same model already placed in the open scene, or the fallback
    private static float Existing(string modelName, SizeBy by, float fallback)
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(Models + modelName + ".fbx");
        if (asset == null) return fallback;

        foreach (GameObject go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!PrefabUtility.IsAnyPrefabInstanceRoot(go)) continue;
            if (PrefabUtility.GetCorrespondingObjectFromOriginalSource(go) != asset) continue;

            Bounds b = GetBounds(go);
            float size = by == SizeBy.Height ? b.size.y : Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (size > 0.0001f)
            {
                Debug.Log($"Furniture setup: copied the size of the {modelName} in the scene ({size:F2})");
                return size;
            }
        }

        Debug.Log($"Furniture setup: no {modelName} in the scene, using a size from the table");
        return fallback;
    }

    // ---------------- NICE TABLE ----------------

    // Copy of the working customer table, with the Nice Table and Nice Chair models swapped in
    private static GameObject MakeNiceTable()
    {
        string src = BuildingDir + "Customer_Table.prefab";
        string dst = OutDir + "/Customer_Table_Nice.prefab";

        AssetDatabase.DeleteAsset(dst);
        if (!AssetDatabase.CopyAsset(src, dst))
        {
            Debug.LogWarning("Furniture setup: could not copy " + src);
            return null;
        }

        HashSet<Mesh> tableMeshes = Meshes("PROP_CustomerTable");
        HashSet<Mesh> chairMeshes = Meshes("PROP_Chair");

        GameObject root = PrefabUtility.LoadPrefabContents(dst);
        root.name = "Customer_Table_Nice";
        int tables = 0, chairs = 0;

        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (tableMeshes.Contains(mf.sharedMesh) && Swap(mf, "PROP_CustomerTable", "PROP_NiceTable")) tables++;
            else if (chairMeshes.Contains(mf.sharedMesh) && Swap(mf, "PROP_Chair", "PROP_NiceChair")) chairs++;
        }

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, dst);
        PrefabUtility.UnloadPrefabContents(root);

        Debug.Log($"Furniture setup: Nice Table made ({tables} table mesh, {chairs} chair meshes swapped).");
        return prefab;
    }

    // Puts the nice model where the old one was, same size and facing, and hides the old one
    private static bool Swap(MeshFilter mf, string oldModelName, string modelName)
    {
        MeshRenderer oldRenderer = mf.GetComponent<MeshRenderer>();
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(Models + modelName + ".fbx");
        if (oldRenderer == null || model == null) return false;

        Bounds oldB = oldRenderer.bounds;

        // Same facing as the old model: undo the old model's own mesh rotation, add the new one's
        Quaternion placement = mf.transform.rotation * Quaternion.Inverse(MeshRotation(oldModelName));

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(model, mf.transform);
        inst.name = modelName;
        inst.transform.localPosition = Vector3.zero;
        inst.transform.rotation = placement * model.transform.rotation;

        Bounds b = GetBounds(inst);
        float oldSize = Mathf.Max(oldB.size.x, oldB.size.z);
        float newSize = Mathf.Max(b.size.x, b.size.z);
        if (newSize > 0.0001f) inst.transform.localScale *= oldSize / newSize;

        // Chairs: turn the new one so its backrest is on the same side as the old one's
        if (modelName.Contains("Chair"))
        {
            Vector3 oldBack = BackDirection(new[] { mf });
            Vector3 newBack = BackDirection(inst.GetComponentsInChildren<MeshFilter>(true));
            if (oldBack != Vector3.zero && newBack != Vector3.zero)
            {
                float angle = Vector3.SignedAngle(newBack, oldBack, Vector3.up);
                inst.transform.RotateAround(GetBounds(inst).center, Vector3.up, angle);
            }
        }

        b = GetBounds(inst);
        inst.transform.position += new Vector3(oldB.center.x - b.center.x, oldB.min.y - b.min.y, oldB.center.z - b.center.z);

        oldRenderer.enabled = false;
        return true;
    }

    // Flat direction from the middle of a chair towards its backrest (the top 30% of its points)
    private static Vector3 BackDirection(MeshFilter[] filters)
    {
        List<Vector3> points = new List<Vector3>();
        foreach (MeshFilter f in filters)
        {
            if (f.sharedMesh == null) continue;
            foreach (Vector3 v in f.sharedMesh.vertices) points.Add(f.transform.TransformPoint(v));
        }
        if (points.Count == 0) return Vector3.zero;

        Bounds b = new Bounds(points[0], Vector3.zero);
        foreach (Vector3 p in points) b.Encapsulate(p);

        float topY = b.min.y + b.size.y * 0.7f;
        Vector3 sum = Vector3.zero;
        int count = 0;
        foreach (Vector3 p in points)
        {
            if (p.y < topY) continue;
            sum += p;
            count++;
        }
        if (count == 0) return Vector3.zero;

        Vector3 dir = sum / count - b.center;
        dir.y = 0f;
        return dir.sqrMagnitude > 0.000001f ? dir.normalized : Vector3.zero;
    }

    // ---------------- HELPERS ----------------

    // The Counter/Bar is not buildable: no prefab, out of the shop
    private static void RemoveCounter()
    {
        AssetDatabase.DeleteAsset(OutDir + "/Furniture_Counter.prefab");
        Object counter = AssetDatabase.LoadAssetAtPath<Object>(SODir + "SO_Furniture_Counter.asset");
        if (counter == null) return;

        SerializedObject so = new SerializedObject(counter);
        so.FindProperty("prefab").objectReferenceValue = null;
        so.ApplyModifiedPropertiesWithoutUndo();

        foreach (ShopScreenUI shop in Object.FindObjectsByType<ShopScreenUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            SerializedObject s = new SerializedObject(shop);
            SerializedProperty list = s.FindProperty("furniture");
            for (int i = list.arraySize - 1; i >= 0; i--)
            {
                if (list.GetArrayElementAtIndex(i).objectReferenceValue != counter) continue;
                list.GetArrayElementAtIndex(i).objectReferenceValue = null;
                list.DeleteArrayElementAtIndex(i);
            }
            s.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(shop);
            EditorSceneManager.MarkSceneDirty(shop.gameObject.scene);
            Debug.Log("Furniture setup: Counter/Bar removed from the shop.");
        }
    }

    // World size of only the table top mesh inside the Basic Table prefab
    private static Bounds BasicTableBounds()
    {
        HashSet<Mesh> tableMeshes = Meshes("PROP_CustomerTable");
        GameObject root = PrefabUtility.LoadPrefabContents(BuildingDir + "Customer_Table.prefab");
        Bounds result = new Bounds(Vector3.zero, Vector3.one);
        bool found = false;

        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            MeshRenderer r = mf.GetComponent<MeshRenderer>();
            if (r == null || !tableMeshes.Contains(mf.sharedMesh)) continue;
            if (!found) { result = r.bounds; found = true; }
            else result.Encapsulate(r.bounds);
        }

        PrefabUtility.UnloadPrefabContents(root);
        if (!found) Debug.LogWarning("Furniture setup: Basic Table mesh not found, using 1 x 1.");
        return result;
    }

    // Rotation of a model's mesh inside its FBX (Maya exports often add one)
    private static Quaternion MeshRotation(string modelName)
    {
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(Models + modelName + ".fbx");
        MeshFilter mf = model != null ? model.GetComponentInChildren<MeshFilter>(true) : null;
        return mf != null ? mf.transform.rotation : Quaternion.identity;
    }

    private static HashSet<Mesh> Meshes(string modelName)
    {
        HashSet<Mesh> set = new HashSet<Mesh>();
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(Models + modelName + ".fbx"))
            if (o is Mesh m) set.Add(m);
        return set;
    }

    private static Bounds GetBounds(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);

        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    private static void SetPrefab(string soName, GameObject prefab)
    {
        Object so = AssetDatabase.LoadAssetAtPath<Object>(SODir + soName + ".asset");
        if (so == null || prefab == null) { Debug.LogWarning("Furniture setup: skipped " + soName); return; }

        SerializedObject s = new SerializedObject(so);
        s.FindProperty("prefab").objectReferenceValue = prefab;
        s.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(so);
    }

    private static Material MakePlacedMaterial()
    {
        string src = BuildingDir + "GHOST_0K.mat";
        string dst = BuildingDir + "GHOST_PLACED.mat";

        if (AssetDatabase.LoadAssetAtPath<Material>(dst) == null) AssetDatabase.CopyAsset(src, dst);

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(dst);
        if (mat == null) return null;

        Color blue = new Color(0.3f, 0.6f, 1f, 0.45f);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", blue);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", blue);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void SetUpPlacer(Material placed)
    {
        string[] order = { "SO_Furniture_TableBasic", "SO_Furniture_Tablenice",
                           "SO_Furniture_Decorationsmall", "SO_Furniture_DecorationLarge" };

        GameObject placerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BuildingDir + "BuildPlacer.prefab");
        if (placerPrefab != null) Fill(placerPrefab.GetComponent<BuildPlacer>(), order, placed);

        BuildPlacer inScene = Object.FindAnyObjectByType<BuildPlacer>();
        if (inScene != null)
        {
            Fill(inScene, order, placed);
            EditorSceneManager.MarkSceneDirty(inScene.gameObject.scene);
        }
        else
        {
            Debug.LogWarning("Furniture setup: open the Bakery scene and run this again to fix the scene's BuildPlacer.");
        }
    }

    private static void Fill(BuildPlacer placer, string[] order, Material placed)
    {
        if (placer == null) return;

        SerializedObject s = new SerializedObject(placer);
        SerializedProperty cat = s.FindProperty("catalogue");
        cat.arraySize = order.Length;
        for (int i = 0; i < order.Length; i++)
            cat.GetArrayElementAtIndex(i).objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Object>(SODir + order[i] + ".asset");

        if (placed != null) s.FindProperty("ghostPlaced").objectReferenceValue = placed;
        s.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(placer);
    }
}
