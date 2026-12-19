using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class AnimateLowerBodyIdle
{
    [MenuItem("Tools/Player/Correct LowerBody Vertical Motion")]
    public static void Animate()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play mode first.");
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Art/Animations/PlayerRig/Idle.anim");
        if (clip == null) throw new InvalidOperationException("Idle clip not found.");
        var player = GameObject.Find("Player");
        var rig = player != null ? player.transform.Find("Visual/2D Character") : null;
        var lower = rig != null ? rig.Find("Hips/LowerBody") : null;
        if (lower == null || lower.parent == null) throw new InvalidOperationException("LowerBody not found.");
        var bindings = new EditorCurveBinding[3];
        var start = new Vector3();
        for (int i = 0; i < 3; i++) {
            bindings[i] = EditorCurveBinding.FloatCurve("Hips/LowerBody", typeof(Transform), "m_LocalPosition." + "xyz"[i]);
            var curve = AnimationUtility.GetEditorCurve(clip, bindings[i]);
            if (curve == null || curve.length == 0) throw new InvalidOperationException("LowerBody position not found.");
            start[i] = curve.Evaluate(0f);
        }
        float duration = clip.length;
        if (duration <= 0f) throw new InvalidOperationException("Idle has no duration.");
        // Position curves are in the parent's space. Convert world-up into that space.
        Vector3 offset = lower.parent.InverseTransformVector(Vector3.up * .06f);
        string backup = Path.Combine(@"C:\Users\Lenovo\Documents\Codex\2026-12-19\bro\work", "Idle-before-bob-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".anim");
        File.Copy(AssetDatabase.GetAssetPath(clip), backup, false);
        Undo.RecordObject(clip, "Animate lower body in Idle");
        for (int i = 0; i < 3; i++) {
            var bob = new AnimationCurve(
                new Keyframe(0f, start[i], 0f, 0f),
                new Keyframe(duration * .5f, start[i] + offset[i], 0f, 0f),
                new Keyframe(duration, start[i], 0f, 0f));
            AnimationUtility.SetEditorCurve(clip, bindings[i], bob);
        }
        EditorUtility.SetDirty(clip);
        AssetDatabase.SaveAssets();
        Debug.Log("LowerBody Idle now has a smooth up-and-down loop. Backup: " + backup);
    }
}
