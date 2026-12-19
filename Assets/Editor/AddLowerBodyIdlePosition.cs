using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class AddLowerBodyIdlePosition
{
    [MenuItem("Tools/Player/Add LowerBody Position To Idle")]
    public static void Add()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play mode first.");
        var player = GameObject.Find("Player");
        var rig = player != null ? player.transform.Find("Visual/2D Character") : null;
        var lower = rig != null ? rig.Find("Hips/LowerBody") : null;
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Art/Animations/PlayerRig/Idle.anim");
        if (lower == null || clip == null) throw new InvalidOperationException("LowerBody or Idle was not found.");
        string path = AnimationUtility.CalculateTransformPath(lower, rig);
        string[] axes = { "x", "y", "z" };
        foreach (var axis in axes) {
            var binding = EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalPosition." + axis);
            if (AnimationUtility.GetEditorCurve(clip, binding) != null)
                throw new InvalidOperationException("LowerBody position already exists. No changes made.");
        }
        string backup = Path.Combine(@"C:\Users\Lenovo\Documents\Codex\2026-12-19\bro\work", "Idle-before-lower-body-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".anim");
        File.Copy(AssetDatabase.GetAssetPath(clip), backup, false);
        Undo.RecordObject(clip, "Add LowerBody position to Idle");
        float duration = Mathf.Max(clip.length, 1f / clip.frameRate);
        for (int i = 0; i < 3; i++) {
            var binding = EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalPosition." + axes[i]);
            float value = lower.localPosition[i];
            AnimationUtility.SetEditorCurve(clip, binding, AnimationCurve.Constant(0f, duration, value));
        }
        EditorUtility.SetDirty(clip);
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = rig.gameObject;
        Debug.Log("LowerBody position added to Idle. Backup: " + backup);
    }
}
