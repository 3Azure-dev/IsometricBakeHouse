using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// SCRUM-790: puts the player's built furniture back when the Bakery loads
// (after a hunt, after the menu, or after relaunching the game).
// Created automatically in the Bakery. No scene setup needed.
public class FurnitureRestorer : MonoBehaviour
{
    private const string BakerySceneName = "Bakery";

    // Remember what we already spawned, so nothing is ever placed twice
    private readonly HashSet<string> spawned = new HashSet<string>();
    private BakeryProgress subscribed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != BakerySceneName) return;
        if (FindAnyObjectByType<FurnitureRestorer>() != null) return;

        new GameObject("FurnitureRestorer", typeof(FurnitureRestorer));
    }

    private void Start()
    {
        if (BakeryProgress.Instance != null)
        {
            subscribed = BakeryProgress.Instance;
            subscribed.BuiltItemsRestored += SpawnAll;   // first launch: the save loads a frame later
        }

        SpawnAll();                                       // hunt return / menu return: list is ready now
    }

    private void OnDestroy()
    {
        if (subscribed != null) subscribed.BuiltItemsRestored -= SpawnAll;
    }

    private void SpawnAll()
    {
        if (BakeryProgress.Instance == null) return;

        BuildPlacer placer = FindAnyObjectByType<BuildPlacer>();
        if (placer == null || placer.Catalogue == null)
        {
            Debug.LogWarning("FurnitureRestorer: no BuildPlacer with a catalogue in this scene.");
            return;
        }

        foreach (BuiltItem item in BakeryProgress.Instance.GetBuiltItems())
        {
            string key = item.itemId + "|" + item.position.ToString("F2") + "|" + item.eulerAngles.ToString("F0");
            if (!spawned.Add(key)) continue;

            FurnitureData data = FindData(placer.Catalogue, item.itemId);
            if (data == null || data.prefab == null)
            {
                Debug.LogWarning("FurnitureRestorer: no furniture asset for '" + item.itemId + "'.");
                continue;
            }

            GameObject built = Instantiate(data.prefab, item.position, Quaternion.Euler(item.eulerAngles));
            built.name = data.furnitureName;

            // Decorations: the same look as when it was built
            DecorVariants decor = built.GetComponent<DecorVariants>();
            if (decor != null) decor.Show(item.variant);

            // Seats: a table must join the customers' seating again
            BakeryTable table = built.GetComponentInChildren<BakeryTable>();
            if (table != null && CustomerManager.Instance != null)
                CustomerManager.Instance.AddTable(table);

            Debug.Log("FurnitureRestorer: restored " + data.furnitureName + " at " + item.position);
        }
    }

    private static FurnitureData FindData(FurnitureData[] catalogue, string itemId)
    {
        foreach (FurnitureData data in catalogue)
        {
            if (data != null && data.itemId == itemId) return data;
        }
        return null;
    }
}