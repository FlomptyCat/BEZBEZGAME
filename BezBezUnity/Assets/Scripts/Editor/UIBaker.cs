using System;
using System.IO;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// "BezBez > Bake All UI": runs every screen's UI build code in the editor and saves the result into its scene,
/// so all the canvases are real scene objects you can see and edit:
///  - MainMenu: the menu canvas (box art, title, buttons wired to MainMenuController) and its OPTIONS page.
///  - PlayerJoin: the join menu with its four player cards.
///  - TrackGenerator: the setup screen, results panel, OPTIONS page and the pause menu.
///  - SampleScene: the pause menu.
/// When a scene plays, the screen's code finds these objects by name and only hooks up the behaviour (see
/// RetroUI.ReuseBaked), so look and layout tweaks made in the scene are kept. Race HUDs and the saved track
/// rows change during play and are made then. Bake again after changing the build code; it replaces the old
/// baked canvases. It also runs once by itself after a script reload when Temp/BezBez.BakeAllUI exists.
/// </summary>
[InitializeOnLoad]
static class UIBaker
{
    const string RequestFile = "Temp/BezBez.BakeAllUI";

    // Canvases baked before the BakedUI marker existed.
    static readonly string[] OldCanvasNames = { "Main Menu Canvas" };

    static UIBaker()
    {
        EditorApplication.delayCall += () =>
        {
            if (!File.Exists(RequestFile) || EditorApplication.isPlayingOrWillChangePlaymode) return;
            File.Delete(RequestFile);
            BakeAll();
        };
    }

    [MenuItem("BezBez/Bake All UI")]
    public static void BakeAll()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("[BezBez] Stop play mode before baking the UI.");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        string previous = SceneManager.GetActiveScene().path;
        RetroUI.Baking = true;
        try
        {
            Bake("Assets/Scenes/MainMenu.unity", BakeMainMenu);
            Bake("Assets/Scenes/PlayerJoin.unity", () => Find<JoinMenuController>()?.BuildUI());
            Bake("Assets/Scenes/TrackGenerator.unity", () => Find<TrackGeneratorController>()?.BuildAllUI());
            Bake("Assets/Scenes/SampleScene.unity", () => PauseMenu.Create());
        }
        finally
        {
            RetroUI.Baking = false;
        }

        if (!string.IsNullOrEmpty(previous) && File.Exists(previous))
            EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
    }

    static T Find<T>() where T : Object
    {
        T found = Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);
        if (found == null) Debug.LogError($"[BezBez] No {typeof(T).Name} in {SceneManager.GetActiveScene().path}; its UI was not baked.");
        return found;
    }

    static void Bake(string scenePath, Action build)
    {
        if (!File.Exists(scenePath))
        {
            Debug.LogWarning($"[BezBez] {scenePath} not found; skipped.");
            return;
        }
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

        // Replace the earlier bake.
        int removed = 0;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.GetComponent<BakedUI>() == null && Array.IndexOf(OldCanvasNames, root.name) < 0) continue;
            Object.DestroyImmediate(root);
            removed++;
        }

        try
        {
            build();
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            Debug.LogError($"[BezBez] Baking the UI into {scenePath} failed; the scene was not saved.");
            return;
        }

        int canvases = 0;
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.GetComponent<BakedUI>() != null) canvases++;

        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        Debug.Log(saved
            ? $"[BezBez] Baked {canvases} UI canvas(es) into {scenePath} (replaced {removed})."
            : $"[BezBez] Baked the UI, but could not save {scenePath}.");
    }

    static void BakeMainMenu()
    {
        var controller = Find<MainMenuController>();
        if (controller == null) return;
        if (controller.menuCanvas != null) Object.DestroyImmediate(controller.menuCanvas.gameObject);
        RetroUI.EnsureEventSystem();

        Canvas canvas = MainMenuController.BuildMenu(out Button[] buttons);
        UnityEventTools.AddPersistentListener(buttons[0].onClick, controller.Play);
        UnityEventTools.AddPersistentListener(buttons[1].onClick, controller.TrackRace);
        UnityEventTools.AddPersistentListener(buttons[2].onClick, controller.Options);
        UnityEventTools.AddPersistentListener(buttons[3].onClick, controller.Quit);

        controller.menuCanvas = canvas;
        controller.firstButton = buttons[0];
        EditorUtility.SetDirty(controller);
    }
}
