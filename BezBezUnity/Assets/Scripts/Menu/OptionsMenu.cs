using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The OPTIONS page: music and sound effect volume, and split screen on / off (all saved). A hidden panel on a retro canvas (baked into the
/// scene with the rest of its UI, or built the first time it opens), shown from the main menu or the pause
/// menu. BACK, ESC or gamepad B closes it.
/// </summary>
public class OptionsMenu : MonoBehaviour
{
    Action onClose;
    GameObject previousSelection;
    int openedFrame;
    bool built;
    Slider musicSlider, sfxSlider;
    Text musicNumber, sfxNumber;
    Button backButton;
    RetroButton splitScreenButton;

    public static bool IsOpen { get; private set; }
    /// <summary>The open options page, or null.</summary>
    public static OptionsMenu Current { get; private set; }
    static int closedFrame = -1;

    /// <summary>True on the frame it closed, so the ESC / B that closed it is not used again by the screen behind.</summary>
    public static bool ClosedThisFrame => closedFrame == Time.frameCount;

    /// <summary>Finds the options page on <paramref name="canvas"/> (baked or made earlier), or builds it. It stays hidden.</summary>
    public static OptionsMenu Prepare(Transform canvas)
    {
        using (RetroUI.ReuseBaked())
        {
            var shade = RetroUI.Solid(canvas, new Color(0f, 0f, 0f, 0.6f), "Options");
            shade.raycastTarget = true;
            RetroUI.Stretch(shade.rectTransform);
            var menu = RetroUI.GetOrAdd<OptionsMenu>(shade.gameObject);
            if (!menu.built) menu.Build();
            if (!IsOpen || Current != menu) shade.gameObject.SetActive(false);
            return menu;
        }
    }

    public static OptionsMenu Open(Transform canvas, Action onClose = null)
    {
        OptionsMenu menu = Prepare(canvas);
        menu.onClose = onClose;
        menu.openedFrame = Time.frameCount;
        menu.previousSelection = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        menu.Refresh();
        menu.gameObject.SetActive(true);
        IsOpen = true;
        Current = menu;

        if (EventSystem.current != null)
        {
            RetroUI.MuteHover = true;
            EventSystem.current.SetSelectedGameObject(menu.musicSlider.gameObject);
            RetroUI.MuteHover = false;
        }
        return menu;
    }

    void Build()
    {
        built = true;
        var panel = RetroUI.Panel(transform, "Options Panel", RetroUI.Accent, 0.95f);
        RetroUI.Place(panel, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300f, 182f));

        var content = RetroUI.Rect("Content", panel);
        RetroUI.Stretch(content);
        RetroUI.Column(content, 8f, 12);

        RetroUI.Size(RetroUI.Label(content, "OPTIONS", 30, RetroUI.Accent, TextAnchor.MiddleCenter), 26f);
        musicSlider = AddVolume(content, "MUSIC", v => GameAudio.MusicVolume = v, false, out musicNumber);
        sfxSlider = AddVolume(content, "SOUND FX", v => GameAudio.SfxVolume = v, true, out sfxNumber);

        var split = RetroUI.Button(content, SplitScreenText, ToggleSplitScreen, 20, RetroUI.Accent, "Split Screen Button");
        RetroUI.Size(split, 24f);
        splitScreenButton = split.GetComponent<RetroButton>();

        backButton = RetroUI.Button(content, "BACK", Close, 20, RetroUI.White);
        RetroUI.Size(backButton, 24f);
        Refresh();
    }

    void Refresh()
    {
        Show(musicSlider, musicNumber, GameAudio.MusicVolume);
        Show(sfxSlider, sfxNumber, GameAudio.SfxVolume);
        if (splitScreenButton != null) splitScreenButton.SetText(SplitScreenText);
    }

    static string SplitScreenText => GameOptions.SplitScreen ? "SPLIT SCREEN  ON" : "SPLIT SCREEN  OFF";

    void ToggleSplitScreen()
    {
        GameOptions.SplitScreen = !GameOptions.SplitScreen;
        splitScreenButton.SetText(SplitScreenText);
    }

    static void Show(Slider slider, Text number, float value)
    {
        slider.SetValueWithoutNotify(Mathf.Round(value * 10f));
        number.text = Mathf.RoundToInt(value * 10f).ToString();
    }

    static Slider AddVolume(Transform parent, string label, Action<float> apply, bool previewSound, out Text number)
    {
        var row = RetroUI.Row(parent, 22f, 8f);
        RetroUI.Size(RetroUI.Label(row.transform, label, 20, RetroUI.White), -1f, 80f);
        Slider slider = RetroUI.Slider(row.transform, 0f, 10f, true, RetroUI.Accent);
        RetroUI.Size(slider, -1f, 120f, 1f);
        Text shown = RetroUI.Label(row.transform, "", 20, RetroUI.Accent, TextAnchor.MiddleRight);
        RetroUI.Size(shown, -1f, 26f);
        number = shown;

        slider.onValueChanged.AddListener(v =>
        {
            apply(v / 10f);
            shown.text = Mathf.RoundToInt(v).ToString();
            // Let you hear the new level (the music is playing anyway).
            if (previewSound) GameAudio.Play(Sfx.Checkpoint);
        });
        return slider;
    }

    void Update()
    {
        if (Time.frameCount == openedFrame) return;
        Keyboard kb = Keyboard.current;
        bool back = kb != null && kb.escapeKey.wasPressedThisFrame;
        foreach (Gamepad pad in Gamepad.all)
            back |= pad.buttonEast.wasPressedThisFrame;
        if (back) Close();
    }

    public void Close()
    {
        if (!gameObject.activeSelf) return;
        GameAudio.SaveVolumes();
        GameAudio.Play(Sfx.UiBack, 0.7f);
        IsOpen = false;
        Current = null;
        closedFrame = Time.frameCount;
        if (EventSystem.current != null && previousSelection != null)
        {
            RetroUI.MuteHover = true;
            EventSystem.current.SetSelectedGameObject(previousSelection);
            RetroUI.MuteHover = false;
        }
        gameObject.SetActive(false);
        onClose?.Invoke();
    }

    void OnDestroy()
    {
        if (Current != this) return;
        IsOpen = false; // also when the scene changes while it is open
        Current = null;
        closedFrame = Time.frameCount;
    }
}
