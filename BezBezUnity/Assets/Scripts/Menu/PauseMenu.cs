using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Retro pause menu: RESUME, any extra buttons the scene adds (e.g. RESTART RACE), OPTIONS and MAIN MENU.
/// Stops the game clock (Time.timeScale = 0) and the car sounds while open. ESC, START or B closes it.
/// </summary>
public class PauseMenu : MonoBehaviour
{
    public bool IsOpen { get; private set; }

    Canvas canvas;
    RectTransform root;
    Button resumeButton;
    int changedFrame;

    /// <summary>
    /// Builds the (hidden) pause menu, or finds the one baked into the scene and hooks it up.
    /// <paramref name="extraButtons"/> go between RESUME and OPTIONS.
    /// </summary>
    public static PauseMenu Create(params (string label, Action action)[] extraButtons)
    {
        RetroUI.EnsureEventSystem();
        using (RetroUI.ReuseBaked())
        {
            Canvas canvas = RetroUI.CreateCanvas("Pause Menu", 50);
            var menu = RetroUI.GetOrAdd<PauseMenu>(canvas.gameObject);
            menu.canvas = canvas;
            menu.Build(extraButtons);
            return menu;
        }
    }

    void Build((string label, Action action)[] extraButtons)
    {
        var shade = RetroUI.Solid(canvas.transform, new Color(0f, 0f, 0f, 0.55f), "Shade");
        shade.raycastTarget = true;
        root = RetroUI.Stretch(shade.rectTransform);

        int buttons = 3 + extraButtons.Length;
        var panel = RetroUI.Panel(root, "Pause Panel", RetroUI.Accent, 0.95f);
        RetroUI.Place(panel, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(200f, 50f + buttons * 30f));

        var content = RetroUI.Rect("Content", panel);
        RetroUI.Stretch(content);
        RetroUI.Column(content, 6f, 10);

        var title = RetroUI.Label(content, "PAUSED", 30, RetroUI.Accent, TextAnchor.MiddleCenter);
        RetroUI.Size(title, 26f);

        resumeButton = AddButton(content, "RESUME", Close, RetroUI.White);
        foreach (var (label, action) in extraButtons)
            AddButton(content, label, () => { Close(); action(); }, RetroUI.White);
        AddButton(content, "OPTIONS", () => OptionsMenu.Open(canvas.transform), RetroUI.Accent);
        AddButton(content, "MAIN MENU", GoToMainMenu, RetroUI.Dim);

        OptionsMenu.Prepare(canvas.transform);
        root.gameObject.SetActive(false);
    }

    static Button AddButton(Transform parent, string text, Action action, Color color)
    {
        var button = RetroUI.Button(parent, text, action, 20, color);
        RetroUI.Size(button, 24f);
        return button;
    }

    public void Open()
    {
        if (IsOpen) return;
        IsOpen = true;
        changedFrame = Time.frameCount;
        root.gameObject.SetActive(true);
        Time.timeScale = 0f;
        AudioListener.pause = true; // engines and tires; music and menu sounds keep going
        GameAudio.Play(Sfx.Pause);

        if (EventSystem.current != null)
        {
            RetroUI.MuteHover = true;
            EventSystem.current.SetSelectedGameObject(resumeButton.gameObject);
            RetroUI.MuteHover = false;
        }
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        changedFrame = Time.frameCount;
        root.gameObject.SetActive(false);
        Time.timeScale = 1f;
        AudioListener.pause = false;
        GameAudio.Play(Sfx.Unpause);
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    /// <summary>True when the pause key was pressed this frame (ESC or any gamepad START).</summary>
    public static bool PausePressed()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame) return true;
        foreach (Gamepad pad in Gamepad.all)
            if (pad.startButton.wasPressedThisFrame) return true;
        return false;
    }

    /// <summary>True on the frame the menu opened or closed, so the same key press isn't handled twice.</summary>
    public bool ChangedThisFrame => changedFrame == Time.frameCount;

    void Update()
    {
        if (!IsOpen || ChangedThisFrame || OptionsMenu.IsOpen || OptionsMenu.ClosedThisFrame) return;
        bool back = PausePressed();
        foreach (Gamepad pad in Gamepad.all)
            back |= pad.buttonEast.wasPressedThisFrame;
        if (back) Close();
    }

    static void GoToMainMenu()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
        if (!Application.CanStreamedLevelBeLoaded(SceneNames.MainMenu))
        {
            Debug.LogError($"Scene '{SceneNames.MainMenu}' is not in the build scene list.");
            return;
        }
        SceneManager.LoadScene(SceneNames.MainMenu);
    }

    void OnDestroy()
    {
        if (!IsOpen) return;
        Time.timeScale = 1f;
        AudioListener.pause = false;
    }
}
