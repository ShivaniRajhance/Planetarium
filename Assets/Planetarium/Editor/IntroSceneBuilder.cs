#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Builds the birthday parts of the Planetarium scene:
///  - "Birthday Intro": far away from the solar system (out of view), a starry space with the
///    welcome board and "Let's Go" button, run by IntroController.
///  - "Instruction Panel": floating near the spawnpoint, shown after he arrives.
///  - Earth without its glow / halo, so it doesn't stand out from the other planets.
/// Styles: generated panel / button / heart / sparkle images (Assets/Planetarium/Intro/UI) and two
/// Google fonts, Dancing Script and Quicksand (Assets/Planetarium/Intro/Fonts, SIL Open Font License).
///
/// Runs once by itself after an update; rebuild any time with Tools > Planetarium > Add Birthday Intro.
/// Rebuilding keeps the texts and settings you changed on the two components, and where you moved the panel.
/// </summary>
[InitializeOnLoad]
public static class IntroSceneBuilder
{
    const int Version = 3;
    const string VersionFile = "Library/PlanetariumIntroBuilder.version";

    const string PlanetariumScene = "Assets/Planetarium/Scenes/Planetarium/Planetarium.unity";
    const string OldIntroScene = "Assets/Planetarium/Scenes/Intro/Intro.unity";
    const string IntroName = "Birthday Intro";
    const string PanelName = "Instruction Panel";
    const string VisitName = "Earth Visit";
    static readonly Vector3 IntroLocation = new Vector3(0f, 0f, -6000f);   // beyond the 3000 m view distance
    static readonly Vector3 PanelOffsetFromSpawn = new Vector3(0f, 2.25f, 2.6f);

    const string AssetFolder = "Assets/Planetarium/Intro";
    const string UiFolder = AssetFolder + "/UI";
    const string FontFolder = AssetFolder + "/Fonts";
    const string LeftHandPath = "Assets/Samples/XR Hands/1.7.3/HandVisualizer/Prefabs/Left Hand Tracking.prefab";
    const string RightHandPath = "Assets/Samples/XR Hands/1.7.3/HandVisualizer/Prefabs/Right Hand Tracking.prefab";
    const string HandMaterialPath = "Assets/Planetarium/Space/Materials/Hands.mat";
    const string EarthMaterialPath = "Assets/Planetarium/Space/Materials/Earth.mat";

    static double runAt;

    static IntroSceneBuilder()
    {
        if (File.Exists(VersionFile) && File.ReadAllText(VersionFile).Trim() == Version.ToString()) return;
        runAt = EditorApplication.timeSinceStartup + 4;
        EditorApplication.update += WaitThenBuild;
    }

    static void WaitThenBuild()
    {
        if (EditorApplication.timeSinceStartup < runAt) return;
        EditorApplication.update -= WaitThenBuild;
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        for (int i = 0; i < EditorSceneManager.sceneCount; i++)
            if (EditorSceneManager.GetSceneAt(i).isDirty)
            {
                Log("Not updated automatically because the open scene has unsaved changes.\n" +
                    "Save it, then use Tools > Planetarium > Add Birthday Intro.\n");
                return;
            }
        Build();
    }

