using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class RenamePlayerBodyBones
{
    [MenuItem("Tools/Player/Name Body Bones")]
    public static void Rename()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play mode first.");
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/IngredientWorld_Bread.unity")
            throw new InvalidOperationException("Open IngredientWorld_Bread first.");
        var player = GameObject.Find("Player");
        var rig = player != null ? player.transform.Find("Visual/2D Character") : null;
        if (rig == null) throw new InvalidOperationException("Player rig not found.");
        var names = new Dictionary<string, string> {
            {"bone_1", "Hips"}, {"bone_2", "Torso"}, {"bone_3", "Head"}, {"bone_4", "Hat"},
            {"bone_5", "RightArm"}, {"bone_6", "RightForearm"},
            {"bone_7", "RightLeg"}, {"bone_14", "RightLowerLeg"},
            {"bone_8", "LeftLeg"}, {"bone_13", "LeftLowerLeg"},
            {"bone_9", "LeftArm"}, {"bone_10", "LeftForearm"}
        };
        var all = rig.GetComponentsInChildren<Transform>(true);
        var targets = new Dictionary<Transform, string>();
        foreach (var pair in names) {
            var matches = all.Where(t => t.name == pair.Key).ToArray();
            if (matches.Length != 1) throw new InvalidOperationException("Expected one " + pair.Key + ".");
            if (all.Any(t => t.name == pair.Value)) throw new InvalidOperationException("Name already exists: " + pair.Value);
            targets.Add(matches[0], pair.Value);
        }
        var animator = rig.GetComponent<Animator>();
        if (animator == null || animator.runtimeAnimatorController == null)
            throw new InvalidOperationException("Rig Animator missing.");
        var clips = animator.runtimeAnimatorController.animationClips.Distinct().ToArray();
        if (clips.Length == 0 || clips.Any(c => !AssetDatabase.GetAssetPath(c).StartsWith("Assets/Art/Animations/PlayerRig/")))
            throw new InvalidOperationException("Unexpected animation clips; no changes made.");

        if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save scene.");
        string backup = Path.Combine(@"C:\Users\Lenovo\Documents\Codex\2026-12-19\bro\work", "bone-rename-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(backup);
        foreach (string path in clips.Select(AssetDatabase.GetAssetPath).Concat(new[] { scene.path })) {
            File.Copy(path, Path.Combine(backup, Path.GetFileName(path)), false);
            if (File.Exists(path + ".meta")) File.Copy(path + ".meta", Path.Combine(backup, Path.GetFileName(path) + ".meta"), false);
        }
        var oldPaths = all.ToDictionary(t => t, t => AnimationUtility.CalculateTransformPath(t, rig));
        if (oldPaths.Values.Distinct().Count() != oldPaths.Count)
            throw new InvalidOperationException("Duplicate hierarchy paths; no bones were renamed.");
        foreach (var pair in targets) {
            Undo.RecordObject(pair.Key.gameObject, "Name body bones");
            pair.Key.name = pair.Value;
            PrefabUtility.RecordPrefabInstancePropertyModifications(pair.Key.gameObject);
        }
        var paths = all.ToDictionary(t => oldPaths[t], t => AnimationUtility.CalculateTransformPath(t, rig));
        foreach (var clip in clips) {
            var floats = AnimationUtility.GetCurveBindings(clip)
                .Where(b => paths.ContainsKey(b.path) && paths[b.path] != b.path)
                .Select(b => new { binding = b, curve = AnimationUtility.GetEditorCurve(clip, b) }).ToArray();
            var objects = AnimationUtility.GetObjectReferenceCurveBindings(clip)
                .Where(b => paths.ContainsKey(b.path) && paths[b.path] != b.path)
                .Select(b => new { binding = b, curve = AnimationUtility.GetObjectReferenceCurve(clip, b) }).ToArray();
            foreach (var item in floats) AnimationUtility.SetEditorCurve(clip, item.binding, null);
            foreach (var item in objects) AnimationUtility.SetObjectReferenceCurve(clip, item.binding, null);
            foreach (var item in floats) {
                var binding = item.binding; binding.path = paths[binding.path];
                AnimationUtility.SetEditorCurve(clip, binding, item.curve);
            }
            foreach (var item in objects) {
                var binding = item.binding; binding.path = paths[binding.path];
                AnimationUtility.SetObjectReferenceCurve(clip, binding, item.curve);
            }
            EditorUtility.SetDirty(clip);
        }
        EditorUtility.SetDirty(rig.gameObject);
        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save renamed scene.");
        Selection.activeGameObject = rig.gameObject;
        Debug.Log("Named " + targets.Count + " body bones and updated " + clips.Length + " animation clips. Backup: " + backup);
    }
}
