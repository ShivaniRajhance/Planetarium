#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Sets up the MetaPerson avatar (Assets/Planetarium/Avatar/avatar/model.fbx):
///  1. Humanoid rig, textures extracted, URP materials (hair double-sided with cut-out edges).
///  2. Places it in Earth Visit > Her Spot (replacing the placeholder), real height, facing him,
///     with AvatarLife (relaxed pose, breathing, looks at him, waves).
/// Runs once by itself; again with Tools > Planetarium > Set Up My Avatar. Log: Logs/AvatarSetup.txt
/// </summary>
[InitializeOnLoad]
public static class AvatarSetup
{
    const int Version = 3;
    const string VersionFile = "Library/PlanetariumAvatarSetup.version";
    const string ModelPath = "Assets/Planetarium/Avatar/avatar/model.fbx";
    const string TextureFolder = "Assets/Planetarium/Avatar/avatar/Textures";
    const string MaterialFolder = "Assets/Planetarium/Avatar/avatar/Materials";
    const string ScenePath = "Assets/Planetarium/Scenes/Planetarium/Planetarium.unity";
    const string AvatarName = "My Avatar";
    const float TargetHeight = 1.65f;

    // texture name prefixes in the MetaPerson export, and words that identify their material
    static readonly (string prefix, string[] words)[] Parts =
    {
        ("HairCard0", new[] { "hair" }),
        ("AvatarEyes", new[] { "eye" }),
        ("AvatarTeeth", new[] { "teeth", "tooth", "mouth" }),
        ("AvatarHeadFemale", new[] { "head", "face" }),
        ("AvatarBodyFemale", new[] { "body", "skin" }),
        ("jacket_Arteni", new[] { "jacket", "top", "shirt", "outfit" }),
        ("jeans_AYGER", new[] { "jeans", "pants", "bottom", "trouser" }),
        ("sneakers_AZAT", new[] { "sneaker", "shoe", "boot" }),
    };

    static double runAt;

    static AvatarSetup()
    {
        if (File.Exists(VersionFile) && File.ReadAllText(VersionFile).Trim() == Version.ToString()) return;
        runAt = EditorApplication.timeSinceStartup + 9;   // after the intro builder
        EditorApplication.update += WaitThenRun;
    }

    static void WaitThenRun()
    {
        if (EditorApplication.timeSinceStartup < runAt) return;
        EditorApplication.update -= WaitThenRun;
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        for (int i = 0; i < EditorSceneManager.sceneCount; i++)
            if (EditorSceneManager.GetSceneAt(i).isDirty)
            {
                Log("Not run automatically: the open scene has unsaved changes. Save, then use Tools > Planetarium > Set Up My Avatar.\n");
                return;
            }
        Run();
    }

