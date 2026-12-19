using System.Collections;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;


public class ExpansionPlotManager : MonoBehaviour
{
    [System.Serializable]
    public class PlotSceneData
    {
        public PlotDataSO plotData;
        public GameObject blocker;
        public GameObject expansionFloor;
        [Tooltip("Drag the parent group of your new walls here (e.g., Walls_Plot1)")]
        public GameObject newWalls;
        [Tooltip("Shared boundary walls to remove when this plot is built.")]
        public Transform[] sharedWalls;
        [HideInInspector] public bool isUnlocked = false;
    }

    [Header("Plot Configuration")]
    [Tooltip("Drag in the 3 ScriptableObjects, Blockers, Floors, and New Wall Groups")]
    [SerializeField] private List<PlotSceneData> plots = new List<PlotSceneData>();

    private void Awake()
    {
        // SAFETY CHECK: Prevents crashes if Unity wipes the inspector slots
        if (plots.Count == 0 || plots[0].plotData == null)
        {
            Debug.LogWarning("ExpansionPlotManager: Inspector slots are empty! Please re-assign them.");
            return;
        }

        // Sort plots by number just in case
        plots.Sort((x, y) => x.plotData.plotNumber.CompareTo(y.plotData.plotNumber));

        // INITIAL SETUP: Hide floors and new walls, ensure blockers are visible
        foreach (var plot in plots)
        {
            if (!plot.isUnlocked)
            {
                if (plot.expansionFloor != null) plot.expansionFloor.SetActive(false);
                if (plot.newWalls != null) plot.newWalls.SetActive(false); // Hides the whole group of walls!
                if (plot.blocker != null) plot.blocker.SetActive(true);
            }
        }
    }

    public bool BuyPlot(int plotNumber)
    {
        if (plotNumber < 1 || plotNumber > plots.Count) return false;

        PlotSceneData targetPlot = plots[plotNumber - 1];

        // 1. Check order enforcement
        if (plotNumber > 1 && !plots[plotNumber - 2].isUnlocked)
        {
            Debug.Log($"You must buy Plot {plotNumber - 1} first!");
            return false;
        }

        // 2. Check if already unlocked
        if (targetPlot.isUnlocked) return false;

        // 3. Spend Diamonds
        if (Wallet.Instance == null || !Wallet.Instance.SpendDiamonds(targetPlot.plotData.costInDiamonds))
        {
            Debug.Log("Not enough diamonds!");
            return false;
        }

        // 4. Unlock and Animate!
        UnlockPlot(targetPlot);
        if (SaveSystem.Instance != null)
            SaveSystem.Instance.Save();
        return true;
    }

    private void UnlockPlot(PlotSceneData plot)
    {
        plot.isUnlocked = true;
        StartCoroutine(AnimateExpansion(plot));
    }

    private IEnumerator AnimateExpansion(PlotSceneData plot)
    {
        if (plot.expansionFloor == null) yield break;

        Transform floorT = plot.expansionFloor.transform;
        Transform wallsT = plot.newWalls != null ? plot.newWalls.transform : null;
        Vector3 floorPosition = floorT.position;
        Vector3 wallsPosition = wallsT != null ? wallsT.position : Vector3.zero;
        const float dropHeight = 5f;
        const float duration = 1.1f;

        floorT.position = floorPosition + Vector3.up * dropHeight;
        if (wallsT != null) wallsT.position = wallsPosition + Vector3.up * dropHeight;
        plot.expansionFloor.SetActive(true);
        if (plot.newWalls != null) plot.newWalls.SetActive(true);

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            floorT.position = floorPosition + Vector3.up * (dropHeight * (1f - t));
            if (wallsT != null) wallsT.position = wallsPosition + Vector3.up * (dropHeight * (1f - t));
            yield return null;
        }

        floorT.position = floorPosition;
        if (wallsT != null) wallsT.position = wallsPosition;
        if (plot.blocker != null) plot.blocker.SetActive(false);

        if (plot.sharedWalls != null)
        {
            foreach (Transform wall in plot.sharedWalls)
                if (wall != null) wall.gameObject.SetActive(false);
        }