    [MenuItem("Tools/Planetarium/Add Birthday Intro")]
    public static void BuildFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Build();
    }

    static void Build()
    {
        var log = new StringBuilder();
        try
        {
            EnsureFolder("Assets/Planetarium", "Intro");
            EnsureFolder(AssetFolder, "UI");
            EnsureFolder(AssetFolder, "Fonts");

            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != PlanetariumScene) scene = EditorSceneManager.OpenScene(PlanetariumScene, OpenSceneMode.Single);

            // Remember what was changed on the old versions, then remove them
            var oldIntro = Object.FindObjectsByType<IntroController>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
            var oldPanel = Object.FindObjectsByType<InstructionPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
            bool playIntro = oldIntro == null || oldIntro.playIntro;
            string introMessage = oldIntro != null ? oldIntro.message : null;
            string introButton = oldIntro != null ? oldIntro.buttonText : null;
            float introSpeed = oldIntro != null ? oldIntro.lettersPerSecond : -1f;
            string panelMessage = oldPanel != null ? oldPanel.message : null;
            string panelPs = oldPanel != null ? oldPanel.postScript : null;
            Vector3? panelPosition = oldPanel != null ? oldPanel.transform.position : (Vector3?)null;
            Quaternion panelRotation = oldPanel != null ? oldPanel.transform.rotation : Quaternion.identity;

            var oldVisit = Object.FindObjectsByType<EarthVisit>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
            string visitQuestion = oldVisit != null ? oldVisit.question : null;
            string visitYes = oldVisit != null ? oldVisit.yesText : null;
            string visitNo = oldVisit != null ? oldVisit.noText : null;
            string visitHint = oldVisit != null ? oldVisit.hintText : null;
            float visitLanding = oldVisit != null ? oldVisit.landingDistance : -1f;
            // Keep your avatar: everything you put under "Her Spot" moves to the new one
            var keptAvatarParts = new System.Collections.Generic.List<(Transform t, Vector3 p, Quaternion r, Vector3 s)>();
            if (oldVisit != null && oldVisit.herSpot != null)
                foreach (Transform child in oldVisit.herSpot.Cast<Transform>().ToArray())
                    if (!child.name.StartsWith("Placeholder") && child.GetComponent<ParticleSystem>() == null)
                    {
                        keptAvatarParts.Add((child, child.localPosition, child.localRotation, child.localScale));
                        child.SetParent(null, false);
                    }

            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == IntroName || root.name == PanelName || root.name == VisitName) Object.DestroyImmediate(root);

            XROrigin origin = Object.FindFirstObjectByType<XROrigin>();
            if (origin == null) log.Append("WARNING: no XR Origin in the Planetarium scene\n");
            HandPlanetHopper hopper = Object.FindFirstObjectByType<HandPlanetHopper>();
            if (hopper == null) log.Append("WARNING: no HandPlanetHopper in the Planetarium scene\n");

            // ---- Look: fonts and images
            TMP_FontAsset script = FontAsset("DancingScript");
            TMP_FontAsset rounded = FontAsset("Quicksand");
            Material scriptGlow = GlowPreset(script, "DancingScript Glow", new Color(1f, 0.45f, 0.75f, 0.55f));
            log.Append("Fonts: ").Append(script ? "Dancing Script ok" : "Dancing Script MISSING")
               .Append(", ").Append(rounded ? "Quicksand ok" : "Quicksand MISSING").Append('\n');

            Sprite boardSprite = SaveSprite("PanelBirthday", 1000, 600, (x, y) => PanelPixel(x, y, 1000, 600,
                new Color(0.22f, 0.09f, 0.38f), new Color(0.04f, 0.05f, 0.20f), new Color(1f, 0.80f, 0.55f)));
            Sprite panelSprite = SaveSprite("PanelInstruction", 1100, 720, (x, y) => PanelPixel(x, y, 1100, 720,
                new Color(0.06f, 0.12f, 0.33f), new Color(0.18f, 0.05f, 0.30f), new Color(1f, 0.62f, 0.80f)));
            Sprite pill = SaveSprite("ButtonPill", 400, 140, (x, y) => PillPixel(x, y, 400, 140));
            Sprite heart = SaveSprite("Heart", 160, 160, (x, y) => HeartPixel(x, y, 160));
            Sprite sparkle = SaveSprite("Sparkle", 96, 96, (x, y) => SparklePixel(x, y, 96));

            Material starMat = StarMaterial();
            Material fadeMat = FadeMaterial();

            // =========================================================== Birthday Intro
            var intro = new GameObject(IntroName);
            intro.transform.position = IntroLocation;
            var pivot = new GameObject("Intro Pivot").transform;
            pivot.SetParent(intro.transform, false);
            pivot.localPosition = new Vector3(0f, 1.6f, 0f);

            TwinklingStars(pivot, starMat);
            ParticleSystem warp = WarpStars(pivot, starMat);

            RectTransform board = WorldCanvas("Board", pivot, new Vector2(1000f, 600f), 0.002f, out CanvasGroup boardGroup);
            board.localPosition = new Vector3(0f, -0.1f, 2.2f);
            Stretch(UiImage("Background", board, boardSprite).rectTransform, 0f);
            AddSparkle(board, sparkle, new Vector2(0f, 1f), new Vector2(78f, -78f), 92f);
            AddSparkle(board, sparkle, new Vector2(1f, 1f), new Vector2(-120f, -62f), 48f);
            AddSparkle(board, sparkle, new Vector2(1f, 0f), new Vector2(-78f, 78f), 80f);
            AddSparkle(board, sparkle, new Vector2(0f, 0f), new Vector2(120f, 64f), 44f);

            TextMeshProUGUI message = UiText("Message", board, script, 80f, new Color(1f, 0.95f, 0.86f), FontStyles.Bold);
            if (scriptGlow != null) message.fontSharedMaterial = scriptGlow;
            Anchor(message.rectTransform, new Vector2(0.09f, 0.37f), new Vector2(0.91f, 0.88f));
            message.enableAutoSizing = true;
            message.fontSizeMin = 54f;
            message.fontSizeMax = 86f;
            message.lineSpacing = -6f;

            Image buttonImage = UiImage("Button", board, pill);
            RectTransform button = buttonImage.rectTransform;
            button.anchorMin = button.anchorMax = new Vector2(0.5f, 0.2f);
            button.sizeDelta = new Vector2(400f, 140f);
            button.anchoredPosition = Vector2.zero;
            TextMeshProUGUI label = UiText("Label", button, rounded, 52f, new Color(0.30f, 0.06f, 0.24f), FontStyles.Bold);
            label.characterSpacing = 4f;
            Stretch(label.rectTransform, 0f);

            ParticleSystem sparkles = BoardSparkles(pivot, board.localPosition, starMat);

            // =========================================================== Instruction Panel
            GameObject spawnGo = GameObject.Find("spawnpoint");
            Transform spawn = spawnGo != null ? spawnGo.transform : hopper != null ? hopper.spawnPoint : null;
            Vector3 spawnPos = spawn != null ? spawn.position : Vector3.zero;
            Quaternion spawnYaw = Quaternion.Euler(0f, spawn != null ? spawn.eulerAngles.y : 0f, 0f);

            RectTransform panel = WorldCanvas(PanelName, null, new Vector2(1100f, 720f), 0.0016f, out CanvasGroup panelGroup);
            if (panelPosition.HasValue)
            {
                panel.SetPositionAndRotation(panelPosition.Value, panelRotation);   // keep where you moved it
            }
            else
            {
                Vector3 pos = spawnPos + spawnYaw * PanelOffsetFromSpawn;
                Vector3 eye = spawnPos + Vector3.up * 1.6f;
                panel.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - eye, Vector3.up));
            }
            Stretch(UiImage("Background", panel, panelSprite).rectTransform, 0f);
            AddSparkle(panel, sparkle, new Vector2(0f, 1f), new Vector2(80f, -80f), 84f);
            AddSparkle(panel, sparkle, new Vector2(1f, 1f), new Vector2(-80f, -80f), 60f);
            AddSparkle(panel, sparkle, new Vector2(0f, 0f), new Vector2(84f, 80f), 50f);

            TextMeshProUGUI panelText = UiText("Message", panel, rounded, 54f, new Color(0.95f, 0.96f, 1f), FontStyles.Bold);
            Anchor(panelText.rectTransform, new Vector2(0.09f, 0.46f), new Vector2(0.91f, 0.88f));
            panelText.enableAutoSizing = true;
            panelText.fontSizeMin = 38f;
            panelText.fontSizeMax = 58f;
            panelText.lineSpacing = 8f;

            // a little row of sparkles as a divider
            AddSparkle(panel, sparkle, new Vector2(0.42f, 0.405f), Vector2.zero, 30f);
            AddSparkle(panel, sparkle, new Vector2(0.5f, 0.405f), Vector2.zero, 44f);
            AddSparkle(panel, sparkle, new Vector2(0.58f, 0.405f), Vector2.zero, 30f);

            TextMeshProUGUI ps = UiText("P.S.", panel, script, 56f, new Color(1f, 0.76f, 0.87f), FontStyles.Bold);
            if (scriptGlow != null) ps.fontSharedMaterial = scriptGlow;
            Anchor(ps.rectTransform, new Vector2(0.08f, 0.08f), new Vector2(0.80f, 0.36f));
            ps.enableAutoSizing = true;
            ps.fontSizeMin = 40f;
            ps.fontSizeMax = 62f;
            ps.lineSpacing = -8f;

            Image heartImage = UiImage("Heart", panel, heart);
            heartImage.rectTransform.anchorMin = heartImage.rectTransform.anchorMax = new Vector2(0.87f, 0.22f);
            heartImage.rectTransform.sizeDelta = new Vector2(120f, 120f);
            heartImage.rectTransform.anchoredPosition = Vector2.zero;

            var instruction = panel.gameObject.AddComponent<InstructionPanel>();
            if (panelMessage != null) instruction.message = panelMessage;
            if (panelPs != null) instruction.postScript = panelPs;
            instruction.group = panelGroup;
            instruction.messageLabel = panelText;
            instruction.postScriptLabel = ps;
            instruction.heart = heartImage.rectTransform;
            panelText.text = instruction.message;
            ps.text = instruction.postScript;

            // =========================================================== Intro controller
            var controller = intro.AddComponent<IntroController>();
            controller.playIntro = playIntro;
            if (introMessage != null) controller.message = introMessage;
            if (introButton != null) controller.buttonText = introButton;
            if (introSpeed > 0f) controller.lettersPerSecond = introSpeed;
            controller.planetHopper = hopper;
            controller.instructionPanel = instruction;
            controller.xrOrigin = origin;
            controller.pivot = pivot;
            controller.board = boardGroup;
            controller.messageLabel = message;
            controller.button = button;
            controller.buttonImage = buttonImage;
            controller.buttonLabel = label;
            controller.boardSparkles = sparkles;
            controller.warpStars = warp;
            controller.fadeMaterial = fadeMat;
            controller.buttonColor = new Color(0.9f, 0.9f, 0.9f);
            controller.buttonHoverColor = Color.white;
            controller.leftHandPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LeftHandPath);
            controller.rightHandPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RightHandPath);
            controller.handMaterial = AssetDatabase.LoadAssetAtPath<Material>(HandMaterialPath);
            message.text = controller.message;
            label.text = controller.buttonText;
            buttonImage.color = controller.buttonColor;

            // =========================================================== Earth Visit (pop-up, her spot, walking)
            GameObject earthGo = GameObject.Find("Earth");
            if (earthGo == null) log.Append("WARNING: no Earth in the scene, Earth Visit not added\n");
            else
            {
                float earthRadius = Mathf.Max(earthGo.transform.lossyScale.x, earthGo.transform.lossyScale.y, earthGo.transform.lossyScale.z) * 0.5f;
                var visitRoot = new GameObject(VisitName);
                visitRoot.transform.position = earthGo.transform.position;

                // Her spot on top of Earth, with a placeholder figure until the avatar is added
                var herSpot = new GameObject("Her Spot (put your avatar in here)").transform;
                herSpot.SetParent(visitRoot.transform, false);
                herSpot.localPosition = new Vector3(0f, earthRadius, 0f);
                if (keptAvatarParts.Count == 0) Placeholder(herSpot);
                foreach (var part in keptAvatarParts)
                {
                    part.t.SetParent(herSpot, false);
                    part.t.localPosition = part.p; part.t.localRotation = part.r; part.t.localScale = part.s;
                    log.Append("Kept your avatar part: ").Append(part.t.name).Append('\n');
                }

                ParticleSystem burst = RevealBurst(herSpot, starMat);
                ParticleSystem column = RevealColumn(herSpot, starMat);
                ParticleSystem around = HerSparkles(herSpot, starMat);

                // The pop-up
                Sprite popupSprite = SaveSprite("PanelPopup", 900, 520, (x, y) => PanelPixel(x, y, 900, 520,
                    new Color(0.22f, 0.09f, 0.38f), new Color(0.05f, 0.05f, 0.21f), new Color(1f, 0.72f, 0.7f)));
                Sprite softPill = SaveSprite("ButtonPillSoft", 400, 140, (x, y) => PillPixel(x, y, 400, 140,
                    new Color(0.78f, 0.74f, 0.98f), new Color(0.62f, 0.66f, 0.95f), new Color(0.7f, 0.7f, 1f)));
                Sprite hintSprite = SaveSprite("PanelHint", 1000, 200, (x, y) => PanelPixel(x, y, 1000, 200,
                    new Color(0.12f, 0.08f, 0.30f), new Color(0.05f, 0.05f, 0.18f), new Color(0.6f, 1f, 0.75f)));

                RectTransform popupRt = WorldCanvas("Earth Popup", visitRoot.transform, new Vector2(900f, 520f), 0.0013f, out CanvasGroup popupGroup);
                Stretch(UiImage("Background", popupRt, popupSprite).rectTransform, 0f);
                AddSparkle(popupRt, sparkle, new Vector2(0f, 1f), new Vector2(76f, -76f), 80f);
                AddSparkle(popupRt, sparkle, new Vector2(1f, 0f), new Vector2(-76f, 76f), 56f);
                TextMeshProUGUI question = UiText("Question", popupRt, script, 68f, new Color(1f, 0.95f, 0.86f), FontStyles.Bold);
                if (scriptGlow != null) question.fontSharedMaterial = scriptGlow;
                Anchor(question.rectTransform, new Vector2(0.08f, 0.44f), new Vector2(0.92f, 0.9f));
                question.enableAutoSizing = true;
                question.fontSizeMin = 46f;
                question.fontSizeMax = 74f;
                question.lineSpacing = -6f;

                Image yesImg = PopupButton("Yes Button", popupRt, pill, new Vector2(0.31f, 0.23f), rounded, out TextMeshProUGUI yesLbl);
                Image noImg = PopupButton("Not Yet Button", popupRt, softPill, new Vector2(0.69f, 0.23f), rounded, out TextMeshProUGUI noLbl);

                // The walking hint
                RectTransform hintRt = WorldCanvas("Earth Hint", visitRoot.transform, new Vector2(1000f, 200f), 0.0011f, out CanvasGroup hintGroup);
                Stretch(UiImage("Background", hintRt, hintSprite).rectTransform, 0f);
                TextMeshProUGUI hintLbl = UiText("Hint", hintRt, rounded, 44f, new Color(0.95f, 1f, 0.97f), FontStyles.Bold);
                Anchor(hintLbl.rectTransform, new Vector2(0.06f, 0.1f), new Vector2(0.94f, 0.9f));
                hintLbl.enableAutoSizing = true;
                hintLbl.fontSizeMin = 30f;
                hintLbl.fontSizeMax = 46f;

                // Where he will walk to
                GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Quad);
                ring.name = "Walk Target";
                Object.DestroyImmediate(ring.GetComponent<Collider>());
                ring.transform.SetParent(visitRoot.transform, false);
                ring.transform.localScale = Vector3.one * 0.7f;
                var ringRenderer = ring.GetComponent<MeshRenderer>();
                ringRenderer.sharedMaterial = RingMaterial();
                ringRenderer.shadowCastingMode = ShadowCastingMode.Off;

                var visit = visitRoot.AddComponent<EarthVisit>();
                if (visitQuestion != null) visit.question = visitQuestion;
                if (visitYes != null) visit.yesText = visitYes;
                if (visitNo != null) visit.noText = visitNo;
                if (visitHint != null) visit.hintText = visitHint;
                if (visitLanding > 0f) visit.landingDistance = visitLanding;
                visit.hopper = hopper;
                visit.xrOrigin = origin;
                visit.earth = earthGo.transform;
                visit.herSpot = herSpot;
                visit.revealBurst = burst;
                visit.revealColumn = column;
                visit.herSparkles = around;
                visit.popup = popupGroup;
                visit.questionLabel = question;
                visit.yesButton = yesImg.rectTransform;
                visit.noButton = noImg.rectTransform;
                visit.yesImage = yesImg;
                visit.noImage = noImg;
                visit.yesLabel = yesLbl;
                visit.noLabel = noLbl;
                visit.hint = hintGroup;
                visit.hintLabel = hintLbl;
                visit.walkTarget = ring.transform;
                visit.fadeMaterial = fadeMat;
                question.text = visit.question;
                yesLbl.text = visit.yesText;
                noLbl.text = visit.noText;
                hintLbl.text = visit.hintText;
                log.Append("Earth Visit added (Earth radius ").Append(earthRadius).Append(" m)\n");
            }

            // =========================================================== Earth: no glow, no halo
            GameObject atmosphere = GameObject.Find("Earth Atmosphere");
            if (atmosphere != null) { atmosphere.SetActive(false); log.Append("Earth Atmosphere switched off\n"); }
            var earthMat = AssetDatabase.LoadAssetAtPath<Material>(EarthMaterialPath);
            if (earthMat != null && earthMat.IsKeywordEnabled("_EMISSION"))
            {
                earthMat.DisableKeyword("_EMISSION");
                earthMat.SetColor("_EmissionColor", Color.black);
                earthMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
                EditorUtility.SetDirty(earthMat);
                log.Append("Earth glow (emission) switched off\n");
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            log.Append("Saved ").Append(PlanetariumScene).Append('\n');

            // ---- The separate Intro scene from the very first version is no longer used
            EditorBuildSettings.scenes = EditorBuildSettings.scenes.Where(s => s.path != OldIntroScene).ToArray();
            if (File.Exists(OldIntroScene))
            {
                AssetDatabase.DeleteAsset(OldIntroScene);
                AssetDatabase.DeleteAsset(Path.GetDirectoryName(OldIntroScene).Replace('\\', '/'));
            }

            log.Append("Hands: ").Append(controller.leftHandPrefab ? "ok" : "MISSING").Append('\n');
            File.WriteAllText(VersionFile, Version.ToString());
        }
        catch (Exception e)
        {
            log.Append("ERROR: ").Append(e).Append('\n');
            Debug.LogException(e);
        }
        Log(log.ToString());
    }

    // ================================================================== fonts

    static TMP_FontAsset FontAsset(string name)
    {
        string assetPath = FontFolder + "/" + name + " SDF.asset";
        var fa = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
        if (fa != null) return fa;

        var font = AssetDatabase.LoadAssetAtPath<Font>(FontFolder + "/" + name + ".ttf");
        if (font == null) return null;
        fa = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, false);
        fa.name = name + " SDF";
        AssetDatabase.CreateAsset(fa, assetPath);
        fa.material.name = name + " SDF Material";
        AssetDatabase.AddObjectToAsset(fa.material, fa);
        fa.atlasTexture.name = name + " SDF Atlas";
        AssetDatabase.AddObjectToAsset(fa.atlasTexture, fa);
        fa.TryAddCharacters(" !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[]_abcdefghijklmnopqrstuvwxyz{}~", out _);
        EditorUtility.SetDirty(fa);
        AssetDatabase.SaveAssets();
        return fa;
    }

    /// <summary>A copy of the font's material with a soft coloured glow behind the letters.</summary>
    static Material GlowPreset(TMP_FontAsset fa, string name, Color glow)
    {
        if (fa == null) return null;
        string path = FontFolder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(fa.material) { name = name };
            AssetDatabase.CreateAsset(m, path);
        }
        m.EnableKeyword("UNDERLAY_ON");
        m.SetColor("_UnderlayColor", glow);
        m.SetFloat("_UnderlaySoftness", 0.35f);   // kept small so the glow stays inside each letter's box
        m.SetFloat("_UnderlayDilate", 0.1f);
        EditorUtility.SetDirty(m);
        return m;
    }

    // ================================================================== generated images

    static Sprite SaveSprite(string name, int w, int h, Func<float, float, Color> pixel)
    {
        string path = UiFolder + "/" + name + ".png";
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var pixels = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                pixels[y * w + x] = pixel(x + 0.5f, y + 0.5f);
        tex.SetPixels(pixels);
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Trilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.maxTextureSize = 2048;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    /// <summary>Rounded panel: gradient, tiny stars, double golden/pink border and a soft outer glow.</summary>
    static Color PanelPixel(float x, float y, int w, int h, Color top, Color bottom, Color border)
    {
        const float margin = 34f, radius = 46f;
        float d = RoundedRect(x - w * 0.5f, y - h * 0.5f, w * 0.5f - margin, h * 0.5f - margin, radius);

        Color fill = Color.Lerp(bottom, top, y / h);
        float sheen = Mathf.Exp(-Mathf.Pow((x / w - (1f - y / h) * 0.55f - 0.1f) * 3.5f, 2f)) * 0.07f;
        fill += new Color(sheen, sheen, sheen * 1.2f, 0f);
        if (d < -26f) fill = Color.Lerp(fill, Color.white, StarDots(x, y));

        float line1 = Mathf.Clamp01(1f - Mathf.Abs(d + 6f) / 2.4f);
        float line2 = Mathf.Clamp01(1f - Mathf.Abs(d + 17f) / 1.2f) * 0.4f;
        float inside = Mathf.Clamp01(0.5f - d);
        Color inner = Color.Lerp(fill, border, Mathf.Max(line1, line2));
        float innerA = Mathf.Max(0.9f, line1) * inside;

        float glowA = Mathf.Exp(-Mathf.Max(d, 0f) / 11f) * 0.5f * (d > -2f ? 1f : 0f);
        return Over(inner, innerA, border, glowA);
    }

    /// <summary>Pill-shaped button: gold-to-pink gradient, glossy top, white rim and pink glow.</summary>
    static Color PillPixel(float x, float y, int w, int h) =>
        PillPixel(x, y, w, h, new Color(1f, 0.82f, 0.40f), new Color(1f, 0.52f, 0.72f), new Color(1f, 0.55f, 0.8f));

    static Color PillPixel(float x, float y, int w, int h, Color leftColor, Color rightColor, Color glowColor)
    {
        const float margin = 18f;
        float hh = h * 0.5f - margin;
        float d = RoundedRect(x - w * 0.5f, y - h * 0.5f, w * 0.5f - margin, hh, hh);

        Color fill = Color.Lerp(leftColor, rightColor, x / w);
        float gloss = Mathf.Clamp01((y - h * 0.5f) / hh) * 0.22f;
        fill = Color.Lerp(fill, Color.white, gloss);
        float rim = Mathf.Clamp01(1f - Mathf.Abs(d + 3f) / 1.8f) * 0.8f;
        float inside = Mathf.Clamp01(0.5f - d);
        Color inner = Color.Lerp(fill, Color.white, rim);
        float glowA = Mathf.Exp(-Mathf.Max(d, 0f) / 7f) * 0.55f * (d > -2f ? 1f : 0f);
        return Over(inner, inside, glowColor, glowA);
    }

    static Color RingPixel(float x, float y, int n)
    {
        float u = x / n * 2f - 1f, v = y / n * 2f - 1f;
        float r = Mathf.Sqrt(u * u + v * v);
        float ring = Mathf.Exp(-Mathf.Pow((r - 0.78f) / 0.07f, 2f));
        float glow = Mathf.Exp(-Mathf.Pow((r - 0.78f) / 0.22f, 2f)) * 0.35f;
        float centre = Mathf.Exp(-r * r * 30f) * 0.6f;
        return new Color(1f, 1f, 1f, Mathf.Clamp01(ring + glow + centre));
    }

    // ================================================================== Earth Visit parts

    /// <summary>A simple soft-pink figure (about 1.6 m) that stands in for the avatar.</summary>
    static void Placeholder(Transform herSpot)
    {
        var root = new GameObject("Placeholder (delete when you add your avatar)").transform;
        root.SetParent(herSpot, false);
        Material mat = PlaceholderMaterial();

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "Body";
        Object.DestroyImmediate(body.GetComponent<Collider>());
        body.transform.SetParent(root, false);
        body.transform.localPosition = new Vector3(0f, 0.68f, 0f);
        body.transform.localScale = new Vector3(0.42f, 0.66f, 0.3f);
        body.GetComponent<MeshRenderer>().sharedMaterial = mat;

        GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        head.name = "Head";
        Object.DestroyImmediate(head.GetComponent<Collider>());
        head.transform.SetParent(root, false);
        head.transform.localPosition = new Vector3(0f, 1.5f, 0f);
        head.transform.localScale = Vector3.one * 0.26f;
        head.GetComponent<MeshRenderer>().sharedMaterial = mat;
    }

    static Material PlaceholderMaterial()
    {
        string path = AssetFolder + "/AvatarPlaceholder.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", new Color(1f, 0.75f, 0.88f));
        m.SetFloat("_Smoothness", 0.6f);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", new Color(0.35f, 0.18f, 0.28f));
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static Material RingMaterial()
    {
        string path = AssetFolder + "/WalkRing.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        Sprite ring = SaveSprite("WalkRing", 128, 128, (x, y) => RingPixel(x, y, 128));
        m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        m.SetTexture("_BaseMap", ring.texture);
        m.SetColor("_BaseColor", new Color(0.55f, 1f, 0.75f, 0.95f));
        MakeTransparent(m, additive: true, queue: 3001);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static Image PopupButton(string name, Transform parent, Sprite sprite, Vector2 anchor, TMP_FontAsset font, out TextMeshProUGUI label)
    {
        Image img = UiImage(name, parent, sprite);
        RectTransform rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.sizeDelta = new Vector2(320f, 112f);
        rt.anchoredPosition = Vector2.zero;
        img.color = new Color(0.9f, 0.9f, 0.9f);
        label = UiText("Label", rt, font, 46f, new Color(0.28f, 0.06f, 0.24f), FontStyles.Bold);
        label.characterSpacing = 3f;
        Stretch(label.rectTransform, 0f);
        return img;
    }

    /// <summary>A big burst of gold and pink sparkles where she appears (seen from far away too).</summary>
    static ParticleSystem RevealBurst(Transform parent, Material mat)
    {
        ParticleSystem ps = NewParticles("Reveal Burst", parent, mat);
        ps.transform.localPosition = new Vector3(0f, 1f, 0f);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 3f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.4f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.45f), new Color(1f, 0.6f, 0.85f));
        main.maxParticles = 400;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 160), new ParticleSystem.Burst(0.35f, 90) });
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.4f;
        var limit = ps.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.limit = 0.4f;
        limit.dampen = 0.08f;
        FadeInOut(ps);
        return ps;
    }

    /// <summary>A column of rising sparkles above her.</summary>
    static ParticleSystem RevealColumn(Transform parent, Material mat)
    {
        ParticleSystem ps = NewParticles("Reveal Column", parent, mat);
        ps.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // emit upwards
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 2.5f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.2f);
        main.startColor = new ParticleSystem.MinMaxGradient(Color.white, new Color(1f, 0.8f, 0.5f));
        main.maxParticles = 500;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = ps.emission;
        emission.rateOverTime = 120f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 8f;
        shape.radius = 0.6f;
        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.05f;
        renderer.lengthScale = 2f;
        FadeInOut(ps);
        return ps;
    }

    /// <summary>Gentle sparkles that keep floating around her.</summary>
    static ParticleSystem HerSparkles(Transform parent, Material mat)
    {
        ParticleSystem ps = NewParticles("Her Sparkles", parent, mat);
        ps.transform.localPosition = new Vector3(0f, 1f, 0f);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2f, 3.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.5f), new Color(1f, 0.65f, 0.85f));
        main.maxParticles = 200;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = ps.emission;
        emission.rateOverTime = 15f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.9f;
        FadeInOut(ps);
        return ps;
    }

    static Color HeartPixel(float x, float y, int n)
    {
        // 4x4 supersampling for smooth edges
        float coverage = 0f, glow = 0f;
        Color colour = Color.clear;
        for (int sy = 0; sy < 4; sy++)
            for (int sx = 0; sx < 4; sx++)
            {
                float u = ((x - 0.5f + (sx + 0.5f) / 4f) / n * 2f - 1f) * 1.45f;
                float v = ((y - 0.5f + (sy + 0.5f) / 4f) / n * 2f - 1f) * 1.45f + 0.12f;
                float f = Mathf.Pow(u * u + v * v - 1f, 3f) - u * u * v * v * v;
                if (f <= 0f)
                {
                    coverage += 1f / 16f;
                    Color c = Color.Lerp(new Color(1f, 0.30f, 0.52f), new Color(1f, 0.62f, 0.78f), (v + 1f) * 0.5f);
                    c = Color.Lerp(c, Color.white, Mathf.Exp(-((u + 0.45f) * (u + 0.45f) + (v - 0.45f) * (v - 0.45f)) * 14f) * 0.6f);
                    colour += c / 16f;
                }
                else glow += Mathf.Exp(-f * 3f) * 0.45f / 16f;
            }
        Color inner = coverage > 0f ? colour / coverage : Color.white;
        return Over(inner, coverage, new Color(1f, 0.4f, 0.65f), glow);
    }

    static Color SparklePixel(float x, float y, int n)
    {
        float u = x / n * 2f - 1f, v = y / n * 2f - 1f;
        float r = Mathf.Sqrt(u * u + v * v);
        float spikes = Mathf.Exp(-Mathf.Abs(v) * 22f) * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(u)), 2f)
                     + Mathf.Exp(-Mathf.Abs(u) * 22f) * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(v)), 2f);
        float du = (u + v) * 0.7071f, dv = (u - v) * 0.7071f;
        float diagonal = (Mathf.Exp(-Mathf.Abs(dv) * 26f) * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(du) * 1.8f), 2f)
                        + Mathf.Exp(-Mathf.Abs(du) * 26f) * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(dv) * 1.8f), 2f)) * 0.4f;
        float core = Mathf.Exp(-r * 7f);
        float a = Mathf.Clamp01(core + spikes + diagonal);
        Color c = Color.Lerp(new Color(1f, 0.86f, 0.55f), Color.white, Mathf.Clamp01(core * 1.5f));
        c.a = a;
        return c;
    }

    static float RoundedRect(float px, float py, float halfW, float halfH, float r)
    {
        float qx = Mathf.Abs(px) - (halfW - r), qy = Mathf.Abs(py) - (halfH - r);
        float outside = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f));
        return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
    }

    static float StarDots(float x, float y)
    {
        const float cell = 11f;
        int cx = Mathf.FloorToInt(x / cell), cy = Mathf.FloorToInt(y / cell);
        float h = Hash(cx, cy, 1);
        if (h > 0.05f) return 0f;
        float sx = (cx + 0.2f + Hash(cx, cy, 2) * 0.6f) * cell, sy = (cy + 0.2f + Hash(cx, cy, 3) * 0.6f) * cell;
        float radius = 0.9f + Hash(cx, cy, 4) * 1.3f;
        float dist = Mathf.Sqrt((x - sx) * (x - sx) + (y - sy) * (y - sy));
        return Mathf.Clamp01(1f - dist / radius) * (0.35f + 0.6f * Hash(cx, cy, 5));
    }

    static float Hash(int x, int y, int k)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + k * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }
    }

    /// <summary>"inner" drawn over "glow" (straight alpha).</summary>
    static Color Over(Color inner, float innerA, Color glow, float glowA)
    {
        float a = innerA + glowA * (1f - innerA);
        if (a <= 1e-4f) return new Color(glow.r, glow.g, glow.b, 0f);
        Color rgb = (inner * innerA + glow * (glowA * (1f - innerA))) / a;
        rgb.a = a;
        return rgb;
    }

    // ================================================================== particles

    static void TwinklingStars(Transform parent, Material mat)
    {
        ParticleSystem ps = NewParticles("Twinkling Stars", parent, mat);
        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.duration = 5f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 7f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.3f);
        main.startColor = new ParticleSystem.MinMaxGradient(Color.white, new Color(0.75f, 0.85f, 1f));
        main.maxParticles = 2000;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        var emission = ps.emission;
        emission.rateOverTime = 300f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 25f;
        shape.radiusThickness = 0.5f;
        FadeInOut(ps);
    }

    static ParticleSystem BoardSparkles(Transform parent, Vector3 boardPosition, Material mat)
    {
        ParticleSystem ps = NewParticles("Board Sparkles", parent, mat);
        ps.transform.localPosition = boardPosition;
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1f, 2.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.08f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.045f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.45f), new Color(1f, 0.7f, 0.85f));
        main.maxParticles = 300;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        var emission = ps.emission;
        emission.rateOverTime = 30f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(2.2f, 1.4f, 0.15f);
        shape.randomDirectionAmount = 1f;
        FadeInOut(ps);
        return ps;
    }

    static ParticleSystem WarpStars(Transform parent, Material mat)
    {
        ParticleSystem ps = NewParticles("Warp Stars", parent, mat);
        ps.transform.localPosition = new Vector3(0f, 0f, 45f);
        ps.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // flies towards the user
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.startLifetime = 1.2f;
        main.startSpeed = 45f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
        main.startColor = new ParticleSystem.MinMaxGradient(Color.white, new Color(0.6f, 0.8f, 1f));
        main.maxParticles = 3000;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        var emission = ps.emission;
        emission.rateOverTime = 700f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;   // a tube of stars with a hole in the middle
        shape.angle = 0f;
        shape.radius = 12f;
        shape.radiusThickness = 0.65f;
        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.06f;
        renderer.lengthScale = 2f;
        return ps;
    }

    static ParticleSystem NewParticles(string name, Transform parent, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.scalingMode = ParticleSystemScalingMode.Local;   // not shrunk when "Her Spot" grows in
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = mat;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return ps;
    }

    static void FadeInOut(ParticleSystem ps)
    {
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);
    }

    // ================================================================== materials

    static Material StarMaterial()
    {
        string path = AssetFolder + "/IntroStar.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
        m.SetTexture("_BaseMap", StarTexture());
        m.SetColor("_BaseColor", Color.white);
        MakeTransparent(m, additive: true, queue: 3000);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static Material FadeMaterial()
    {
        string path = AssetFolder + "/IntroFade.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        m.SetColor("_BaseColor", new Color(0f, 0f, 0f, 1f));
        MakeTransparent(m, additive: false, queue: 4000);
        m.SetFloat("_Cull", (float)CullMode.Front);
        m.SetFloat("_ZTest", (float)CompareFunction.Always);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static void MakeTransparent(Material m, bool additive, int queue)
    {
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", additive ? 2f : 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = queue;
    }

    static Texture2D StarTexture()
    {
        string path = AssetFolder + "/IntroStarGlow.png";
        var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (existing != null) return existing;
        const int n = 64;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                float core = Mathf.Pow(Mathf.Clamp01(1f - r), 4f);
                float spikes = (Mathf.Exp(-Mathf.Abs(u) * 30f) + Mathf.Exp(-Mathf.Abs(v) * 30f)) * Mathf.Clamp01(1f - r) * 0.35f;
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(core + spikes)));
            }
        File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.alphaIsTransparency = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ================================================================== UI helpers

    static RectTransform WorldCanvas(string name, Transform parent, Vector2 size, float scale, out CanvasGroup group)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        var rt = (RectTransform)go.transform;
        if (parent != null) rt.SetParent(parent, false);
        rt.sizeDelta = size;
        rt.localScale = Vector3.one * scale;
        go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
        group = go.GetComponent<CanvasGroup>();
        return rt;
    }

    static Image UiImage(string name, Transform parent, Sprite sprite)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.type = Image.Type.Simple;
        img.raycastTarget = false;
        return img;
    }

    static void AddSparkle(Transform parent, Sprite sprite, Vector2 anchor, Vector2 position, float size)
    {
        Image img = UiImage("Sparkle", parent, sprite);
        RectTransform rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.anchoredPosition = position;
        rt.sizeDelta = new Vector2(size, size);
        var tw = img.gameObject.AddComponent<Twinkle>();
        tw.spinDegreesPerSecond = size > 60f ? 12f : -18f;
    }

    static TextMeshProUGUI UiText(string name, Transform parent, TMP_FontAsset font, float size, Color color, FontStyles style)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var text = go.AddComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        text.fontSize = size;
        text.color = color;
        text.fontStyle = style;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        return text;
    }

    static void Anchor(RectTransform rt, Vector2 min, Vector2 max)
    {
        rt.anchorMin = min;
        rt.anchorMax = max;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    static void Stretch(RectTransform rt, float outset)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(-outset, -outset);
        rt.offsetMax = new Vector2(outset, outset);
    }

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
    }

    static void Log(string text)
    {
        string path = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "IntroBuilder.txt");
        File.WriteAllText(path, text);
    }
}
#endif
