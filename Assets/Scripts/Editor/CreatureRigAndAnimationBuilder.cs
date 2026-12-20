using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.U2D;
using UnityEngine.U2D.Animation;

public static class CreatureRigAndAnimationBuilder
{
    const string AnimationFolder = "Assets/Art/Animations";
    const string CreatureFolder = "Assets/Prefabs/Creatures";
    const string BaseControllerPath = AnimationFolder + "/AC_Flour.controller";
    static readonly string[] CreatureNames =
    {
        "Flour", "Egg", "Dough", "Cheese", "Butter", "Seeds", "Sugar", "TomatoSauce", "Yeast"
    };

    sealed class BoneSpec
    {
        public string name;
        public int parent;
        public Vector2 position;
        public float length;

        public BoneSpec(string name, int parent, Vector2 position, float length)
        {
            this.name = name;
            this.parent = parent;
            this.position = position;
            this.length = length;
        }
    }

    [MenuItem("Tools/Creatures/3 - Rig Creatures and Build Idle Run Jump")]
    public static void BuildAll()
    {
        try
        {
            RigTexture("Assets/Art/2d art/flour.png", "Flour", 150f);
            RigTexture("Assets/Art/2d art/seed.png", "Seeds", 240f);
            RigTexture("Assets/Art/2d art/yeast.png", "Yeast", 150f);

            foreach (string name in CreatureNames)
            {
                AddBoneCurves(name, "Idle", 1.1f, true);
                AnimationClip run = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{AnimationFolder}/{name}_Run.anim");
                AddBoneCurves(name, "Run", run != null ? Mathf.Max(0.2f, run.length) : 0.4f, true);
                AddBoneCurves(name, "Jump", 0.48f, true);
            }

            AnimatorController controller = BuildJumpState();
            if (controller == null)
                return;
            BuildOverrides(controller);
            BuildPrefabRigs(controller);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Creature rigs and Idle/Run/Jump animations built. Player character assets were not changed.");
        }
        catch (System.Exception ex)
        {
            Debug.LogError("Creature rig build stopped: " + ex);
        }
    }

    static void RigTexture(string assetPath, string creatureName, float originalPixelsPerUnit)
    {
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
        {
            Debug.LogWarning($"No texture importer found for {assetPath}; prefab bone setup will still be created.");
            return;
        }

        bool reimport = false;
        if (importer.textureType != TextureImporterType.Sprite)
        {
            importer.textureType = TextureImporterType.Sprite;
            reimport = true;
        }
        if (importer.spriteImportMode != SpriteImportMode.Single)
        {
            importer.spriteImportMode = SpriteImportMode.Single;
            reimport = true;
        }

        if (!Mathf.Approximately(importer.spritePixelsPerUnit, originalPixelsPerUnit))
        {
            importer.spritePixelsPerUnit = originalPixelsPerUnit;
            reimport = true;
        }
        if (!importer.alphaIsTransparency)
        {
            importer.alphaIsTransparency = true;
            reimport = true;
        }
        if (reimport)
            importer.SaveAndReimport();

        importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        var factories = new SpriteDataProviderFactories();
        factories.Init();
        ISpriteEditorDataProvider data = factories.GetSpriteEditorDataProviderFromObject(importer);
        if (data == null)
            throw new System.InvalidOperationException("Sprite Editor data provider unavailable for " + assetPath);
        data.InitSpriteEditorDataProvider();

        SpriteRect[] rects = data.GetSpriteRects();
        if (rects == null || rects.Length != 1)
            throw new System.InvalidOperationException("Expected one sprite in " + assetPath);
        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        rects[0].name = creatureName;
        rects[0].rect = new Rect(0, 0, texture.width, texture.height);
        rects[0].alignment = SpriteAlignment.Center;
        rects[0].pivot = new Vector2(0.5f, 0.5f);
        data.SetSpriteRects(rects);

        GUID spriteId = rects[0].spriteID;
        List<SpriteBone> bones = CreateSpriteBones(creatureName, texture.width, texture.height);
        ISpriteBoneDataProvider boneProvider = data.GetDataProvider<ISpriteBoneDataProvider>();
        ISpriteMeshDataProvider meshProvider = data.GetDataProvider<ISpriteMeshDataProvider>();
        if (boneProvider == null || meshProvider == null)
            throw new System.InvalidOperationException("Sprite bone or mesh provider unavailable for " + assetPath);
        boneProvider.SetBones(spriteId, bones);
        CreateGridMesh(meshProvider, spriteId, texture.width, texture.height, bones);
        data.Apply();
        EditorUtility.SetDirty(importer);
        AssetDatabase.WriteImportSettingsIfDirty(assetPath);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        Debug.Log($"Added {bones.Count} weighted bones to {creatureName} sprite.");
    }

