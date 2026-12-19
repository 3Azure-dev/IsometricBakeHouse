using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

public class SaveSystem : MonoBehaviour
{
    public static SaveSystem Instance { get; private set; }

    [Serializable]
    public class IngredientEntry
    {
        public string key;
        public int amount;
    }

    [Serializable]
    public class SaveData
    {
        public int version = 1;
        public int coins;
        public int diamonds;
        public int level = 1;
        public int dayNumber = 1;
        public List<string> equipment = new List<string>();
        public List<string> recipes = new List<string>();
        public List<string> foods = new List<string>();
        public List<IngredientEntry> ingredients = new List<IngredientEntry>();
        public List<IngredientEntry> shelfIngredients = new List<IngredientEntry>();
        public bool startingGranted;
        public List<BuiltItem> builtItems = new List<BuiltItem>();
        public List<bool> unlockedPlots = new List<bool>();


    }

    [Tooltip("Drag ALL 9 ingredient assets here, so saved names can be turned back into assets")]
    [SerializeField] private IngredientData[] allIngredients;

    [SerializeField] private string bakerySceneName = "Bakery";

    [Tooltip("How often the shelf stock is remembered (seconds), so a quit during a hunt still saves it")]
    [SerializeField] private float shelfCacheSeconds = 2f;

    public static event Action GameReset;
    private DayNightClock subscribedClock;

    private bool scheduled;      
    private bool skipLoad;       
    private bool ready;          
    private bool subscribedToClock;

    private readonly Dictionary<string, int> shelfCache = new Dictionary<string, int>();
    private readonly List<bool> unlockedPlotCache = new List<bool>();

    private static string SavePath
    {
        get { return Path.Combine(Application.persistentDataPath, "save.json"); }
    }

