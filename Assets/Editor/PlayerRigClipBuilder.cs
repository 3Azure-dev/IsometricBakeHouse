using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class PlayerRigClipBuilder
{
    private const string Folder = "Assets/Art/Animations/PlayerRig";
    private static readonly int[] BoneIds = { 2, 3, 4, 5, 6, 7, 14, 9, 10, 8, 13 };

    // Angles describe offsets from the bind pose in the scene plane.
    private static Dictionary<int, float> Pose(float torso, float head,
        float ra, float rf, float rt, float rs,
        float la, float lf, float lt, float ls)
    {
        return new Dictionary<int, float> {
            { 1, 0 }, { 2, torso }, { 3, head }, { 4, head },
            { 5, ra }, { 6, rf }, { 7, rt }, { 14, rs },
            { 9, la }, { 10, lf }, { 8, lt }, { 13, ls }
        };
    }

    private static AnimationClip MakeClip(string name, float[] times,
        Dictionary<int, float>[] poses, bool loop, Dictionary<int, Transform> bones, Transform root)
    {
        var clip = new AnimationClip { name = name, frameRate = 60f };
        foreach (int id in BoneIds)
        {
            Transform bone = bones[id];
            string path = AnimationUtility.CalculateTransformPath(bone, root);
            int ancestor = 0;
            Transform parent = bone.parent;
            while (parent != null && parent != root)
            {
                foreach (var entry in bones)
                    if (entry.Value == parent) { ancestor = entry.Key; break; }
                if (ancestor != 0) break;
                parent = parent.parent;
            }
            var values = new Quaternion[times.Length];
            for (int k = 0; k < times.Length; k++)
            {
                float angle = poses[k][id] - (ancestor == 0 ? 0f : poses[k][ancestor]);
                values[k] = bone.localRotation * Quaternion.AngleAxis(angle, Vector3.forward);
                if (k > 0 && Quaternion.Dot(values[k - 1], values[k]) < 0)
                    values[k] = new Quaternion(-values[k].x, -values[k].y, -values[k].z, -values[k].w);
            }
            for (int axis = 0; axis < 4; axis++)
            {
                var keys = new Keyframe[times.Length];
                for (int k = 0; k < times.Length; k++)
                    keys[k] = new Keyframe(times[k], values[k][axis]);
                var curve = new AnimationCurve(keys);
                for (int k = 0; k < keys.Length; k++)
                    AnimationUtility.SetKeyLeftTangentMode(curve, k, AnimationUtility.TangentMode.ClampedAuto);
                for (int k = 0; k < keys.Length; k++)
                    AnimationUtility.SetKeyRightTangentMode(curve, k, AnimationUtility.TangentMode.ClampedAuto);
                AnimationUtility.SetEditorCurve(clip,
                    EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalRotation." + "xyzw"[axis]), curve);
            }
        }
        clip.EnsureQuaternionContinuity();
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        AssetDatabase.CreateAsset(clip, Folder + "/" + name + ".anim");
        return clip;
    }

    private static AnimatorStateTransition Link(AnimatorState from, AnimatorState to)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = false;
        t.duration = 0.08f;
        return t;
    }

    [MenuItem("Tools/Player/Create Rig Animations")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play mode first.");
        var player = GameObject.Find("Player");
        var rig = player != null ? player.transform.Find("Visual/2D Character") : null;
        if (rig == null) throw new InvalidOperationException("Player/Visual/2D Character was not found in the open scene.");
        if (AssetDatabase.IsValidFolder(Folder)) throw new InvalidOperationException("PlayerRig already exists. No assets were overwritten.");
        var existing = rig.GetComponent<Animator>();
        if (existing != null && existing.runtimeAnimatorController != null)
            throw new InvalidOperationException("The rig already has an Animator Controller. No changes made.");
        var bones = new Dictionary<int, Transform>();
        var transforms = rig.GetComponentsInChildren<Transform>(true);
        foreach (int id in new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 13, 14 })
        {
            Transform found = null;
            foreach (var tr in transforms)
                if (tr.name == "bone_" + id) {
                    if (found != null) throw new InvalidOperationException("Duplicate bone_" + id);
                    found = tr;
                }
            if (found == null) throw new InvalidOperationException("Missing bone_" + id + ". No assets were created.");
            bones.Add(id, found);
        }
        AssetDatabase.CreateFolder("Assets/Art/Animations", "PlayerRig");
        var neutral = Pose(0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        var idle = MakeClip("Idle", new[] { 0f, .5f, 1f }, new[] {
            neutral, Pose(1.5f, -1, 2, 3, 0, 0, -2, -1, 0, 0), neutral
        }, true, bones, rig);
        var strideA = Pose(-8, -2, -30, -15, 34, 12, 28, 43, -30, -70);
        var strideB = Pose(-8, -2, 28, 43, -30, -70, -30, -15, 34, 12);
        var run = MakeClip("Run", new[] { 0f, .16f, .32f, .48f, .64f }, new[] {
            strideA, Pose(-10, -3, 0, 18, 5, -32, 4, 22, -5, -48),
            strideB, Pose(-10, -3, 4, 22, -5, -48, 0, 18, 5, -32), strideA
        }, true, bones, rig);
        var jump = MakeClip("Jump", new[] { 0f, .15f, .38f, .64f }, new[] {
            Pose(-8, -2, -15, 0, 15, -25, -15, 0, 15, -25),
            Pose(-4, 2, 65, 75, 0, 0, 65, 75, 0, 0),
            Pose(-6, 0, 25, 45, 28, -30, 25, 45, 20, -40),
            Pose(-3, 0, -8, 5, 8, -12, -8, 5, -5, -20)
        }, false, bones, rig);
        var attack = MakeClip("Attack", new[] { 0f, .12f, .25f, .48f }, new[] {
            neutral, Pose(10, 3, -35, -20, 5, -5, 12, 20, -5, -12),
            Pose(-14, -5, 75, 80, 12, 2, -20, -12, -12, -25), neutral
        }, false, bones, rig);
        var controller = AnimatorController.CreateAnimatorControllerAtPath(Folder + "/PlayerRig.controller");
        controller.AddParameter("IsRunning", AnimatorControllerParameterType.Bool);
        controller.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);
        controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
        var machine = controller.layers[0].stateMachine;
        var idleState = machine.AddState("Idle"); idleState.motion = idle; machine.defaultState = idleState;
        var runState = machine.AddState("Run"); runState.motion = run;
        var jumpState = machine.AddState("Jump"); jumpState.motion = jump;
        var attackState = machine.AddState("Attack"); attackState.motion = attack;
        Link(idleState, runState).AddCondition(AnimatorConditionMode.If, 0, "IsRunning");
        Link(runState, idleState).AddCondition(AnimatorConditionMode.IfNot, 0, "IsRunning");
        Link(idleState, jumpState).AddCondition(AnimatorConditionMode.IfNot, 0, "IsGrounded");
        Link(runState, jumpState).AddCondition(AnimatorConditionMode.IfNot, 0, "IsGrounded");
        var landRun = Link(jumpState, runState);
        landRun.AddCondition(AnimatorConditionMode.If, 0, "IsGrounded");
        landRun.AddCondition(AnimatorConditionMode.If, 0, "IsRunning");
        var landIdle = Link(jumpState, idleState);
        landIdle.AddCondition(AnimatorConditionMode.If, 0, "IsGrounded");
        landIdle.AddCondition(AnimatorConditionMode.IfNot, 0, "IsRunning");
        var startAttack = machine.AddAnyStateTransition(attackState);
        startAttack.hasExitTime = false; startAttack.duration = .04f;
        startAttack.canTransitionToSelf = false;
        startAttack.AddCondition(AnimatorConditionMode.If, 0, "Attack");
        foreach (var dest in new[] { idleState, runState, jumpState })
        {
            var end = attackState.AddTransition(dest);
            end.hasExitTime = true; end.exitTime = .9f; end.duration = .06f;
            end.AddCondition(dest == jumpState ? AnimatorConditionMode.IfNot : AnimatorConditionMode.If, 0, "IsGrounded");
            if (dest != jumpState)
                end.AddCondition(dest == runState ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0, "IsRunning");
        }
        var animator = existing != null ? existing : Undo.AddComponent<Animator>(rig.gameObject);
        Undo.RecordObject(animator, "Assign player animations");
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
        if (rig.GetComponent<PlayerRigAnimation>() == null) Undo.AddComponent<PlayerRigAnimation>(rig.gameObject);
        PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
        EditorSceneManager.MarkSceneDirty(rig.gameObject.scene);
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = rig.gameObject;
        Debug.Log("Player rig clips created. Call PlayerRigAnimation.PlayAttack() from the accepted attack action.");
    }
}
