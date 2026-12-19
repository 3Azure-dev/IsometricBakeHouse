using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.U2D.Animation;

public static class AddLowerBodyBone
{
    [MenuItem("Tools/Player/Add Lower Body Bone")]
    public static void Add()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play mode first.");
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/IngredientWorld_Bread.unity")
            throw new InvalidOperationException("Open IngredientWorld_Bread first.");
        var player = GameObject.Find("Player");
        var rig = player != null ? player.transform.Find("Visual/2D Character") : null;
        var hips = rig != null ? rig.Find("Hips") : null;
        var sprite = rig != null ? rig.Find("lower body") : null;
        var skin = sprite != null ? sprite.GetComponent<SpriteSkin>() : null;
        if (hips == null || skin == null || hips.Find("LowerBody") != null)
            throw new InvalidOperationException("Expected rig not found, or LowerBody already exists.");
        var bones = skin.boneTransforms;
        if (bones == null || bones.Length != 1 || bones[0] != hips)
            throw new InvalidOperationException("Lower-body skin is not bound to Hips as expected. No changes made.");
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save the scene.");
        string backup = Path.Combine(@"C:\Users\Lenovo\Documents\Codex\2026-12-19\bro\work", "lower-body-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(backup);
        File.Copy(scene.path, Path.Combine(backup, Path.GetFileName(scene.path)), false);
        if (File.Exists(scene.path + ".meta")) File.Copy(scene.path + ".meta", Path.Combine(backup, Path.GetFileName(scene.path) + ".meta"), false);

        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Add lower body control");
        var go = new GameObject("LowerBody");
        Undo.RegisterCreatedObjectUndo(go, "Add lower body control");
        Undo.SetTransformParent(go.transform, hips, "Parent lower body control");
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        Undo.RecordObject(skin, "Link lower body control");
        skin.autoRebind = false;
        var state = skin.SetBoneTransforms(new[] { go.transform });
        if (state != SpriteSkinState.Ready) {
            Undo.RevertAllDownToGroup(group);
            throw new InvalidOperationException("Lower-body skin failed validation. Changes reverted.");
        }
        PrefabUtility.RecordPrefabInstancePropertyModifications(skin);
        EditorUtility.SetDirty(skin);
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save the scene.");
        Undo.CollapseUndoOperations(group);
        Selection.activeGameObject = go;
        Debug.Log("LowerBody control added and linked to the lower-body sprite. Backup: " + backup);
    }
}