    static List<SpriteBone> CreateSpriteBones(string name, int width, int height)
    {
        Vector2[] points = SpriteBonePositions(name, width, height);
        string[] names = { "Root", "Body", "Head", "UpperArm_L", "Hand_L", "UpperArm_R", "Hand_R", "UpperLeg_L", "Foot_L", "UpperLeg_R", "Foot_R" };
        int[] parents = { -1, 0, 1, 1, 3, 1, 5, 0, 7, 0, 9 };
        var result = new List<SpriteBone>(names.Length);
        for (int i = 0; i < names.Length; i++)
        {
            Vector2 local = parents[i] < 0 ? points[i] : points[i] - points[parents[i]];
            float length = i == 0 ? 0f : Vector2.Distance(points[i], points[parents[i]]);
            result.Add(new SpriteBone
            {
                name = names[i],
                parentId = parents[i],
                position = local,
                rotation = Quaternion.identity,
                length = length,
                color = Color.white,
                guid = GUID.Generate().ToString()
            });
        }
        return result;
    }

    static Vector2[] SpriteBonePositions(string name, int width, int height)
    {
        float sx = width / 512f;
        float sy = height / 512f;
        Vector2[] p;
        if (name == "Flour")
        {
            p = new[] { new Vector2(256, 171), new Vector2(256, 237), new Vector2(278, 300),
                new Vector2(197, 246), new Vector2(170, 230), new Vector2(317, 246), new Vector2(344, 230),
                new Vector2(230, 188), new Vector2(214, 174), new Vector2(282, 188), new Vector2(298, 174) };
        }
        else if (name == "Seeds")
        {
            p = new[] { new Vector2(272, 77), new Vector2(272, 209), new Vector2(271, 310),
                new Vector2(218, 171), new Vector2(193, 137), new Vector2(324, 171), new Vector2(347, 137),
                new Vector2(238, 103), new Vector2(220, 82), new Vector2(304, 103), new Vector2(322, 82) };
        }
        else
        {
            p = new[] { new Vector2(267, 133), new Vector2(267, 230), new Vector2(267, 304),
                new Vector2(188, 230), new Vector2(161, 207), new Vector2(348, 230), new Vector2(375, 207),
                new Vector2(235, 151), new Vector2(219, 137), new Vector2(301, 151), new Vector2(317, 137) };
        }
        for (int i = 0; i < p.Length; i++)
            p[i] = new Vector2(p[i].x * sx, p[i].y * sy);
        return p;
    }

