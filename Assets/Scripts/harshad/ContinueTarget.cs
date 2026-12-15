using UnityEngine;
public static class ContinueTarget
{
    public static string LastScene = "Bakery";

    public static bool IsHunt
    {
        get { return LastScene != null && LastScene.StartsWith("IngredientWorld_"); }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        LastScene = "Bakery";
    }
}