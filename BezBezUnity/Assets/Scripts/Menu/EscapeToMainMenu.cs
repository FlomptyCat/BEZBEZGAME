using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Adds the pause menu (RESUME / OPTIONS / MAIN MENU) to the main game scene without having to change that
/// scene: ESC or a gamepad START opens it. Installs itself when play starts.
/// (The track race scene has its own pause menu.)
/// </summary>
public class EscapeToMainMenu : MonoBehaviour
{
    PauseMenu pauseMenu;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        var go = new GameObject(nameof(EscapeToMainMenu));
        DontDestroyOnLoad(go);
        go.AddComponent<EscapeToMainMenu>();
    }

    void Update()
    {
        if (SceneManager.GetActiveScene().name != SceneNames.MainGame) return;
        if (pauseMenu == null) pauseMenu = PauseMenu.Create(); // one per visit to the scene
        if (!pauseMenu.IsOpen && !pauseMenu.ChangedThisFrame && PauseMenu.PausePressed()) pauseMenu.Open();
    }
}