        ApplyPlotNavigation(plot.plotData.plotNumber);

        Debug.Log($"Plot {plot.plotData.plotNumber} unlocked! Floor and walls expanded.");
    }

    // Plot navigation is baked in the editor. Swapping it avoids a runtime bake.
    private void ApplyPlotNavigation(int plotNumber)
    {
        NavMeshSurface surface = FindAnyObjectByType<NavMeshSurface>();
        var data = Resources.Load<UnityEngine.AI.NavMeshData>("PlotNavigation/Plot" + plotNumber);
        if (surface == null || data == null)
        {
            Debug.LogError("Missing navigation data for plot " + plotNumber);
            return;
        }

        var agents = FindObjectsByType<UnityEngine.AI.NavMeshAgent>(FindObjectsSortMode.None);
        var destinations = new Vector3[agents.Length];
        var hadPath = new bool[agents.Length];
        for (int i = 0; i < agents.Length; i++)
        {
            var agent = agents[i];
            hadPath[i] = agent.enabled && agent.isOnNavMesh && (agent.hasPath || agent.pathPending);
            if (hadPath[i]) destinations[i] = agent.destination;
        }

        // Keep replacement data present throughout the swap.
        var replacement = UnityEngine.AI.NavMesh.AddNavMeshData(data, surface.transform.position, surface.transform.rotation);
        if (!replacement.valid) { Debug.LogError("Could not add plot navigation."); return; }
        surface.RemoveData();
        surface.navMeshData = data;
        surface.AddData();
        replacement.Remove();

        for (int i = 0; i < agents.Length; i++)
        {
            var agent = agents[i];
            if (agent == null || !agent.enabled) continue;
            if (!agent.isOnNavMesh)
            {
                var filter = new UnityEngine.AI.NavMeshQueryFilter
                    { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
                if (UnityEngine.AI.NavMesh.SamplePosition(agent.transform.position, out var hit, 1.5f, filter))
                {
                    agent.enabled = false;
                    agent.transform.position = hit.position;
                    agent.enabled = true;
                }
            }
            if (hadPath[i] && agent.isOnNavMesh && !agent.hasPath && !agent.pathPending)
                agent.SetDestination(destinations[i]);
        }
    }

    public List<bool> GetUnlockedPlotStates()
    {
        var states = new List<bool>(plots.Count);
        foreach (PlotSceneData plot in plots)
            states.Add(plot.isUnlocked);
        return states;
    }

    public void RestoreUnlockedPlotStates(IList<bool> savedStates)
    {
        if (savedStates == null) return;

        bool previousPlotUnlocked = true;
        int highestUnlockedPlot = 0;
        for (int i = 0; i < plots.Count; i++)
        {
            PlotSceneData plot = plots[i];
            bool unlocked = previousPlotUnlocked && i < savedStates.Count && savedStates[i];
            plot.isUnlocked = unlocked;

            if (plot.expansionFloor != null) plot.expansionFloor.SetActive(unlocked);
            if (plot.newWalls != null) plot.newWalls.SetActive(unlocked);
            if (plot.blocker != null) plot.blocker.SetActive(!unlocked);

            if (unlocked)
            {
                if (plot.sharedWalls != null)
                {
                    foreach (Transform wall in plot.sharedWalls)
                        if (wall != null) wall.gameObject.SetActive(false);
                }

                highestUnlockedPlot = plot.plotData != null ? plot.plotData.plotNumber : i + 1;
            }

            previousPlotUnlocked = unlocked;
        }

        if (highestUnlockedPlot > 0)
            ApplyPlotNavigation(highestUnlockedPlot);
    }
    // Helper for the Shop UI
    public bool IsPlotUnlocked(int plotNumber)
    {
        if (plotNumber < 1 || plotNumber > plots.Count) return false;
        return plots[plotNumber - 1].isUnlocked;
    }

    public void BuyPlot1() => BuyPlot(1);
    public void BuyPlot2() => BuyPlot(2);
    public void BuyPlot3() => BuyPlot(3);
}