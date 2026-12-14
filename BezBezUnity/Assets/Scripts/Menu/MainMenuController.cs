using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Retro start menu: pixel-art box art (Resources/BezBez/Art/BoxArt) behind a glowing pixel title and neon
/// buttons with the Asteroids Destroyer hover blip, menu music and a fade in from black.
///
/// The menu is baked into MainMenu.unity (menu "BezBez > Bake Main Menu"): the canvas, art, title and
/// buttons are real scene objects you can see and edit in the editor, and the buttons call
/// <see cref="Play"/>, <see cref="TrackRace"/>, <see cref="Options"/> and <see cref="Quit"/> from their
/// On Click lists. If the scene has not been baked, the same menu is built from code when it starts.
/// </summary>
public class MainMenuController : MonoBehaviour
{
    [Header("Baked menu (BezBez > Bake Main Menu)")]
    [Tooltip("The menu canvas in the scene. Empty = build the menu from code at start.")]
    public Canvas menuCanvas;
    [Tooltip("Selected at start, so a gamepad or the keyboard works straight away.")]
    public Button firstButton;

    // The old background: AI cars racing on a zoomed-in slice of track (MenuRaceShow, commented out).
    [Header("Old AI background (not used)")]
    public ProceduralTrackGenerator backgroundTrack;
    public Camera backgroundCamera;
    [Range(1, 8)] public int pixelSize = 3;

    [Header("Startup")]
    public float fadeInSeconds = 0.8f;

    const string BoxArtResource = "BezBez/Art/BoxArt";

    Image fade;
    float startTime;
    // PixelSplitScreen pixelView;

    void Start()
    {
        Time.timeScale = 1f;
        CleanUpMainGameLeftovers();
        RaceLobby.Clear(); // players join again from the join menu
        // BuildBackground(); // the AI race background, kept for later
        GameAudio.PlayMusic(MusicTrack.Menu); // keeps playing into the other menus

        _ = RetroUI.Font; // keeps the pixel font crisp (point filtering), also for baked text
        RetroUI.EnsureEventSystem();
        if (menuCanvas == null)
        {
            menuCanvas = BuildMenu(out Button[] buttons);
            buttons[0].onClick.AddListener(Play);
            buttons[1].onClick.AddListener(TrackRace);
            buttons[2].onClick.AddListener(Options);
            buttons[3].onClick.AddListener(Quit);
            firstButton = buttons[0];
        }

        // Fade in from black over everything (made at start only, so the scene view isn't black).
        fade = RetroUI.Solid(menuCanvas.transform, RetroUI.Black, "Fade");
        RetroUI.Stretch(fade.rectTransform);
        fade.raycastTarget = true;
        startTime = Time.unscaledTime;

        // Select PLAY so the keyboard and gamepad work straight away (without the hover blip).
        if (EventSystem.current != null && firstButton != null)
        {
            RetroUI.MuteHover = true;
            EventSystem.current.SetSelectedGameObject(firstButton.gameObject);
            RetroUI.MuteHover = false;
        }
    }

    void Update()
    {
        // if (pixelView != null) pixelView.pixelSize = pixelSize;

        if (fade == null) return;
        float t = Mathf.Clamp01((Time.unscaledTime - startTime) / Mathf.Max(0.01f, fadeInSeconds));
        // Fade in steps, like an old palette fade.
        fade.color = new Color(0f, 0f, 0f, 1f - Mathf.Round(t * 6f) / 6f);
        if (t >= 1f)
        {
            Destroy(fade.gameObject);
            fade = null;
        }
    }

    // ---------------------------------------------------------------- buttons (wired in the scene)

    // Both go through the join menu, where every gamepad and keyboard half can join in.
    public void Play()
    {
        RaceLobby.Destination = SceneNames.MainGame;
        LoadScene(SceneNames.PlayerJoin);
    }

    public void TrackRace()
    {
        RaceLobby.Destination = SceneNames.TrackGenerator;
        LoadScene(SceneNames.PlayerJoin);
    }

    public void Options() => OptionsMenu.Open(menuCanvas.transform);

    public void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ---------------------------------------------------------------- building

