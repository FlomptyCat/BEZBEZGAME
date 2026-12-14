using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEngine;

/// <summary>
/// Keeps the menu scenes in the build scene list (MainMenu first, so a build starts on the menu).
/// Runs after every script reload and only writes when something is missing. It updates the global
/// Build Settings list and every Build Profile that overrides it (this project has one), because
/// SceneManager.LoadScene only finds scenes that are in the active list.
/// </summary>
[InitializeOnLoad]
static class BezBezSceneListSetup
{
    const string MainMenuScene = "Assets/Scenes/MainMenu.unity";

    static readonly string[] RequiredScenes =
    {
        MainMenuScene,
        "Assets/Scenes/SampleScene.unity",
        "Assets/Scenes/PlayerJoin.unity",
        "Assets/Scenes/TrackGenerator.unity",
    };

    static BezBezSceneListSetup()
    {
        EditorApplication.delayCall += EnsureScenesInBuild;
    }

    [MenuItem("BezBez/Add Menu Scenes To Build Settings")]
    static void EnsureScenesInBuild()
    {
        EditorBuildSettingsScene[] global = Merge(EditorBuildSettings.scenes);
        if (global != null)
        {
            EditorBuildSettings.scenes = global;
            Debug.Log("[BezBez] Added the menu scenes to Build Settings.");
        }

        foreach (string guid in AssetDatabase.FindAssets("t:BuildProfile"))
        {
            var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(AssetDatabase.GUIDToAssetPath(guid));
            if (profile == null || !profile.overrideGlobalScenes) continue;

            EditorBuildSettingsScene[] merged = Merge(profile.scenes);
            if (merged == null) continue;

            profile.scenes = merged;
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssetIfDirty(profile);
            Debug.Log($"[BezBez] Added the menu scenes to build profile '{profile.name}'.");
        }
    }

    /// <summary>Returns the scene list with the required scenes added and enabled, or null if nothing changes.</summary>
    static EditorBuildSettingsScene[] Merge(EditorBuildSettingsScene[] existing)
    {
        existing ??= new EditorBuildSettingsScene[0];
        var required = RequiredScenes.Where(File.Exists).ToList();

        var desired = new List<(string path, bool enabled)>();
        if (required.Contains(MainMenuScene)) desired.Add((MainMenuScene, true));
        foreach (EditorBuildSettingsScene scene in existing)
        {
            if (scene.path == MainMenuScene) continue;
            desired.Add((scene.path, scene.enabled || required.Contains(scene.path)));
        }
        foreach (string path in required)
            if (desired.All(d => d.path != path)) desired.Add((path, true));

        bool unchanged = desired.Count == existing.Length &&
                         desired.Select((d, i) => d.path == existing[i].path && d.enabled == existing[i].enabled).All(same => same);
        if (unchanged) return null;

        return desired.Select(d => new EditorBuildSettingsScene(d.path, d.enabled)).ToArray();
    }
}
