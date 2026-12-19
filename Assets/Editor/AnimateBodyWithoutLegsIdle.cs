using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class AnimateBodyWithoutLegsIdle
{
    [MenuItem("Tools/Player/Animate Body Without Legs In Idle")]
    public static void Animate()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play mode first.");
        var player = GameObject.Find("Player");
        var rig = player != null ? player.transform.Find("Visual/2D Character") : null;
        var torso = rig != null ? rig.Find("Hips/Torso") : null;
        var lower = rig != null ? rig.Find("Hips/LowerBody") : null;
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Art/Animations/PlayerRig/Idle.anim");
        if (torso == null || lower == null || torso.parent != lower.parent || clip == null)
            throw new InvalidOperationException("Expected body controls or Idle clip not found.");
        float duration = clip.length;
        if (duration <= 0f) throw new InvalidOperationException("Idle has no duration.");
        var controls = new[] { torso, lower };
        var starts = new Vector3[2];
        var bindings = new EditorCurveBinding[2, 3];
        for (int c = 0; c < controls.Length; c++) {
            starts[c] = controls[c].localPosition;
            string path = AnimationUtility.CalculateTransformPath(controls[c], rig);
            for (int i = 0; i < 3; i++) {
                bindings[c, i] = EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalPosition." + "xyz"[i]);
                var existing = AnimationUtility.GetEditorCurve(clip, bindings[c, i]);
                if (existing != null) starts[c][i] = existing.Evaluate(0f);
            }
        }
        Vector3 offset = torso.parent.InverseTransformVector(Vector3.up * .03f);
        string backup = Path.Combine(@"C:\Users\Lenovo\Documents\Codex\2026-12-19\bro\work", "Idle-before-body-bob-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".anim");
        File.Copy(AssetDatabase.GetAssetPath(clip), backup, false);
        Undo.RecordObject(clip, "Animate body without legs");
        for (int c = 0; c < controls.Length; c++) {
            for (int i = 0; i < 3; i++) {
                float start = starts[c][i];
                var curve = new AnimationCurve(
                    new Keyframe(0f, start, 0f, 0f),
                    new Keyframe(duration * .5f, start + offset[i], 0f, 0f),
                    new Keyframe(duration, start, 0f, 0f));
                AnimationUtility.SetEditorCurve(clip, bindings[c, i], curve);
            }
        }
        EditorUtility.SetDirty(clip);
        AssetDatabase.SaveAssets();
        Debug.Log("Idle body now bobs vertically by 0.03 units; leg curves unchanged. Backup: " + backup);
    }
}