    /// <summary>
    /// Builds the menu canvas: box art filling the screen, title, the four buttons (PLAY, TRACK RACE,
    /// OPTIONS, QUIT, without click actions) and the controls line. Used by the baker in the editor and as
    /// the fallback when the scene was not baked.
    /// </summary>
    public static Canvas BuildMenu(out Button[] buttons)
    {
        Canvas canvas = RetroUI.CreateCanvas("Main Menu Canvas", 0);
        Transform root = canvas.transform;

        // Box art: covers the whole screen at any aspect ratio, crisp pixels.
        var art = RetroUI.Solid(root, Color.white, "Box Art");
        art.sprite = Resources.Load<Sprite>(BoxArtResource);
        art.preserveAspect = false;
        art.rectTransform.anchorMin = art.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        var fitter = RetroUI.GetOrAdd<AspectRatioFitter>(art.gameObject);
        fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fitter.aspectRatio = art.sprite != null ? art.sprite.rect.width / art.sprite.rect.height : 16f / 9f;

        // A dark backdrop behind the buttons so they read over the art.
        var backdrop = RetroUI.Solid(root, new Color(0f, 0f, 0f, 0.45f), "Button Backdrop");
        RetroUI.Place(backdrop.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -61f), new Vector2(214f, 166f));

        // Title
        var title = RetroUI.Label(root, "BEZBEZ", 80, RetroUI.White, TextAnchor.MiddleCenter, "Title");
        RetroUI.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -28f), new Vector2(420f, 80f));
        RetroUI.Glow(title, new Color(0f, 0f, 0f, 0.8f), 3f);
        RetroUI.Glow(title, new Color(RetroUI.PlayerOneColor.r, RetroUI.PlayerOneColor.g, RetroUI.PlayerOneColor.b, 0.5f), 5f);

        var subtitle = RetroUI.Label(root, "R A C I N G", 30, RetroUI.Accent, TextAnchor.MiddleCenter, "Subtitle");
        RetroUI.Place(subtitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -104f), new Vector2(300f, 30f));
        RetroUI.Glow(subtitle, new Color(0f, 0f, 0f, 0.8f), 2f);

        // Buttons
        buttons = new[]
        {
            RetroUI.Button(root, "PLAY", null, 20, RetroUI.White, "Play Button"),
            RetroUI.Button(root, "TRACK RACE  1-4P", null, 20, RetroUI.Accent, "Track Race Button"),
            RetroUI.Button(root, "OPTIONS", null, 20, RetroUI.White, "Options Button"),
            RetroUI.Button(root, "QUIT", null, 20, RetroUI.Dim, "Quit Button"),
        };
        for (int i = 0; i < buttons.Length; i++)
            RetroUI.Place((RectTransform)buttons[i].transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -4f - 38f * i), new Vector2(190f, 30f));

        var controls = RetroUI.Label(root, "GAMEPAD OR KEYBOARD     A / ENTER  SELECT     ESC  BACK", 10, RetroUI.White, TextAnchor.MiddleCenter, "Controls");
        RetroUI.Place(controls.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 12f), new Vector2(400f, 12f));
        RetroUI.Glow(controls, Color.black);

        OptionsMenu.Prepare(root); // the hidden OPTIONS page
        return canvas;
    }

    /// <summary>
    /// The main game keeps its HUD (Scene01Script) and GameState alive with DontDestroyOnLoad.
    /// Remove them when coming back to the menu, so they don't draw over it and the next game starts fresh.
    /// </summary>
    static void CleanUpMainGameLeftovers()
    {
        var hud = FindAnyObjectByType<Scene01Script>();
        if (hud != null) Destroy(hud.gameObject);
        if (GameState.Instance != null) Destroy(GameState.Instance.gameObject);
    }

    // The old background: a zoomed-in slice of track with AI cars racing along it (see MenuRaceShow.cs),
    // rendered with chunky pixels. To bring it back, uncomment this, the call in Start, the pixelView lines
    // and MenuRaceShow.cs, and hide the box art.
    //
    // void BuildBackground()
    // {
    //     if (backgroundCamera == null) backgroundCamera = Camera.main;
    //     if (backgroundCamera == null) return;
    //
    //     pixelView = gameObject.AddComponent<PixelSplitScreen>();
    //     pixelView.pixelSize = pixelSize;
    //     pixelView.Init(backgroundCamera, 1);
    //
    //     var show = gameObject.AddComponent<MenuRaceShow>();
    //     if (backgroundTrack != null)
    //         show.Begin(backgroundCamera, backgroundTrack.lineMaterial, backgroundTrack.asphaltColor, backgroundTrack.curbColor);
    //     else
    //         show.Begin(backgroundCamera, null, new Color(0.23f, 0.23f, 0.25f), new Color(0.86f, 0.13f, 0.13f));
    // }

    static void LoadScene(string sceneName)
    {
        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError($"Scene '{sceneName}' is not in the build scene list. Use the menu 'BezBez > Add Menu Scenes To Build Settings'.");
            return;
        }
        SceneManager.LoadScene(sceneName);
    }
}
