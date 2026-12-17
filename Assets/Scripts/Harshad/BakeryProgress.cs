using System;
using System.Collections.Generic;
using UnityEngine;

public enum EquipmentType { Stove, Oven, PizzaStone }

public enum ProgressChange { Equipment, Recipe, Level, BuiltItems, Plots, Delivery, Blueprints, Materials }


// One piece of furniture the player built: which item, where, and how it is turned
[Serializable]
public struct BuiltItem
{
    public string itemId;
    public Vector3 position;
    public Vector3 eulerAngles;
    public int variant;   // SCRUM-818: which look a decoration has (painting, plant, bookshelf...)
}

// Keeps the bakery's progress across scene changes.
// Made the same way as Wallet: Singleton + DontDestroyOnLoad, created on start.
public class BakeryProgress : MonoBehaviour
{
    public static BakeryProgress Instance { get; private set; }

    public const int MaxLevel = 4;
    public const int MaxPlots = 3;

    // UI and scene objects listen to this. It says WHAT changed.
    public event Action<ProgressChange> Changed;

    private readonly HashSet<EquipmentType> equipment = new HashSet<EquipmentType>();
    private readonly HashSet<FoodType> unlockedRecipes = new HashSet<FoodType>();
    private readonly List<BuiltItem> builtItems = new List<BuiltItem>();
    private readonly HashSet<int> plots = new HashSet<int>();
    private readonly List<string> deliveryBox = new List<string>();
    private readonly HashSet<string> blueprints = new HashSet<string>();
    private readonly Dictionary<string, int> materials = new Dictionary<string, int>();

    public int Level { get; private set; } = 1;

    // Runs once when the game starts, before any scene loads
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void CreateOnStart()
    {
        if (Instance != null) return;
        new GameObject("BakeryProgress").AddComponent<BakeryProgress>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        // What the player owns at the very start of the game
        equipment.Add(EquipmentType.Stove);
        unlockedRecipes.Add(FoodType.Bread);
    }
    private void OnEnable() { SaveSystem.GameReset += ResetForNewGame; }
    private void OnDisable() { SaveSystem.GameReset -= ResetForNewGame; }

    private void ResetForNewGame()
    {
        equipment.Clear(); unlockedRecipes.Clear(); builtItems.Clear(); plots.Clear();
        deliveryBox.Clear(); blueprints.Clear(); materials.Clear();
        Level = 1;
        equipment.Add(EquipmentType.Stove);       // same as Awake: what you own at the start
        unlockedRecipes.Add(FoodType.Bread);

        foreach (ProgressChange change in System.Enum.GetValues(typeof(ProgressChange)))
            if (Changed != null) Changed(change);  // so the UI updates
    }

    // ---------------- EQUIPMENT ----------------

    public bool HasEquipment(EquipmentType type) => equipment.Contains(type);

    public void AddEquipment(EquipmentType type)
    {
        if (equipment.Add(type))
        {
            Debug.Log("BakeryProgress: owns " + type);
            Changed?.Invoke(ProgressChange.Equipment);
        }
    }

    // ---------------- RECIPES ----------------

    public bool IsRecipeUnlocked(FoodType food) => unlockedRecipes.Contains(food);

    public void UnlockRecipe(FoodType food)
    {
        if (unlockedRecipes.Add(food))
        {
            Debug.Log("BakeryProgress: unlocked recipe " + food);
            Changed?.Invoke(ProgressChange.Recipe);
        }
    }

    // ---------------- LEVEL ----------------

    public void LevelUp() => SetLevel(Level + 1);

    // The one place where the level changes. Clamped to 1..MaxLevel.
    public void SetLevel(int level)
    {
        level = Mathf.Clamp(level, 1, MaxLevel);

        if (level == Level) return;

        Level = level;
        Debug.Log("BakeryProgress: level " + Level);
        Changed?.Invoke(ProgressChange.Level);
    }
    // ---------------- BUILT FURNITURE ----------------

    public void AddBuiltItem(string itemId, Vector3 position, Quaternion rotation, int variant = 0)
    {
        builtItems.Add(new BuiltItem
        {
            itemId = itemId,
            position = position,
            eulerAngles = rotation.eulerAngles,
            variant = variant
        });

        Changed?.Invoke(ProgressChange.BuiltItems);
    }