    static void CreateGridMesh(ISpriteMeshDataProvider provider, GUID spriteId, int width, int height, List<SpriteBone> bones)
    {
        const int columns = 17;
        const int rows = 17;
        var vertices = new Vertex2DMetaData[columns * rows];
        var edges = new List<Vector2Int>();
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                int index = y * columns + x;
                Vector2 point = new Vector2(width * x / (float)(columns - 1), height * y / (float)(rows - 1));
                vertices[index] = new Vertex2DMetaData { position = point, boneWeight = CalculateWeight(point, bones) };
                if (x + 1 < columns) edges.Add(new Vector2Int(index, index + 1));
                if (y + 1 < rows) edges.Add(new Vector2Int(index, index + columns));
            }
        }

        var indices = new List<int>((columns - 1) * (rows - 1) * 6);
        for (int y = 0; y < rows - 1; y++)
        {
            for (int x = 0; x < columns - 1; x++)
            {
                int a = y * columns + x;
                int b = a + 1;
                int c = a + columns;
                int d = c + 1;
                indices.Add(a); indices.Add(b); indices.Add(c);
                indices.Add(b); indices.Add(d); indices.Add(c);
            }
        }
        provider.SetVertices(spriteId, vertices);
        provider.SetIndices(spriteId, indices.ToArray());
        provider.SetEdges(spriteId, edges.ToArray());
    }

    static BoneWeight CalculateWeight(Vector2 vertex, List<SpriteBone> bones)
    {
        var nearest = new List<KeyValuePair<int, float>>(bones.Count);
        Vector2[] positions = AbsoluteBonePositions(bones);
        for (int i = 0; i < positions.Length; i++)
        {
            float sqrDistance = (positions[i] - vertex).sqrMagnitude;
            nearest.Add(new KeyValuePair<int, float>(i, 1f / (sqrDistance + 900f)));
        }
        nearest.Sort((a, b) => b.Value.CompareTo(a.Value));
        float total = nearest.Take(4).Sum(x => x.Value);
        return new BoneWeight
        {
            boneIndex0 = nearest[0].Key, weight0 = nearest[0].Value / total,
            boneIndex1 = nearest[1].Key, weight1 = nearest[1].Value / total,
            boneIndex2 = nearest[2].Key, weight2 = nearest[2].Value / total,
            boneIndex3 = nearest[3].Key, weight3 = nearest[3].Value / total
        };
    }

    static Vector2[] AbsoluteBonePositions(List<SpriteBone> bones)
    {
        var points = new Vector2[bones.Count];
        for (int i = 0; i < bones.Count; i++)
            points[i] = bones[i].parentId < 0 ? (Vector2)bones[i].position : points[bones[i].parentId] + (Vector2)bones[i].position;
        return points;
    }

    static AnimatorController BuildJumpState()
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(BaseControllerPath);
        if (controller == null)
        {
            Debug.LogError("AC_Flour.controller is missing; creature animation controller was not changed.");
            return null;
        }

        if (!controller.parameters.Any(p => p.name == "IsJumping"))
            controller.AddParameter("IsJumping", AnimatorControllerParameterType.Bool);

        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState idle = FindState(machine, "Idle");
        AnimatorState run = FindState(machine, "Run");
        if (idle == null || run == null)
        {
            Debug.LogError("AC_Flour needs its existing Idle and Run states before adding Jump.");
            return null;
        }

        AnimationClip jumpClip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{AnimationFolder}/Flour_Jump.anim");
        AnimatorState jump = FindState(machine, "Jump") ?? machine.AddState("Jump", new Vector3(375, 65, 0));
        jump.motion = jumpClip;
        foreach (AnimatorStateTransition transition in machine.anyStateTransitions.ToArray())
            if (transition.destinationState == jump) machine.RemoveAnyStateTransition(transition);
        var toJump = machine.AddAnyStateTransition(jump);
        ConfigureTransition(toJump, 0.08f);
        toJump.canTransitionToSelf = false;
        toJump.AddCondition(AnimatorConditionMode.If, 0, "IsJumping");

        foreach (AnimatorStateTransition transition in jump.transitions.ToArray())
            jump.RemoveTransition(transition);
        var toRun = jump.AddTransition(run);
        ConfigureTransition(toRun, 0.08f);
        toRun.AddCondition(AnimatorConditionMode.IfNot, 0, "IsJumping");
        toRun.AddCondition(AnimatorConditionMode.If, 0, "IsRunning");
        var toIdle = jump.AddTransition(idle);
        ConfigureTransition(toIdle, 0.08f);
        toIdle.AddCondition(AnimatorConditionMode.IfNot, 0, "IsJumping");
        toIdle.AddCondition(AnimatorConditionMode.IfNot, 0, "IsRunning");

        EditorUtility.SetDirty(controller);
        return controller;
    }

    static AnimatorState FindState(AnimatorStateMachine machine, string name)
        => machine.states.Select(x => x.state).FirstOrDefault(s => s.name == name);

    static void ConfigureTransition(AnimatorStateTransition transition, float duration)
    {
        transition.hasExitTime = false;
        transition.hasFixedDuration = true;
        transition.duration = duration;
        transition.canTransitionToSelf = false;
    }

    static void BuildOverrides(AnimatorController controller)
    {
        foreach (string name in CreatureNames)
        {
            if (name == "Flour") continue;
            string path = $"{AnimationFolder}/AOC_{name}.overrideController";
            AnimatorOverrideController aoc = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(path);
            if (aoc == null)
            {
                aoc = new AnimatorOverrideController(controller);
                AssetDatabase.CreateAsset(aoc, path);
            }
            aoc.runtimeAnimatorController = controller;
            var pairs = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            aoc.GetOverrides(pairs);
            for (int i = 0; i < pairs.Count; i++)
            {
                AnimationClip original = pairs[i].Key;
                if (original == null) continue;
                string replacementPath = original.name == "Flour_Jump"
                    ? $"{AnimationFolder}/{name}_Jump.anim"
                    : null;
                if (replacementPath == null) continue;
                AnimationClip replacement = AssetDatabase.LoadAssetAtPath<AnimationClip>(replacementPath);
                if (replacement != null)
                    pairs[i] = new KeyValuePair<AnimationClip, AnimationClip>(original, replacement);
            }
            aoc.ApplyOverrides(pairs);
            EditorUtility.SetDirty(aoc);
        }
    }

    static void BuildPrefabRigs(AnimatorController controller)
    {
        foreach (string name in CreatureNames)
        {
            string path = $"{CreatureFolder}/Creature_{name}.prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogWarning($"Creature prefab not found: {path}");
                continue;
            }

            GameObject contents = PrefabUtility.LoadPrefabContents(path);
            try
            {
                Transform visual = contents.transform.Find("VisualRoot");
                if (visual == null)
                {
                    Debug.LogWarning($"{path} has no VisualRoot; skipped.");
                    continue;
                }
                SpriteRenderer renderer = visual.GetComponent<SpriteRenderer>();
                if (renderer != null && name == "Flour") renderer.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/2d art/flour.png");
                if (renderer != null && name == "Seeds") renderer.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/2d art/seed.png");
                if (renderer != null && name == "Yeast") renderer.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/2d art/yeast.png");

                Sprite sprite = renderer != null ? renderer.sprite : null;
                SpriteBone[] spriteBones = sprite != null ? sprite.GetBones() : null;
                bool hasRiggedSprite = spriteBones != null && spriteBones.Length > 0;
                Transform oldRoot = visual.Find("Root");
                if (oldRoot != null) Object.DestroyImmediate(oldRoot.gameObject);

                Transform[] transforms;
                if (hasRiggedSprite)
                {
                    transforms = CreateTransformsFromSpriteBones(visual, spriteBones);
                    SpriteSkin skin = visual.GetComponent<SpriteSkin>();
                    if (skin == null) skin = visual.gameObject.AddComponent<SpriteSkin>();
                    skin.SetRootTransform(visual);
                    skin.SetBoneTransforms(transforms);
                    skin.boundsMode = BoundsMode.VertexBased;
                    skin.alwaysUpdate = true;
                }
                else
                {
                    transforms = CreateFallbackBoneHierarchy(visual, name);
                    if (renderer != null && sprite == null)
                        Debug.LogWarning($"{name} has no source sprite assigned; its named bones are prepared, but cannot deform artwork until the sprite is restored.");
                }

                Animator animator = visual.GetComponent<Animator>();
                if (animator != null)
                {
                    RuntimeAnimatorController assigned = name == "Flour"
                        ? (RuntimeAnimatorController)controller
                        : AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>($"{AnimationFolder}/AOC_{name}.overrideController");
                    if (assigned != null) animator.runtimeAnimatorController = assigned;
                }
                PrefabUtility.SaveAsPrefabAsset(contents, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }
    }

    static Transform[] CreateTransformsFromSpriteBones(Transform visual, SpriteBone[] bones)
    {
        var transforms = new Transform[bones.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            Transform parent = bones[i].parentId >= 0 ? transforms[bones[i].parentId] : visual;
            GameObject boneObject = new GameObject(bones[i].name);
            Transform bone = boneObject.transform;
            bone.SetParent(parent, false);
            bone.localPosition = bones[i].position;
            bone.localRotation = bones[i].rotation;
            bone.localScale = Vector3.one;
            transforms[i] = bone;
        }
        return transforms;
    }

    static Transform[] CreateFallbackBoneHierarchy(Transform visual, string name)
    {
        string[] names = { "Root", "Body", "Head", "UpperArm_L", "Hand_L", "UpperArm_R", "Hand_R", "UpperLeg_L", "Foot_L", "UpperLeg_R", "Foot_R" };
        int[] parents = { -1, 0, 1, 1, 3, 1, 5, 0, 7, 0, 9 };
        Vector3[] positions =
        {
            new Vector3(0f, -0.65f, 0f), new Vector3(0f, 0.55f, 0f), new Vector3(0f, 0.42f, 0f),
            new Vector3(-0.34f, 0.02f, 0f), new Vector3(-0.18f, -0.02f, 0f),
            new Vector3(0.34f, 0.02f, 0f), new Vector3(0.18f, -0.02f, 0f),
            new Vector3(-0.18f, 0.06f, 0f), new Vector3(-0.05f, -0.10f, 0f),
            new Vector3(0.18f, 0.06f, 0f), new Vector3(0.05f, -0.10f, 0f)
        };
        if (name == "Flour" || name == "Seeds" || name == "Yeast")
            Debug.LogWarning($"{name} sprite bone metadata was not found after import; created transform bones only.");
        var transforms = new Transform[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            Transform parent = parents[i] >= 0 ? transforms[parents[i]] : visual;
            GameObject go = new GameObject(names[i]);
            Transform bone = go.transform;
            bone.SetParent(parent, false);
            bone.localPosition = positions[i];
            transforms[i] = bone;
        }
        return transforms;
    }

    [MenuItem("Tools/Creatures/4 - Improve Seeds and Yeast Run")]
    public static void ImproveSeedAndYeastRun()
    {
        ImproveRunClip("Seeds", 25f, 22f, 6f);
        ImproveRunClip("Yeast", 25f, 22f, 6f);
        AssetDatabase.SaveAssets();
        Debug.Log("Updated only the Seeds and Yeast run cycles. Flour animations were left unchanged.");
    }

    static void ImproveRunClip(string creature, float legSwing, float armSwing, float tipSwing)
    {
        string path = $"{AnimationFolder}/{creature}_Run.anim";
        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null)
        {
            Debug.LogError($"Run clip not found: {path}");
            return;
        }

        // Strip root squash, hop, and body/head tilt so only the limbs animate.
        var bodyBindings = AnimationUtility.GetCurveBindings(clip)
            .Where(binding => binding.type == typeof(Transform) &&
                (string.IsNullOrEmpty(binding.path) || binding.path == "Root/Body" || binding.path == "Root/Body/Head"))
            .ToArray();
        foreach (EditorCurveBinding binding in bodyBindings)
            AnimationUtility.SetEditorCurve(clip, binding, null);
        float length = Mathf.Max(0.2f, clip.length);
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = true;
        AnimationUtility.SetAnimationClipSettings(clip, settings);


        // Opposite arm and leg pairs make a clear alternating running stride.
        SetBoneCurve(clip, "Root/Body/UpperArm_L", "localEulerAnglesRaw.z", RunCycle(length, -armSwing, armSwing));
        SetBoneCurve(clip, "Root/Body/UpperArm_L/Hand_L", "localEulerAnglesRaw.z", RunCycle(length, -tipSwing, tipSwing));
        SetBoneCurve(clip, "Root/Body/UpperArm_R", "localEulerAnglesRaw.z", RunCycle(length, armSwing, -armSwing));
        SetBoneCurve(clip, "Root/Body/UpperArm_R/Hand_R", "localEulerAnglesRaw.z", RunCycle(length, tipSwing, -tipSwing));
        SetBoneCurve(clip, "Root/UpperLeg_L", "localEulerAnglesRaw.z", RunCycle(length, legSwing, -legSwing));
        SetBoneCurve(clip, "Root/UpperLeg_L/Foot_L", "localEulerAnglesRaw.z", RunCycle(length, -tipSwing, tipSwing));
        SetBoneCurve(clip, "Root/UpperLeg_R", "localEulerAnglesRaw.z", RunCycle(length, -legSwing, legSwing));
        SetBoneCurve(clip, "Root/UpperLeg_R/Foot_R", "localEulerAnglesRaw.z", RunCycle(length, tipSwing, -tipSwing));
        EditorUtility.SetDirty(clip);
    }

    static AnimationCurve RunCycle(float length, float firstStride, float secondStride)
        => Curve((0, firstStride), (length * .25f, 0), (length * .5f, secondStride), (length * .75f, 0), (length, firstStride));
    static void AddBoneCurves(string creature, string state, float length, bool loop)
    {
        string path = $"{AnimationFolder}/{creature}_{state}.anim";
        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null)
        {
            clip = new AnimationClip { name = $"{creature}_{state}", frameRate = 60f };
            AssetDatabase.CreateAsset(clip, path);
        }
        clip.frameRate = 60f;
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);

        float half = length * 0.5f;
        bool keepTorsoStill = creature == "Seeds" || creature == "Yeast";
        float motionScale = creature == "Flour" ? 0.55f : (keepTorsoStill ? 0.5f : 1f);
        if (keepTorsoStill)
        {
            var torsoBindings = AnimationUtility.GetCurveBindings(clip)
                .Where(binding => binding.type == typeof(Transform) &&
                    (binding.path == "Root/Body" || binding.path == "Root/Body/Head"))
                .ToArray();
            foreach (EditorCurveBinding binding in torsoBindings)
                AnimationUtility.SetEditorCurve(clip, binding, null);
        }
        if (state == "Idle")
        {
            if (!keepTorsoStill) SetBoneCurve(clip, "Root/Body", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, 0), (length * .25f, 2), (half, -1), (length * .75f, 1), (length, 0)), motionScale));
            if (!keepTorsoStill) SetBoneCurve(clip, "Root/Body/Head", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, 0), (half, -1.5f), (length, 0)), motionScale));
            SetBoneCurve(clip, "Root/Body/UpperArm_L", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, -2), (half, 2), (length, -2)), motionScale));
            SetBoneCurve(clip, "Root/Body/UpperArm_R", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, 2), (half, -2), (length, 2)), motionScale));
            SetBoneCurve(clip, "Root/UpperLeg_L", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, 1), (half, -1), (length, 1)), motionScale));
            SetBoneCurve(clip, "Root/UpperLeg_R", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, -1), (half, 1), (length, -1)), motionScale));
        }
        else if (state == "Run")
        {
            if (!keepTorsoStill) SetBoneCurve(clip, "Root/Body", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, -3), (half, 3), (length, -3)), motionScale));
            if (!keepTorsoStill) SetBoneCurve(clip, "Root/Body/Head", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, 2), (half, -2), (length, 2)), motionScale));
            SetBoneCurve(clip, "Root/Body/UpperArm_L", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, -26), (half, 26), (length, -26)), motionScale));
            SetBoneCurve(clip, "Root/Body/UpperArm_L/Hand_L", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, -8), (half, 8), (length, -8)), motionScale));
            SetBoneCurve(clip, "Root/Body/UpperArm_R", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, 26), (half, -26), (length, 26)), motionScale));
            SetBoneCurve(clip, "Root/Body/UpperArm_R/Hand_R", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, 8), (half, -8), (length, 8)), motionScale));
            SetBoneCurve(clip, "Root/UpperLeg_L", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, 32), (half, -32), (length, 32)), motionScale));
            SetBoneCurve(clip, "Root/UpperLeg_L/Foot_L", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, -10), (half, 10), (length, -10)), motionScale));
            SetBoneCurve(clip, "Root/UpperLeg_R", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, -32), (half, 32), (length, -32)), motionScale));
            SetBoneCurve(clip, "Root/UpperLeg_R/Foot_R", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, 10), (half, -10), (length, 10)), motionScale));
        }
        else
        {
            length = 0.48f;
            if (!keepTorsoStill) SetBoneCurve(clip, "Root/Body", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, 0), (length * .3f, -5), (length * .7f, 3), (length, 0)), motionScale));
            if (!keepTorsoStill) SetBoneCurve(clip, "Root/Body/Head", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, 0), (length * .5f, 3), (length, 0)), motionScale));
            SetBoneCurve(clip, "Root/Body/UpperArm_L", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, -18), (length * .5f, -42), (length, -18)), motionScale));
            SetBoneCurve(clip, "Root/Body/UpperArm_R", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, 18), (length * .5f, 42), (length, 18)), motionScale));
            SetBoneCurve(clip, "Root/UpperLeg_L", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, 14), (length * .5f, 30), (length, 14)), motionScale));
            SetBoneCurve(clip, "Root/UpperLeg_R", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, -14), (length * .5f, -30), (length, -14)), motionScale));
            SetBoneCurve(clip, "Root/UpperLeg_L/Foot_L", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, 0), (length * .5f, -15), (length, 0)), motionScale));
            SetBoneCurve(clip, "Root/UpperLeg_R/Foot_R", "localEulerAnglesRaw.z", ScaleCurve(Curve((0, 0), (length * .5f, 15), (length, 0)), motionScale));
        }
        EditorUtility.SetDirty(clip);
    }

    static AnimationCurve ScaleCurve(AnimationCurve curve, float factor)
    {
        Keyframe[] keys = curve.keys;
        for (int i = 0; i < keys.Length; i++)
        {
            Keyframe key = keys[i];
            key.value *= factor;
            key.inTangent *= factor;
            key.outTangent *= factor;
            keys[i] = key;
        }
        curve.keys = keys;
        return curve;
    }
    static void SetBoneCurve(AnimationClip clip, string path, string property, AnimationCurve curve)
        => AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), property), curve);

    static AnimationCurve Curve(params (float time, float value)[] keys)
    {
        var frames = new Keyframe[keys.Length];
        for (int i = 0; i < keys.Length; i++) frames[i] = new Keyframe(keys[i].time, keys[i].value);
        var curve = new AnimationCurve(frames);
        for (int i = 0; i < curve.length; i++) curve.SmoothTangents(i, 0f);
        return curve;
    }
}
