#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Planetarium setup helper (runs a few seconds after each script reload, or via
/// Tools > Planetarium > Repair Hand Planet Hopper):
///  - makes sure "Hand Planet Hopper" has a working HandPlanetHopper component,
///  - plugs in the hand models (XR Hands sample prefabs), the hand material and the highlight material,
///  - creates the hand material (Assets/Planetarium/Space/Materials/Hands.mat) if it doesn't exist.
/// Writes what it did to Logs/PlanetariumFixups.txt. Does nothing when everything is already set.
/// </summary>
[InitializeOnLoad]
public static class PlanetariumFixups
{
    const string HandMaterialPath = "Assets/Planetarium/Space/Materials/Hands.mat";
    const string LeftHandPath = "Assets/Samples/XR Hands/1.7.3/HandVisualizer/Prefabs/Left Hand Tracking.prefab";
    const string RightHandPath = "Assets/Samples/XR Hands/1.7.3/HandVisualizer/Prefabs/Right Hand Tracking.prefab";
    const string GlowPath = "Assets/Planetarium/Space/Materials/EarthGlow.mat";

    static double runAt;

    static PlanetariumFixups()
    {
        runAt = EditorApplication.timeSinceStartup + 3;
        EditorApplication.update += Wait;
    }

    static void Wait()
    {
        if (EditorApplication.timeSinceStartup < runAt) return;
        EditorApplication.update -= Wait;
        if (!EditorApplication.isPlayingOrWillChangePlaymode) Run();
    }

    [MenuItem("Tools/Planetarium/Repair Hand Planet Hopper")]
    public static void Run()
    {
        string log = "";
        GameObject go = GameObject.Find("Hand Planet Hopper");
        if (go == null) { Write("No 'Hand Planet Hopper' object in the open scene.\n"); return; }

        bool changed = false;
        if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go) > 0)
        {
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(go);
            log += "Removed a missing script.\n";
            changed = true;
        }
        var hopper = go.GetComponent<HandPlanetHopper>();
        if (hopper == null) { hopper = go.AddComponent<HandPlanetHopper>(); log += "Added HandPlanetHopper.\n"; changed = true; }

        Material handMat = AssetDatabase.LoadAssetAtPath<Material>(HandMaterialPath);
        if (handMat == null)
        {
            handMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            handMat.SetColor("_BaseColor", new Color(0.80f, 0.86f, 0.95f));
            handMat.SetFloat("_Smoothness", 0.45f);
            // A soft glow so the hands stay visible in the dark of space
            handMat.EnableKeyword("_EMISSION");
            handMat.SetColor("_EmissionColor", new Color(0.12f, 0.16f, 0.22f));
            handMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            AssetDatabase.CreateAsset(handMat, HandMaterialPath);
            log += "Created " + HandMaterialPath + "\n";
        }

        if (hopper.handMaterial == null) { hopper.handMaterial = handMat; changed = true; }
        if (hopper.leftHandPrefab == null) { hopper.leftHandPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LeftHandPath); changed = true; }
        if (hopper.rightHandPrefab == null) { hopper.rightHandPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RightHandPath); changed = true; }
        if (hopper.highlightMaterial == null) { hopper.highlightMaterial = AssetDatabase.LoadAssetAtPath<Material>(GlowPath); changed = true; }

        log += "Left hand prefab: " + (hopper.leftHandPrefab ? hopper.leftHandPrefab.name : "MISSING") + "\n";
        log += "Right hand prefab: " + (hopper.rightHandPrefab ? hopper.rightHandPrefab.name : "MISSING") + "\n";
        log += "Hand material: " + (hopper.handMaterial ? hopper.handMaterial.name : "MISSING") + "\n";

        if (changed)
        {
            EditorUtility.SetDirty(hopper);
            EditorSceneManager.MarkSceneDirty(go.scene);
            EditorSceneManager.SaveScene(go.scene);
            log += "Scene saved.\n";
        }
        else log += "Nothing to change.\n";
        Write(log);
    }

    static void Write(string text)
    {
        string path = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "PlanetariumFixups.txt");
        File.WriteAllText(path, text);
    }
}
#endif
