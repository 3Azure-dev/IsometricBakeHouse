using System;
using UnityEngine;

// SCRUM-395 / 394: a placed blueprint. Press E with materials and it builds the real object.
public class Blueprint : MonoBehaviour, IInteractable
{
    // Anyone can listen: customers (built tables), UI, sounds
    public static event Action<FurnitureData, GameObject> Built;
    public event Action<int, int> MaterialsChanged;

    public FurnitureData Data { get; private set; }
    public int MaterialsIn { get; private set; }
    public int MaterialsNeeded => Data.materialBoxes;
    public int MaterialsMissing => MaterialsNeeded - MaterialsIn;
    public bool IsFull => MaterialsIn >= MaterialsNeeded;

    public int Variant { get; private set; }
    private bool isBuilt;

    public void Init(FurnitureData data, int variant = 0)
    {
        Data = data;
        Variant = variant;
        name = "Blueprint_" + data.furnitureName;
        Debug.Log($"{name}: needs {MaterialsNeeded} {data.materialId}");
    }

    // Player presses E here: drop in the carried materials it still needs
    public void Interact()
    {
        if (IsFull || BakeryProgress.Instance == null) return;

        int carried = BakeryProgress.Instance.GetMaterialCount(Data.materialId);
        int give = Mathf.Min(MaterialsMissing, carried);

        if (give <= 0)
        {
            Debug.Log($"{name}: needs {MaterialsMissing} {Data.materialId}, you carry none");
            return;
        }

        BakeryProgress.Instance.TakeMaterial(Data.materialId, give);
        AddMaterial(give);
    }

    public bool AddMaterial(int amount = 1)
    {
        if (IsFull || amount <= 0) return false;

        MaterialsIn = Mathf.Min(MaterialsIn + amount, MaterialsNeeded);
        MaterialsChanged?.Invoke(MaterialsIn, MaterialsNeeded);
        Debug.Log($"{name}: materials {MaterialsIn}/{MaterialsNeeded}");

        if (IsFull) Build();
        return true;
    }

    private void Build()
    {
        isBuilt = true;

        GameObject built = Instantiate(Data.prefab, transform.position, transform.rotation);
        built.name = Data.furnitureName;

        DecorVariants decor = built.GetComponent<DecorVariants>();
        if (decor != null) decor.Show(Variant);

        if (BakeryProgress.Instance != null)
            BakeryProgress.Instance.AddBuiltItem(Data.itemId, transform.position, transform.rotation, Variant);

        Built?.Invoke(Data, built);
        if (BakeryFX.Instance != null) BakeryFX.Instance.Dust(transform.position);
        Destroy(gameObject);
    }

    // SCRUM-818: leaving the Bakery (hunt, menu) before building gives the blueprint and materials back
    private void OnDestroy()
    {
        if (isBuilt || Data == null || BakeryProgress.Instance == null) return;

        BakeryProgress.Instance.AddBlueprint(Data.itemId);
        if (MaterialsIn > 0) BakeryProgress.Instance.AddMaterial(Data.materialId, MaterialsIn);
    }

    [ContextMenu("Test: add 1 material")]
    private void TestAdd() => AddMaterial(1);
}
