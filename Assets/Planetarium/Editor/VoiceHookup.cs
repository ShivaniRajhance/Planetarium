#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-time helper: puts Assets/Planetarium/Audio/ProposalVoice.mp3 into the Proposal's "Voice"
/// slot (only if that slot is still empty) and saves the scene. Log: Logs/VoiceHookup.txt
/// Run again with Tools > Planetarium > Use ProposalVoice.mp3 as her voice.
/// </summary>
[InitializeOnLoad]
public static class VoiceHookup
{
    const string ClipPath = "Assets/Planetarium/Audio/ProposalVoice.mp3";
    const string DoneFile = "Library/PlanetariumVoiceHookup.done";
    static double runAt;

    static VoiceHookup()
    {
        if (File.Exists(DoneFile)) return;
        runAt = EditorApplication.timeSinceStartup + 6;
        EditorApplication.update += Wait;
    }

    static void Wait()
    {
        if (EditorApplication.timeSinceStartup < runAt) return;
        EditorApplication.update -= Wait;
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        for (int i = 0; i < EditorSceneManager.sceneCount; i++)
            if (EditorSceneManager.GetSceneAt(i).isDirty)
            {
                Log("Not done automatically: the open scene has unsaved changes. Save, then use Tools > Planetarium > Use ProposalVoice.mp3 as her voice.");
                return;
            }
        Run(onlyIfEmpty: true);
    }

    [MenuItem("Tools/Planetarium/Use ProposalVoice.mp3 as her voice")]
    static void RunFromMenu() => Run(onlyIfEmpty: false);

    static void Run(bool onlyIfEmpty)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(ClipPath);
        if (clip == null) { Log("Audio not found at " + ClipPath); return; }
        var proposal = Object.FindObjectsByType<Proposal>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
        if (proposal == null) { Log("No Proposal in the open scene (open the Planetarium scene and use the menu)."); return; }

        if (!onlyIfEmpty || proposal.voice == null)
        {
            proposal.voice = clip;
            EditorUtility.SetDirty(proposal);
            EditorSceneManager.MarkSceneDirty(proposal.gameObject.scene);
            EditorSceneManager.SaveScene(proposal.gameObject.scene);
            Log("Voice set to " + clip.name + " (" + clip.length.ToString("0.0") + " s) and scene saved.");
        }
        else Log("Voice was already set to " + proposal.voice.name + " - left as it is.");
        File.WriteAllText(DoneFile, "done");
    }

    static void Log(string text)
    {
        File.WriteAllText(Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "VoiceHookup.txt"), text);
    }
}
#endif