    // A copy, so nobody edits the saved list by accident
    public List<BuiltItem> GetBuiltItems() => new List<BuiltItem>(builtItems);

    public event Action BuiltItemsRestored;

    public void RestoreBuiltItems(List<BuiltItem> items)
    {
        builtItems.Clear();
        if (items != null) builtItems.AddRange(items);

        Changed?.Invoke(ProgressChange.BuiltItems);
        BuiltItemsRestored?.Invoke();
    }

    // ---------------- EXPANSION PLOTS (1, 2, 3) ----------------

    public bool HasPlot(int plot) => plots.Contains(plot);

    public void AddPlot(int plot)
    {
        if (plot < 1 || plot > MaxPlots) return;

        if (plots.Add(plot))
            Changed?.Invoke(ProgressChange.Plots);
    }

    public List<int> GetPlots() => new List<int>(plots);

    // ---------------- DELIVERY BOX (SCRUM-374) ----------------

    public void AddToDelivery(string itemId)
    {
        deliveryBox.Add(itemId);
        Changed?.Invoke(ProgressChange.Delivery);
    }

    public List<string> GetDelivery() => new List<string>(deliveryBox);

    // Call this when the player collects everything from the box
    public List<string> TakeAllFromDelivery()
    {
        List<string> items = new List<string>(deliveryBox);
        deliveryBox.Clear();
        Changed?.Invoke(ProgressChange.Delivery);
        return items;
    }

    // ---------------- BLUEPRINTS (from delivery boxes) ----------------

    public bool HasBlueprint(string id) => blueprints.Contains(id);

    public void AddBlueprint(string id)
    {
        if (blueprints.Add(id))
        {
            Debug.Log("BakeryProgress: blueprint " + id + " added");
            Changed?.Invoke(ProgressChange.Blueprints);
        }
    }

    public List<string> GetBlueprints() => new List<string>(blueprints);

    // The building system (SCRUM-375) uses this when a blueprint is placed
    public bool TakeBlueprint(string id)
    {
        if (!blueprints.Remove(id)) return false;
        Changed?.Invoke(ProgressChange.Blueprints);
        return true;
    }

    // ---------------- MATERIALS (carried) ----------------

    public int GetMaterialCount(string id)
    {
        int count;
        return materials.TryGetValue(id, out count) ? count : 0;
    }

    public void AddMaterial(string id, int amount)
    {
        if (amount <= 0) return;

        materials[id] = GetMaterialCount(id) + amount;

        Debug.Log("BakeryProgress: +" + amount + " " + id + ", carrying " + materials[id]);
        Changed?.Invoke(ProgressChange.Materials);
    }

    // The building system (SCRUM-375) uses this to pay for a build
    public bool TakeMaterial(string id, int amount)
    {
        if (amount <= 0 || GetMaterialCount(id) < amount) return false;

        materials[id] -= amount;
        Changed?.Invoke(ProgressChange.Materials);
        return true;
    }
    // ---------------- TEST BUTTONS ----------------
    // Right-click the BakeryProgress object in the Hierarchy while the game is playing

    [ContextMenu("TEST: Give Oven")]
    private void TestGiveOven() => AddEquipment(EquipmentType.Oven);

    [ContextMenu("TEST: Unlock Cupcake")]
    private void TestUnlockCupcake() => UnlockRecipe(FoodType.Cupcake);

    [ContextMenu("TEST: Give Pizza Stone")]
    private void TestGivePizzaStone() => AddEquipment(EquipmentType.PizzaStone);

    [ContextMenu("TEST: Unlock Pizza")]
    private void TestUnlockPizza() => UnlockRecipe(FoodType.Pizza);

    [ContextMenu("TEST: Level Up")]
    private void TestLevelUp() => LevelUp();

    [ContextMenu("TEST: Buy Next Plot")]
    private void TestBuyPlot()
    {
        for (int i = 1; i <= MaxPlots; i++)
        {
            if (!HasPlot(i)) { AddPlot(i); return; }
        }
    }


   

    [ContextMenu("TEST: Print blueprints and materials")]
    private void TestPrintInventory()
    {
        Debug.Log("Blueprints: " + (blueprints.Count == 0 ? "none" : string.Join(", ", blueprints)));

        foreach (KeyValuePair<string, int> pair in materials)
        {
            Debug.Log("Material " + pair.Key + ": " + pair.Value);
        }
    }
}