    public static bool HasSave
    {
        get { return File.Exists(SavePath); }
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
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void Start()
    {
        TryScheduleLoad(SceneManager.GetActiveScene());
        StartCoroutine(CacheShelfRoutine());
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        TryScheduleLoad(scene);
    }

    private void TryScheduleLoad(Scene scene)
    {
        if (scene.name != bakerySceneName) return;

        if (scheduled)
        {
            StartCoroutine(ResubscribeNextFrame());   
            return;
        }

        scheduled = true;
        StartCoroutine(LoadNextFrame());
    }

   
    private IEnumerator LoadNextFrame()
    {
        yield return null;

        if (!skipLoad && HasSave)
            Load();

        ready = true;
        SubscribeToClock();
    }

    private IEnumerator ResubscribeNextFrame()
    {
        yield return null;
        SubscribeToClock();
    }

    private void SubscribeToClock()
    {
        DayNightClock clock = DayNightClock.Instance;
        if (clock == null || clock == subscribedClock) return;

        if (subscribedClock != null) subscribedClock.NightEnded -= Save;
        clock.NightEnded += Save;
        subscribedClock = clock;
    }

    public void NewGame()
    {
        if (File.Exists(SavePath))
            File.Delete(SavePath);

        shelfCache.Clear();
        unlockedPlotCache.Clear();
        ready = false;       
        scheduled = false;    
        skipLoad = true;

        if (GameReset != null) GameReset();
        Debug.Log("SaveSystem: new game. Save deleted and stats reset.");
    }

   

    private void OnApplicationQuit()
    {
        Save();
    }

    public void Save()
    {
        if (!ready) return;
        if (Wallet.Instance == null || BakeryProgress.Instance == null) return;

        CacheShelf();

        SaveData data = new SaveData();

        data.coins = Wallet.Instance.Coins;
        data.diamonds = Wallet.Instance.Diamonds;
        data.level = BakeryProgress.Instance.Level;

        if (DayNightClock.Instance != null)
            data.dayNumber = DayNightClock.Instance.DayNumber;

        foreach (EquipmentType type in Enum.GetValues(typeof(EquipmentType)))
        {
            if (BakeryProgress.Instance.HasEquipment(type))
                data.equipment.Add(type.ToString());
        }

        foreach (FoodType food in Enum.GetValues(typeof(FoodType)))
        {
            if (BakeryProgress.Instance.IsRecipeUnlocked(food))
                data.recipes.Add(food.ToString());
        }

        foreach (FoodType carried in PlayerFoodInventory.SnapshotCarried())
            data.foods.Add(carried.ToString());
        // Bag and shelf are saved apart (SCRUM-750)
        if (Inventory1.Instance != null)
        {
            foreach (KeyValuePair<IngredientData, int> pair in Inventory1.Instance.GetAllCounts())
            {
                if (pair.Key == null || pair.Value <= 0) continue;
                data.ingredients.Add(new IngredientEntry { key = Key(pair.Key), amount = pair.Value });
            }
        }

        if (allIngredients != null)
        {
            foreach (IngredientData ingredient in allIngredients)
            {
                if (ingredient == null) continue;
                if (!IngredientShelf.TryTypeFromName(ingredient.ingredientName, out IngredientType type)) continue;

                int onShelf = IngredientShelf.GetSavedAmount(type);
                if (onShelf <= 0) continue;

                data.shelfIngredients.Add(new IngredientEntry { key = Key(ingredient), amount = onShelf });
            }
        }

        data.startingGranted = StartingStateInitializer.WasGranted;
        data.builtItems = BakeryProgress.Instance.GetBuiltItems();
        ExpansionPlotManager plotManager = FindAnyObjectByType<ExpansionPlotManager>();
        if (plotManager != null)
        {
            unlockedPlotCache.Clear();
            unlockedPlotCache.AddRange(plotManager.GetUnlockedPlotStates());
        }
        data.unlockedPlots = new List<bool>(unlockedPlotCache);
        data.version = 4;

        File.WriteAllText(SavePath, JsonUtility.ToJson(data, true));

        Debug.Log("SaveSystem: saved. Coins " + data.coins + ", diamonds " + data.diamonds +
                  ", level " + data.level + ", day " + data.dayNumber + ". File: " + SavePath);
    }

    // ---------------- LOAD ----------------

    public void Load()
    {
        if (!HasSave) return;

        SaveData data = JsonUtility.FromJson<SaveData>(File.ReadAllText(SavePath));

        if (data == null)
        {
            Debug.LogWarning("SaveSystem: the save file could not be read.");
            return;
        }

        if (Wallet.Instance != null)
        {
            Wallet.Instance.SetStartingCoins(data.coins);
            Wallet.Instance.SetStartingDiamonds(data.diamonds);
        }

        if (BakeryProgress.Instance != null)
        {
            BakeryProgress.Instance.SetLevel(data.level);

            foreach (string name in data.equipment)
            {
                if (Enum.TryParse(name, out EquipmentType type))
                    BakeryProgress.Instance.AddEquipment(type);
            }

            foreach (string name in data.recipes)
            {
                if (Enum.TryParse(name, out FoodType food))
                    BakeryProgress.Instance.UnlockRecipe(food);
            }

            if (data.version >= 3)
                BakeryProgress.Instance.RestoreBuiltItems(data.builtItems);
        }

        if (DayNightClock.Instance != null)
            DayNightClock.Instance.SetDayNumber(data.dayNumber);

        unlockedPlotCache.Clear();
        if (data.version >= 4 && data.unlockedPlots != null)
        {
            unlockedPlotCache.AddRange(data.unlockedPlots);
            ExpansionPlotManager plotManager = FindAnyObjectByType<ExpansionPlotManager>();
            if (plotManager != null)
                plotManager.RestoreUnlockedPlotStates(unlockedPlotCache);
        }

        bool newFormat = data.version >= 2;

        // Bag. In an old save this list is bag + shelf merged, so it all goes to the bag as before.
        if (Inventory1.Instance != null)
        {
            foreach (IngredientEntry entry in data.ingredients)
            {
                IngredientData ingredient = FindIngredient(entry.key);

                if (ingredient != null)
                    Inventory1.Instance.Add(ingredient, entry.amount);
                else
                    Debug.LogWarning("SaveSystem: no ingredient asset for '" + entry.key + "'. Is it in the All Ingredients list?");
            }
        }

        // Shelf (new saves only)
        if (newFormat)
        {
            foreach (IngredientEntry entry in data.shelfIngredients)
            {
                IngredientData ingredient = FindIngredient(entry.key);

                if (ingredient != null &&
                    IngredientShelf.TryTypeFromName(ingredient.ingredientName, out IngredientType shelfType))
                {
                    IngredientShelf.RestoreSavedAmount(shelfType, entry.amount);
                }
            }

            IngredientShelf shelfNow = FindFirstObjectByType<IngredientShelf>();
            if (shelfNow != null) shelfNow.MarkVisitAlreadyDeposited();
        }

        // Old saves: the starter was always given. New saves remember whether it was.
        if (!newFormat || data.startingGranted)
            StartingStateInitializer.MarkInitialized();

        Debug.Log("SaveSystem: loaded. Coins " + data.coins + ", day " + data.dayNumber + ", level " + data.level);
    }

    private IEnumerator CacheShelfRoutine()
    {
        while (true)
        {
            yield return new WaitForSeconds(shelfCacheSeconds);
            CacheShelf();
        }
    }

    private void CacheShelf()
    {
        IngredientShelf shelf = FindFirstObjectByType<IngredientShelf>();

        if (shelf == null || allIngredients == null) return;

        shelfCache.Clear();

        foreach (IngredientData ingredient in allIngredients)
        {
            if (ingredient == null) continue;

            if (Enum.TryParse(ingredient.ingredientName.Replace(" ", ""), true, out IngredientType type))
                shelfCache[Key(ingredient)] = shelf.GetAmount(type);
        }
    }

 

    private static string Key(IngredientData ingredient)
    {
        return ingredient.ingredientName.Replace(" ", "").ToLowerInvariant();
    }

    private IngredientData FindIngredient(string key)
    {
        if (allIngredients == null) return null;

        foreach (IngredientData ingredient in allIngredients)
        {
            if (ingredient != null && Key(ingredient) == key)
                return ingredient;
        }

        return null;
    }

    private static void AddTo(Dictionary<string, int> dict, string key, int amount)
    {
        dict[key] = (dict.ContainsKey(key) ? dict[key] : 0) + amount;
    }
}