    [MenuItem("Tools/Planetarium/Set Up My Avatar")]
    public static void RunFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Run();
    }

    static void Run()
    {
        var log = new StringBuilder();
        try
        {
            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (importer == null) { Log("Avatar model not found at " + ModelPath + "\n"); return; }

            // ---- 1. Rig and textures
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.SaveAndReimport();

            if (!AssetDatabase.IsValidFolder(TextureFolder)) AssetDatabase.CreateFolder(Path.GetDirectoryName(TextureFolder).Replace('\\', '/'), "Textures");
            if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder(Path.GetDirectoryName(MaterialFolder).Replace('\\', '/'), "Materials");
            if (!Directory.EnumerateFiles(TextureFolder).Any(f => !f.EndsWith(".meta")))
            {
                bool extracted = importer.ExtractTextures(TextureFolder);
                AssetDatabase.Refresh();
                log.Append("Textures extracted: ").Append(extracted).Append('\n');
            }
            var textures = new Dictionary<string, Texture2D>();
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TextureFolder }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                string n = Path.GetFileNameWithoutExtension(p);
                var ti = (TextureImporter)AssetImporter.GetAtPath(p);
                bool normal = n.Contains("_Normal");
                bool linear = n.Contains("MetallicSmoothness") || n.Contains("_Roughness") || n.Contains("_Metallic") || n.Contains("_AO");
                if ((normal && ti.textureType != TextureImporterType.NormalMap) || (linear && ti.sRGBTexture))
                {
                    if (normal) ti.textureType = TextureImporterType.NormalMap;
                    if (linear) ti.sRGBTexture = false;
                    ti.SaveAndReimport();
                }
                textures[n] = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            }
            log.Append("Textures found: ").Append(textures.Count).Append('\n');

            // ---- 2. URP materials, remapped onto the model
            importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            var embedded = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Material>().ToArray();
            foreach (Material src in embedded)
            {
                string prefix = FindPrefix(src, textures.Keys);
                Material mat = BuildMaterial(src.name, prefix, textures);
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), src.name), mat);
                log.Append("Material '").Append(src.name).Append("' -> ").Append(prefix ?? "(no textures found)").Append('\n');
            }
            importer.SaveAndReimport();

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var avatar = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();
            log.Append("Humanoid: ").Append(avatar != null && avatar.isHuman ? "yes" : "NO").Append('\n');

            // ---- 3. Put it in Her Spot
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var visit = Object.FindObjectsByType<EarthVisit>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
            if (visit == null || visit.herSpot == null)
            {
                Log(log + "Earth Visit not in the scene yet - open Unity once more, or run Tools > Planetarium > Add Birthday Intro first.\n");
                return;
            }
            Transform spot = visit.herSpot;
            // keep the voice you added to the old avatar
            var oldProposal = spot.GetComponentInChildren<Proposal>(true);
            AudioClip keptVoice = oldProposal != null ? oldProposal.voice : null;
            float keptVolume = oldProposal != null ? oldProposal.voiceVolume : 1f;
            foreach (Transform child in spot.Cast<Transform>().ToArray())
                if (child.name.StartsWith("Placeholder") || child.name == AvatarName) Object.DestroyImmediate(child.gameObject);

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, spot);
            instance.name = AvatarName;
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;

            // real height
            Bounds b = WorldBounds(instance);
            float height = b.size.y;
            log.Append("Imported height: ").Append(height.ToString("0.00")).Append(" m\n");
            if (height > 0.01f && (height < 1.3f || height > 2.1f))
            {
                instance.transform.localScale = Vector3.one * (TargetHeight / height);
                b = WorldBounds(instance);
                log.Append("Scaled to ").Append(TargetHeight).Append(" m\n");
            }

            // facing: the way her body faces (from her legs) should be Her Spot's forward
            var animator = instance.GetComponent<Animator>();
            if (animator == null) animator = instance.AddComponent<Animator>();
            if (animator.avatar == null) animator.avatar = avatar;
            animator.runtimeAnimatorController = null;
            if (animator.avatar != null && animator.avatar.isHuman)
            {
                Transform l = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                Transform r = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                if (l != null && r != null)
                {
                    Vector3 right = Vector3.ProjectOnPlane(r.position - l.position, spot.up);
                    Vector3 facing = Vector3.Cross(right, spot.up).normalized;
                    float angle = Vector3.SignedAngle(facing, spot.forward, spot.up);
                    instance.transform.Rotate(spot.up, angle, Space.World);
                    log.Append("Turned by ").Append(angle.ToString("0")).Append(" degrees to face him\n");
                }
            }

            // feet on the ground
            b = WorldBounds(instance);
            float feet = Vector3.Dot(b.min - spot.position, spot.up);
            instance.transform.position -= spot.up * feet;

            var life = instance.GetComponent<AvatarLife>();
            if (life == null) life = instance.AddComponent<AvatarLife>();
            life.waveWhenCloserThan = 6.5f;   // he lands 5 m away, so she waves hello when he arrives

            var proposal = instance.GetComponent<Proposal>();
            if (proposal == null) proposal = instance.AddComponent<Proposal>();
            proposal.voice = keptVoice;
            proposal.voiceVolume = keptVolume;
            proposal.heartTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Planetarium/Intro/UI/Heart.png");
            proposal.sparkleMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Planetarium/Intro/IntroStar.mat");
            log.Append("Proposal added (voice: ").Append(keptVoice != null ? keptVoice.name : "none yet").Append(")\n");

            // A soft warm light in front of her, so she isn't in shadow (the scene light comes from behind)
            Transform oldLight = spot.Find("Her Light");
            if (oldLight != null) Object.DestroyImmediate(oldLight.gameObject);
            var lightGo = new GameObject("Her Light");
            lightGo.transform.SetParent(spot, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.8f, 1.3f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.9f, 0.92f);
            light.intensity = 4f;
            light.range = 4.5f;
            light.shadows = LightShadows.None;
            log.Append("Added a soft light in front of her\n");

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.Append("Placed in ").Append(spot.name).Append(" and saved the scene\n");
            File.WriteAllText(VersionFile, Version.ToString());
        }
        catch (System.Exception e)
        {
            log.Append("ERROR: ").Append(e).Append('\n');
            Debug.LogException(e);
        }
        Log(log.ToString());
    }

    static string FindPrefix(Material src, IEnumerable<string> textureNames)
    {
        if (src.name.ToLowerInvariant().Contains("lash")) return null;   // eyelashes: plain dark colour
        // 1) the texture the importer already put on it
        foreach (string prop in new[] { "_BaseMap", "_MainTex" })
            if (src.HasProperty(prop) && src.GetTexture(prop) != null)
            {
                string tex = src.GetTexture(prop).name;
                foreach (var part in Parts) if (tex.StartsWith(part.prefix)) return part.prefix;
            }
        // 2) words in the material name
        string name = src.name.ToLowerInvariant();
        foreach (var part in Parts)
            if (part.words.Any(w => name.Contains(w)) && textureNames.Any(t => t.StartsWith(part.prefix))) return part.prefix;
        return null;
    }

    static Material BuildMaterial(string name, string prefix, Dictionary<string, Texture2D> textures)
    {
        string path = MaterialFolder + "/" + string.Concat(name.Split(Path.GetInvalidFileNameChars())) + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool create = m == null;
        if (create) m = new Material(Shader.Find("Universal Render Pipeline/Lit"));

        Texture2D Tex(string kind) => prefix == null ? null
            : textures.Where(kv => kv.Key.StartsWith(prefix + "_" + kind)).Select(kv => kv.Value).FirstOrDefault();

        bool lashes = name.ToLowerInvariant().Contains("lash");
        m.SetColor("_BaseColor", lashes ? new Color(0.07f, 0.045f, 0.035f) : Color.white);
        Texture2D color = Tex("Color");
        if (color != null) m.SetTexture("_BaseMap", color);
        Texture2D normal = Tex("Normal");
        if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); }
        Texture2D ms = Tex("UnityMetallicSmoothness");
        if (ms != null)
        {
            m.SetTexture("_MetallicGlossMap", ms);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Smoothness", 1f);
        }
        else m.SetFloat("_Smoothness", 0.35f);
        Texture2D ao = Tex("AO");
        if (ao != null) { m.SetTexture("_OcclusionMap", ao); m.EnableKeyword("_OCCLUSIONMAP"); }

        if (prefix == "HairCard0")
        {
            // hair cards: cut-out edges, visible from both sides
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.35f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.renderQueue = (int)RenderQueue.AlphaTest;
        }

        if (create) AssetDatabase.CreateAsset(m, path);
        else EditorUtility.SetDirty(m);
        return m;
    }

    static Bounds WorldBounds(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = renderers[0].bounds;
        foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
        return b;
    }

    static void Log(string text)
    {
        string path = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "AvatarSetup.txt");
        File.WriteAllText(path, text);
    }
}
#endif
