using UnityEngine;
using UnityEngine.InputSystem;

public class DevCheatKey : MonoBehaviour
{
#if UNITY_EDITOR || DEBUG
    [SerializeField] private int coinsToAdd = 1000;
    [SerializeField] private int diamondsToAdd = 100;

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (keyboard.f1Key.wasPressedThisFrame) AddMoney();
        if (keyboard.f2Key.wasPressedThisFrame) AddAllBlueprints();
    }

    private void AddMoney()
    {
        if (Wallet.Instance == null)
        {
            Debug.LogWarning("DevCheatKey: Wallet was not found.");
            return;
        }

        Wallet.Instance.AddCoins(coinsToAdd);
        Wallet.Instance.AddDiamonds(diamondsToAdd);

        Debug.Log("DevCheatKey: +" + coinsToAdd + " coins, +" + diamondsToAdd + " diamonds");
    }

    // SCRUM-818 testing: every furniture blueprint + 10 of each material
    private void AddAllBlueprints()
    {
        BuildPlacer placer = FindAnyObjectByType<BuildPlacer>();
        if (placer == null || BakeryProgress.Instance == null)
        {
            Debug.LogWarning("DevCheatKey: F2 only works in the Bakery.");
            return;
        }

        foreach (FurnitureData data in placer.Catalogue)
        {
            if (data == null) continue;
            BakeryProgress.Instance.AddBlueprint(data.itemId);
            if (BakeryProgress.Instance.GetMaterialCount(data.materialId) < 10)
                BakeryProgress.Instance.AddMaterial(data.materialId, 10);
        }

        Debug.Log("DevCheatKey: all furniture blueprints + materials added");
    }
#endif
}
