using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Track generator scene.
///  - Setup: the left half of the screen holds a few sliders; the track is rebuilt live and shown small in the
///    top-right corner. Below the preview: who is racing and the track's top 5 best laps.
///  - Race: one car per joined player, each driven by that player's own gamepad or keys, on a pixelated
///    split screen (1 = full, 2 = left / right, 3-4 = quadrants; with 3 players the 4th shows the whole track).
///    Checkpoints must be passed in order; an arrow shows the way when you are off the road, going the wrong
///    way or missed a checkpoint, and you can put the car back on the track at the last checkpoint.
///  - After the race, everyone whose best lap makes the track's top 5 enters three initials.
/// The Canvas UI is built from code when the scene starts.
/// </summary>
public class TrackGeneratorController : MonoBehaviour
{
    [Header("Scene references")]
    public ProceduralTrackGenerator generator;
    public Camera mainCamera;
    [Tooltip("Car for the FORMULA car type.")]
    public GameObject carPrefab;
    [Tooltip("Car for the RACER car type.")]
    public GameObject secondCarPrefab;

    [Header("Track")]
    public TrackSettings settings = new TrackSettings();
    [Tooltip("Remember the slider values between sessions (PlayerPrefs).")]
    public bool rememberSettings = true;
    public float countdownSeconds = 3f;

    [Header("Look")]
    [Tooltip("Screen pixels per game pixel. Higher = chunkier.")]
    [Range(1, 8)] public int pixelSize = 3;
    [Tooltip("Space around the track in the setup preview (bigger = smaller track).")]
    public float previewPadding = 1.1f;
    [Tooltip("Space around the track in the overview quadrant of a 3 player race.")]
    public float raceOverviewPadding = 1.05f;
    [Tooltip("Camera zoom (half the visible height, in world units) while following a car, by player count 1-4. Smaller = closer.")]
    public float[] followSizeByPlayers = { 4.6f, 4.2f, 3.3f, 3.3f };

    [Header("Cars")]
    [Tooltip("Engine force of the race cars at 50cc (the car prefabs keep 10 for the original main game).")]
    public float raceEngineForce = 12f;
    [Tooltip("Seconds the controls hint stays on screen after the start.")]
    public float raceHintSeconds = 6f;

    const string PrefsKey = "BezBez.TrackGenerator.Settings.v2";
    const float RebuildInterval = 0.05f;
    const int ArrowLookAhead = 12; // samples ahead along the road the guide arrow points at
    static readonly Rect PreviewArea = new Rect(0.5f, 0.5f, 0.5f, 0.5f); // top-right quarter of the screen
    const string SetupHint = "A / ENTER  SELECT     START  RACE     ESC  MENU";
    const string RacingHint = "STEER  STICK / WASD / ARROWS     GAS  RT, A / W, UP     BRAKE  LT, X / S, DOWN     HANDBRAKE  RB / SHIFT     " +
                              "BACK ON TRACK  Y / R / RIGHT CTRL     PAUSE  START / ESC";

    enum State { Editing, Countdown, Racing, Initials, Finished }
    State state = State.Editing;

    class Racer
    {
        public LobbyPlayer player;
        public int number;
        public Color color;
        public GameObject car;
        public RaceCar2DController controller;
        public CrossingWalls walls;
        public SpriteRenderer sprite;
        public int baseSortingOrder;
        public CameraFollow2D view;
        public Rect screenArea; // this player's part of the screen (normalized), where the HUD is

        public int trackIndex;
        public int nextCheckpoint, lastCheckpoint; // indices into generator.Checkpoints
        public float wrongWayTime;
        public bool wrongWayWarned;
        public float lapStartTime;
        public readonly List<float> lapTimes = new List<float>();
        public bool finished;
        public float totalTime;
        public int place;
        public float BestLap => lapTimes.Count > 0 ? lapTimes.Min() : float.PositiveInfinity;

        // Initials for the leaderboard
        public bool enteringInitials;
        public readonly char[] initials = { 'A', 'A', 'A' };
        public int initialsCursor;
        public RectTransform initialsPanel;
        public Text initialsText;
        public Leaderboard.Entry newRecord;

        // HUD
        public RectTransform area;
        public Text lapText, checkpointText, timeText, bestText, message;
        public Image arrow;
        public float messageHideTime;
    }

    readonly List<Racer> racers = new List<Racer>();
    readonly List<CameraFollow2D> cameraViews = new List<CameraFollow2D>();
    bool sharedView;      // several players on one full-screen view (split screen off in OPTIONS)
    Text overviewLabel;   // "TRACK" over the free quadrant of a 3 player split screen
    PixelSplitScreen splitScreen;
    PauseMenu pauseMenu;
    float raceStartTime, countdownEndTime, hintHideTime, lastSliderSound;
    int finishedCount, lastCountdownNumber;

    bool rebuildPending;
    float lastRebuildTime;

    // UI
    RectTransform canvasRect, editorPanel, previewFrame, playersPanel, raceHud, resultsPanel;
    Text statsText, playersText, recordsText, hintText, resultsText;
    RetroButton crossingStyleButton, speedClassButton;
    Button startButton, raceAgainButton;
    readonly List<Action> sliderRefreshers = new List<Action>();
    InputField seedField;
    int lastSeedFocusFrame = -10;

    // Bottom-right panel: racers + best laps, or the saved tracks list.
    bool showingSavedTracks;
    RectTransform racersView, tracksView, trackListContent, trackListViewport;
    Text panelTitle, recordsTitle, savedStatusText;
    RetroButton panelToggleButton;
    Button panelToggle, saveTrackButton;
    float savedStatusHideTime;

    // ---------------------------------------------------------------- lifecycle

    void Awake()
    {
        LoadSettings();
    }

    void Start()
    {
        if (generator == null) generator = FindAnyObjectByType<ProceduralTrackGenerator>();
        if (mainCamera == null) mainCamera = Camera.main;

        splitScreen = gameObject.AddComponent<PixelSplitScreen>();
        splitScreen.pixelSize = pixelSize;
        splitScreen.Init(mainCamera, RaceLobby.MaxPlayers);
        for (int i = 0; i < splitScreen.CameraCount; i++)
        {
            Camera cam = splitScreen.GetCamera(i);
            var follow = cam.GetComponent<CameraFollow2D>();
            if (follow == null) follow = cam.gameObject.AddComponent<CameraFollow2D>();
            cameraViews.Add(follow);
        }

        RaceLobby.PlayersOrDefault();
        BuildAllUI();
        EnterEditing(snapCamera: true);
    }

    void OnEnable() => GameOptions.Changed += OnOptionsChanged;

    void OnDisable()
    {
        GameOptions.Changed -= OnOptionsChanged;
        SaveSettings();
    }

    void Update()
    {
        splitScreen.pixelSize = pixelSize;
        if (pauseMenu.IsOpen || pauseMenu.ChangedThisFrame) return;

        if (state == State.Editing)
        {
            if (OptionsMenu.IsOpen || OptionsMenu.ClosedThisFrame) return;
            if (rebuildPending && Time.unscaledTime - lastRebuildTime >= RebuildInterval) RebuildPreview();
            KeepSelectedTrackVisible();
            if (savedStatusText.enabled && Time.unscaledTime >= savedStatusHideTime) savedStatusText.enabled = false;
            // Typing a seed: ESC / ENTER belong to the text box (also on the frame it closes).
            if (seedField.isFocused || Time.frameCount - lastSeedFocusFrame <= 1) return;
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) GoToMainMenu();
            else if (RaceLobby.Players.Any(PlayerControls.Start)) StartRace();
            return;
        }

        if (PauseMenu.PausePressed())
        {
            pauseMenu.Open();
            return;
        }

        if (state == State.Countdown)
        {
            float remaining = countdownEndTime - Time.time;
            if (remaining > 0f)
            {
                int number = Mathf.CeilToInt(remaining);
                if (number != lastCountdownNumber)
                {
                    lastCountdownNumber = number;
                    GameAudio.Play(Sfx.Countdown);
                    foreach (Racer r in racers) ShowMessage(r, number.ToString(), 40, 1f);
                }
            }
            else BeginRacing();
        }
        else if (state == State.Racing)
        {
            foreach (Racer r in racers)
            {
                if (r.finished) continue;
                TrackProgress(r);
                if (PlayerControls.Respawn(r.player)) Respawn(r);
            }
        }
        else if (state == State.Initials)
        {
            UpdateInitials();
        }

        foreach (Racer r in racers) UpdateSorting(r);
        UpdateHud();
        if (Time.time >= hintHideTime) hintText.enabled = false;
    }

    void LateUpdate()
    {
        if (seedField != null && seedField.isFocused) lastSeedFocusFrame = Time.frameCount;
    }

    // ---------------------------------------------------------------- states

    void EnterEditing(bool snapCamera)
    {
        DestroyCars();
        state = State.Editing;
        GameAudio.PlayMusic(MusicTrack.Menu);

        // Rebuild so knocked-over pylons are back in place.
        generator.Generate(settings);
        generator.SetControlPointsVisible(false);
        rebuildPending = false;
        lastRebuildTime = Time.unscaledTime;
        UpdateStats();
        UpdatePlayerList();
        RefreshSeedField();
        ShowPanelView(showingSavedTracks);

        editorPanel.gameObject.SetActive(true);
        previewFrame.gameObject.SetActive(true);
        playersPanel.gameObject.SetActive(true);
        raceHud.gameObject.SetActive(false);
        resultsPanel.gameObject.SetActive(false);
        ShowHint(SetupHint, float.PositiveInfinity);

        splitScreen.SetSingle(PreviewArea);
        CameraFollow2D view = cameraViews[0];
        view.overviewPadding = previewPadding;
        view.ShowOverview(generator.Bounds, snapCamera);

        Select(startButton);
    }

    void StartRace()
    {
        if (carPrefab == null)
        {
            Debug.LogError("TrackGeneratorController: no car prefab assigned.", this);
            return;
        }

        SaveSettings();
        Select(null); // the sticks and arrows drive now, not navigate the menu
        DestroyCars();
        GameAudio.PlayMusic(MusicTrack.Race);

        // Fresh track: puts pylons back after a previous race.
        generator.Generate(settings);
        generator.SetControlPointsVisible(false);
        rebuildPending = false;

        List<LobbyPlayer> players = RaceLobby.PlayersOrDefault();
        int playerCount = Mathf.Min(players.Count, RaceLobby.MaxPlayers);
        // The HUDs use the split screen corners also on a shared screen, so each player's box is in a corner.
        Rect[] areas = PixelSplitScreen.SplitRects(playerCount);
        BuildRaceHud(players, areas);

        float heading = generator.StartHeadingDegrees - 90f;
        for (int i = 0; i < racers.Count; i++)
        {
            Racer racer = racers[i];
            LobbyPlayer player = racer.player;
            GameObject prefab = player.carType == 1 && secondCarPrefab != null ? secondCarPrefab : carPrefab;
            racer.car = Instantiate(prefab, generator.GetGridPosition(i, playerCount), Quaternion.Euler(0f, 0f, heading));
            racer.car.name = $"P{racer.number} {player.Car.name}";

            racer.sprite = racer.car.GetComponentInChildren<SpriteRenderer>();
            if (racer.sprite != null)
            {
                Sprite white = CarStyles.GetSprite(player.carType);
                if (white != null) racer.sprite.sprite = white;
                racer.sprite.color = player.Color;
                racer.baseSortingOrder = racer.sprite.sortingOrder;
            }

            racer.controller = racer.car.GetComponent<RaceCar2DController>();
            if (racer.controller != null)
            {
                racer.controller.inputSource = () => PlayerControls.Drive(player);
                racer.controller.handbrakeSource = () => PlayerControls.Handbrake(player);
                racer.controller.enabled = false; // frozen until "GO!"
                if (racer.car.GetComponent<CarAudio>() == null) racer.car.AddComponent<CarAudio>();
                racer.controller.engineForce = raceEngineForce; // the prefab keeps the original main game value
                ApplySpeedClass(racer.car, racer.controller, settings.SpeedMultiplier);
                racer.walls = racer.car.AddComponent<CrossingWalls>();
                racer.walls.track = generator;
                racer.car.AddComponent<TireWallBumper>().track = generator;
                racer.car.AddComponent<CarBumper>();
            }

            // Smooth motion between physics steps, so the car doesn't stutter against the camera at speed.
            var body = racer.car.GetComponent<Rigidbody2D>();
            if (body != null) body.interpolation = RigidbodyInterpolation2D.Interpolate;
        }
        ApplyRaceViews(snap: true);

        finishedCount = 0;
        lastCountdownNumber = -1;
        countdownEndTime = Time.time + countdownSeconds;
        state = State.Countdown;

        editorPanel.gameObject.SetActive(false);
        previewFrame.gameObject.SetActive(false);
        playersPanel.gameObject.SetActive(false);
        resultsPanel.gameObject.SetActive(false);
        raceHud.gameObject.SetActive(true);
        ShowHint(RacingHint, countdownSeconds + raceHintSeconds);
    }

    /// <summary>
    /// Points the cameras at the cars: one view per player (split screen), or one shared full-screen view that
    /// shows the whole track from a fixed camera, as chosen on the OPTIONS page. Also used when that option changes mid-race.
    /// </summary>
    void ApplyRaceViews(bool snap)
    {
        int count = racers.Count;
        if (count == 0) return;
        sharedView = !GameOptions.SplitScreen;

        if (sharedView)
        {
            splitScreen.SetSingle(new Rect(0f, 0f, 1f, 1f));
            // One camera, fixed over the whole track.
            CameraFollow2D view = cameraViews[0];
            view.overviewPadding = raceOverviewPadding;
            view.ShowOverview(generator.Bounds, snap);
            foreach (Racer r in racers) r.view = view;
        }
        else
        {
            splitScreen.SetSplit(count);
            for (int i = 0; i < count; i++)
            {
                Racer r = racers[i];
                r.view = cameraViews[i];
                r.view.followSize = FollowSizeFor(count);
                if (r.car != null) r.view.Follow(r.car.transform, snap);
            }

            // With 3 players the free quadrant shows the whole track.
            if (count == 3)
            {
                CameraFollow2D overview = cameraViews[3];
                overview.overviewPadding = raceOverviewPadding;
                overview.ShowOverview(generator.Bounds, snap: true);
            }
        }
        if (overviewLabel != null) overviewLabel.enabled = !sharedView;
    }

    float FollowSizeFor(int players) =>
        followSizeByPlayers != null && followSizeByPlayers.Length > 0
            ? followSizeByPlayers[Mathf.Clamp(players - 1, 0, followSizeByPlayers.Length - 1)]
            : 4.5f;

    /// <summary>Split screen switched on the OPTIONS page (e.g. from the pause menu): change the views now.</summary>
    void OnOptionsChanged()
    {
        if (state != State.Editing) ApplyRaceViews(snap: true);
    }

    void BeginRacing()
    {
        state = State.Racing;
        raceStartTime = Time.time;
        GameAudio.Play(Sfx.Go);
        foreach (Racer r in racers)
        {
            if (r.controller != null) r.controller.enabled = true;
            r.lapStartTime = Time.time;
            r.trackIndex = generator.FindClosestIndex(r.car.transform.position);
            if (r.walls != null) r.walls.ResetState(r.trackIndex);
            r.nextCheckpoint = 1;
            r.lastCheckpoint = 0;
            ShowMessage(r, "GO!", 40, 0.8f);
        }
    }

    // ---------------------------------------------------------------- race progress

    /// <summary>
    /// Follows the car along the track. A checkpoint counts when the car drives forward over it; the start line
    /// (checkpoint 0) finishes a lap once every other checkpoint of the lap was passed in order.
    /// </summary>
    void TrackProgress(Racer r)
    {
        if (r.car == null) return;
        int n = generator.Centerline.Count;
        Vector2 position = r.car.transform.position;

        int previous = r.trackIndex;
        int index = generator.FindClosestIndex(position, previous);
        // Lost the way (e.g. a shortcut across the grass)? Look everywhere.
        if (Vector2.Distance(generator.PointAt(index), position) > settings.width * 2.5f)
        {
            int anywhere = generator.FindClosestIndex(position);
            if (Vector2.Distance(generator.PointAt(anywhere), position) < Vector2.Distance(generator.PointAt(index), position) - 1f) index = anywhere;
        }
        r.trackIndex = index;

        int forward = generator.ForwardDistance(previous, index);
        int moved = forward <= n / 2 ? forward : forward - n;
        IReadOnlyList<int> checkpoints = generator.Checkpoints;
        if (moved > 0 && moved <= 20 && checkpoints.Count > 0)
        {
            int toCheckpoint = generator.ForwardDistance(previous, checkpoints[r.nextCheckpoint]);
            if (toCheckpoint > 0 && toCheckpoint <= moved) PassCheckpoint(r);
        }

        // Wrong way: driving against the direction of the track for a moment.
        float speed = r.controller != null ? r.controller.CurrentSpeed : 0f;
        Vector2 velocity = r.controller != null ? r.controller.velocity : Vector2.zero;
        bool backwards = speed > 1f && Vector2.Dot(velocity, generator.TangentAt(index)) < -0.5f * speed;
        r.wrongWayTime = backwards ? r.wrongWayTime + Time.deltaTime : Mathf.Max(0f, r.wrongWayTime - Time.deltaTime * 2f);
        if (r.wrongWayTime > 0.8f && !r.wrongWayWarned)
        {
            r.wrongWayWarned = true;
            ShowMessage(r, "WRONG WAY", 30, 1.5f);
            GameAudio.Play(Sfx.WrongWay);
        }
        if (r.wrongWayTime <= 0f) r.wrongWayWarned = false;
    }

    void PassCheckpoint(Racer r)
    {
        int count = generator.Checkpoints.Count;
        if (r.nextCheckpoint == 0)
        {
            r.lastCheckpoint = 0;
            r.nextCheckpoint = 1 % count;
            CompleteLap(r);
            return;
        }

        r.lastCheckpoint = r.nextCheckpoint;
        r.nextCheckpoint = (r.nextCheckpoint + 1) % count;
        GameAudio.Play(Sfx.Checkpoint);
        ShowMessage(r, $"CHECKPOINT {r.lastCheckpoint}/{count - 1}", 20, 0.9f);
    }

    /// <summary>The checkpoint is behind the car (it skipped it), so it has to go back.</summary>
    bool MissedCheckpoint(Racer r)
    {
        int n = generator.Centerline.Count;
        int cp = generator.Checkpoints[r.nextCheckpoint];
        return generator.ForwardDistance(r.trackIndex, cp) > n / 2 && generator.ForwardDistance(cp, r.trackIndex) > 6;
    }

    /// <summary>Back on the road at the last checkpoint passed, standing still, facing the right way.</summary>
    void Respawn(Racer r)
    {
        int index = generator.Checkpoints[r.lastCheckpoint];
        Vector2 position = generator.PointAt(index);
        Vector2 tangent = generator.TangentAt(index);
        float angle = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg - 90f;

        r.car.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, 0f, angle));
        var body = r.car.GetComponent<Rigidbody2D>();
        if (body != null)
        {
            body.position = position;
            body.rotation = angle;
        }
        if (r.controller != null) r.controller.velocity = Vector2.zero;
        if (r.walls != null) r.walls.ResetState(index);
        r.trackIndex = index;
        r.wrongWayTime = 0f;
        ShowMessage(r, "BACK ON TRACK", 20, 0.8f);
        GameAudio.Play(Sfx.UiBack);
    }

    void UpdateSorting(Racer r)
    {
        // Draw the car above the bridge while it is driving over one.
        if (r.sprite != null)
            r.sprite.sortingOrder = r.walls != null && r.walls.OnBridge ? ProceduralTrackGenerator.BridgeCarSortingOrder : r.baseSortingOrder;
    }

    void CompleteLap(Racer r)
    {
        float lapTime = Time.time - r.lapStartTime;
        bool isBest = r.lapTimes.Count == 0 || lapTime < r.lapTimes.Min();
        r.lapTimes.Add(lapTime);
        r.lapStartTime = Time.time;

        if (r.lapTimes.Count >= settings.laps)
        {
            FinishRacer(r);
            return;
        }

        bool finalLap = r.lapTimes.Count + 1 == settings.laps;
        string text = finalLap ? "FINAL LAP" : $"LAP {r.lapTimes.Count + 1}";
        if (isBest && r.lapTimes.Count > 1) text += "  BEST!";
        ShowMessage(r, text, 20, 1.5f);
        GameAudio.Play(finalLap ? Sfx.FinalLap : Sfx.Lap);
    }

    void FinishRacer(Racer r)
    {
        r.finished = true;
        r.totalTime = Time.time - raceStartTime;
        r.place = ++finishedCount;
        if (r.controller != null) r.controller.enabled = false;
        ShowMessage(r, racers.Count > 1 ? $"FINISHED {Ordinal(r.place)}" : "FINISHED", 30, float.PositiveInfinity);
        GameAudio.Play(Sfx.Finish);

        if (finishedCount >= racers.Count) EndRace();
    }

    /// <summary>Everyone finished: records first (initials), then the results.</summary>
    void EndRace()
    {
        string key = Leaderboard.KeyFor(settings);
        List<Leaderboard.Entry> board = Leaderboard.Load(key);
        List<int> qualifiers = Leaderboard.Qualifiers(board, racers.Select(r => r.BestLap).ToList());

        if (qualifiers.Count == 0)
        {
            ShowResults();
            return;
        }

        state = State.Initials;
        GameAudio.Play(Sfx.Record);
        foreach (int i in qualifiers) BeginInitials(racers[i]);
    }

    void ShowResults(ICollection<Leaderboard.Entry> newRecords = null)
    {
        state = State.Finished;
        var text = new StringBuilder();
        foreach (Racer r in racers.OrderBy(x => x.place))
        {
            string color = ColorUtility.ToHtmlStringRGB(r.color);
            string place = racers.Count > 1 ? Ordinal(r.place) + "  " : "";
            text.AppendLine($"{place}<color=#{color}>P{r.number}</color>   {FormatTime(r.totalTime)}   BEST LAP {FormatTime(r.BestLap)}");
        }
        text.AppendLine();
        text.AppendLine($"<color=#FFD140>RECORDS FOR SEED #{settings.seed} {settings.SpeedClassName}  (BEST LAP)</color>");
        text.Append(Leaderboard.Format(Leaderboard.Load(Leaderboard.KeyFor(settings)), "FFD140", newRecords));
        resultsText.text = text.ToString();

        foreach (Racer r in racers)
        {
            r.message.enabled = false;
            if (r.initialsPanel != null) r.initialsPanel.gameObject.SetActive(false);
        }
        resultsPanel.gameObject.SetActive(true);
        Select(raceAgainButton);
    }

    void DestroyCars()
    {
        foreach (Racer r in racers)
            if (r.car != null) Destroy(r.car);
        racers.Clear();
    }

    void GoToMainMenu() => LoadScene(SceneNames.MainMenu);

    void GoToJoinMenu()
    {
        RaceLobby.Destination = SceneNames.TrackGenerator;
        LoadScene(SceneNames.PlayerJoin);
    }

    void LoadScene(string sceneName)
    {
        SaveSettings();
        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError($"Scene '{sceneName}' is not in the build scene list. Use the menu 'BezBez > Add Menu Scenes To Build Settings'.");
            return;
        }
        SceneManager.LoadScene(sceneName);
    }

    // ---------------------------------------------------------------- initials

    void BeginInitials(Racer r)
    {
        r.enteringInitials = true;
        r.initialsCursor = 0;
        r.message.enabled = false;

        var panel = RetroUI.Panel(r.area, "Initials", r.color, 0.92f);
        RetroUI.Place(panel, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(170f, 96f));
        r.initialsPanel = panel;
        var title = RetroUI.Label(panel, $"NEW RECORD!  {FormatTime(r.BestLap)}", 20, RetroUI.Accent, TextAnchor.UpperCenter);
        RetroUI.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(166f, 20f));
        var sub = RetroUI.Label(panel, $"P{r.number}  ENTER YOUR INITIALS", 10, RetroUI.White, TextAnchor.UpperCenter);
        RetroUI.Place(sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(166f, 12f));
        r.initialsText = RetroUI.Label(panel, "", 30, RetroUI.White, TextAnchor.MiddleCenter);
        RetroUI.Place(r.initialsText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -6f), new Vector2(166f, 30f));
        var help = RetroUI.Label(panel, "UP / DOWN  LETTER     A / E / ENTER  OK", 10, RetroUI.Dim, TextAnchor.LowerCenter);
        RetroUI.Place(help.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(166f, 12f));
    }

    void UpdateInitials()
    {
        bool blink = Mathf.Repeat(Time.unscaledTime, 0.5f) < 0.3f;
        foreach (Racer r in racers)
        {
            if (!r.enteringInitials) continue;
            LobbyPlayer p = r.player;

            Vector2Int move = PlayerControls.Navigate(p);
            if (move.y != 0)
            {
                int letter = (r.initials[r.initialsCursor] - 'A' + move.y + 26) % 26;
                r.initials[r.initialsCursor] = (char)('A' + letter);
                GameAudio.Play(Sfx.Letter);
            }
            else if (move.x != 0)
            {
                r.initialsCursor = Mathf.Clamp(r.initialsCursor + move.x, 0, 2);
                GameAudio.Play(Sfx.Letter);
            }
            else if (PlayerControls.Back(p) && r.initialsCursor > 0)
            {
                r.initialsCursor--;
                GameAudio.Play(Sfx.UiBack);
            }
            else if (PlayerControls.Confirm(p))
            {
                GameAudio.Play(Sfx.UiSelect);
                if (r.initialsCursor < 2) r.initialsCursor++;
                else
                {
                    r.enteringInitials = false;
                    r.newRecord = new Leaderboard.Entry { initials = new string(r.initials), time = r.BestLap };
                }
            }

            var text = new StringBuilder();
            for (int i = 0; i < 3; i++)
            {
                bool current = r.enteringInitials && i == r.initialsCursor;
                string letter = r.initials[i].ToString();
                text.Append(current ? $"<color=#{(blink ? "FFD140" : "FFFFFF")}>[{letter}]</color>" : $" {letter} ");
                if (i < 2) text.Append(' ');
            }
            r.initialsText.text = r.enteringInitials ? text.ToString() : $"{new string(r.initials)}  SAVED";
        }

        if (racers.Any(r => r.enteringInitials)) return;

        // Everyone is done: save the new records together.
        string key = Leaderboard.KeyFor(settings);
        List<Leaderboard.Entry> board = Leaderboard.Load(key);
        var added = racers.Where(r => r.newRecord != null).Select(r => r.newRecord).ToList();
        board.AddRange(added);
        Leaderboard.Save(key, board);
        ShowResults(added);
    }

    // ---------------------------------------------------------------- editing

    void OnSettingsChanged() => rebuildPending = true;

    void RebuildPreview()
    {
        rebuildPending = false;
        lastRebuildTime = Time.unscaledTime;
        generator.Generate(settings);
        generator.SetControlPointsVisible(false);
        cameraViews[0].SetOverviewBounds(generator.Bounds);
        UpdateStats();
    }

    void RandomSeed()
    {
        RangeAttribute range = TrackSettings.GetRange(nameof(TrackSettings.seed));
        int seed;
        do seed = UnityEngine.Random.Range((int)range.min, (int)range.max + 1);
        while (seed == settings.seed);
        settings.seed = seed;
        RefreshSeedField();
        OnSettingsChanged();
    }

    /// <summary>Typing in the seed box rebuilds the track as you type.</summary>
    void OnSeedTyped(string text)
    {
        if (!int.TryParse(text, out int seed)) return;
        RangeAttribute range = TrackSettings.GetRange(nameof(TrackSettings.seed));
        seed = Mathf.Clamp(seed, (int)range.min, (int)range.max);
        if (seed == settings.seed) return;
        settings.seed = seed;
        GameAudio.Play(Sfx.Letter, 0.6f);
        OnSettingsChanged();
    }

    void RefreshSeedField()
    {
        if (seedField != null) seedField.SetTextWithoutNotify(settings.seed.ToString());
    }

    void SurpriseMe()
    {
        settings.Randomize();
        RefreshAllControls();
        OnSettingsChanged();
    }

    /// <summary>Puts every slider, toggle and the seed box back in line with the settings.</summary>
    void RefreshAllControls()
    {
        RefreshSliders();
        crossingStyleButton.SetText(CrossingStyleText);
        speedClassButton.SetText(SpeedClassText);
        RefreshSeedField();
    }

    // ---------------------------------------------------------------- speed class

    /// <summary>50cc -> 100cc -> 150cc -> 200cc -> 50cc. Each class has its own records.</summary>
    void CycleSpeedClass()
    {
        settings.speedClass = (settings.speedClass + 1) % TrackSettings.SpeedClassNames.Length;
        speedClassButton.SetText(SpeedClassText);
        GameAudio.Play(Sfx.UiMove, 0.6f, 0.8f + settings.speedClass * 0.2f);
        UpdateStats();
        MarkCurrentTrack();
    }

    string SpeedClassText => $"SPEED {settings.SpeedClassName}";

    // The button keeps one color; the label says the class.
    static Color SpeedClassColor => new Color(1f, 0.45f, 0.3f);

    /// <summary>
    /// Makes a car <paramref name="multiplier"/> times faster: top speed and acceleration both scale (engine
    /// force, friction and the off-road / mud speed caps), and it turns sqrt(multiplier) times quicker so the
    /// faster classes still make the corners.
    /// </summary>
    static void ApplySpeedClass(GameObject car, RaceCar2DController controller, float multiplier)
    {
        if (Mathf.Approximately(multiplier, 1f)) return;
        controller.engineForce *= multiplier;
        controller.baseFrictionCoefficient *= multiplier;
        controller.offRoadSpeed *= multiplier;
        controller.onMudSpeed *= multiplier;
        controller.onRoadSpeed *= multiplier;
        float turn = Mathf.Sqrt(multiplier);
        controller.onRoadTurnSpeed *= turn;
        controller.offRoadTurnSpeed *= turn;
        controller.onMudTurnSpeed *= turn;

        var audio = car.GetComponent<CarAudio>();
        if (audio != null) audio.topSpeed *= multiplier; // the engine reaches the redline at the new top speed
        var skids = car.GetComponent<SkidMarks>();
        if (skids != null)
        {
            skids.minSpeed *= multiplier;
            skids.brakeSpeed *= multiplier;
        }
    }

    // ---------------------------------------------------------------- saved tracks

    void TogglePanelView()
    {
        ShowPanelView(!showingSavedTracks);
        Select(panelToggle);
    }

    void ShowPanelView(bool savedTracks)
    {
        showingSavedTracks = savedTracks;
        racersView.gameObject.SetActive(!savedTracks);
        tracksView.gameObject.SetActive(savedTracks);
        panelTitle.text = savedTracks ? "SAVED TRACKS" : "RACE INFO";
        panelToggleButton.SetText(savedTracks ? "SHOW RACERS" : "SAVED TRACKS");
        if (savedTracks) RebuildTrackList();
    }

    void SaveCurrentTrack()
    {
        bool added = SavedTracks.Add(settings);
        savedStatusText.text = added ? "SAVED!" : "ALREADY SAVED";
        savedStatusText.color = added ? RetroUI.Accent : RetroUI.Dim;
        savedStatusText.enabled = true;
        savedStatusHideTime = Time.unscaledTime + 1.5f;
        if (added) GameAudio.Play(Sfx.Checkpoint, 0.7f);
        RebuildTrackList();
        trackListContent.anchoredPosition = Vector2.zero; // the new track is at the top
    }

    void LoadSavedTrack(TrackSettings saved)
    {
        // Copy only the saved values, so the fixed shape tuning stays as it is.
        JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(saved), settings);
        settings.Clamp();
        RefreshAllControls();
        OnSettingsChanged();
        MarkCurrentTrack();
    }

    void DeleteSavedTrack(int index)
    {
        SavedTracks.RemoveAt(index);
        GameAudio.Play(Sfx.UiBack);
        RebuildTrackList();

        // Keep a controller's selection in the list: the row that took its place, else the one above, else SAVE.
        SelectTrackRow(index);
    }

    void RebuildTrackList()
    {
        // Rows are destroyed at the end of the frame, so take them out of the layout now.
        trackRows.Clear();
        RetroUI.ClearChildren(trackListContent);

        List<TrackSettings> tracks = SavedTracks.Load();
        if (tracks.Count == 0)
        {
            var empty = RetroUI.Label(trackListContent, "NO SAVED TRACKS YET.\nPRESS SAVE TRACK TO KEEP THIS ONE.", 10, RetroUI.Dim, TextAnchor.UpperLeft);
            RetroUI.Size(empty, 24f);
            return;
        }

        for (int i = 0; i < tracks.Count; i++)
        {
            TrackSettings track = tracks[i];
            int index = i;

            var row = RetroUI.Row(trackListContent, 18f, 3f);
            var load = RetroUI.Button(row.transform, "", () => LoadSavedTrack(track), 10, RetroUI.White, "Load " + i);
            Text label = load.GetComponentInChildren<Text>();
            label.alignment = TextAnchor.MiddleLeft;
            label.horizontalOverflow = HorizontalWrapMode.Wrap; // too long: cut off, never under the X
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.rectTransform.offsetMin = new Vector2(5f, 0f);
            label.rectTransform.offsetMax = new Vector2(-2f, 0f);
            RetroUI.Size(load, 18f, 0f, 1f);
            var delete = RetroUI.Button(row.transform, "X", () => DeleteSavedTrack(index), 10, new Color(1f, 0.3f, 0.3f), "Delete " + i);
            RetroUI.Size(delete, 18f, 18f);
            trackRows.Add((load.GetComponent<RetroButton>(), JsonUtility.ToJson(track), TrackSummary(track)));
        }
        MarkCurrentTrack();
    }

    readonly List<(RetroButton button, string json, string summary)> trackRows = new List<(RetroButton, string, string)>();

    /// <summary>The saved track that matches the current settings gets a marker.</summary>
    void MarkCurrentTrack()
    {
        string current = JsonUtility.ToJson(settings);
        foreach (var row in trackRows)
            if (row.button != null) row.button.SetText(row.json == current ? "<color=#FFD140>></color> " + row.summary : row.summary);
    }

    void SelectTrackRow(int index)
    {
        Button[] loads = trackListContent.GetComponentsInChildren<Button>().Where(b => b.name.StartsWith("Load")).ToArray();
        Select(loads.Length > 0 ? loads[Mathf.Clamp(index, 0, loads.Length - 1)] : saveTrackButton);
    }

    static string TrackSummary(TrackSettings t)
    {
        string kind = t.crossings == 0 ? "LOOP" : $"{t.crossings}{(t.Intersections ? " X-ING" : " BRIDGE")}";
        float best = Leaderboard.BestTime(t);
        string record = float.IsInfinity(best) ? "--:--.---" : Leaderboard.FormatTime(best);
        return $"#{t.seed}  {kind}  {t.turns} TURNS  {t.laps} LAPS  {t.SpeedClassName}  <color=#FFD140>{record}</color>";
    }

    /// <summary>Scrolls the saved tracks list so the row a controller or keyboard selected is in view.</summary>
    void KeepSelectedTrackVisible()
    {
        if (!showingSavedTracks || EventSystem.current == null) return;
        GameObject selected = EventSystem.current.currentSelectedGameObject;
        if (selected == null || !selected.transform.IsChildOf(trackListContent)) return;

        var corners = new Vector3[4];
        ((RectTransform)selected.transform).GetWorldCorners(corners);
        float rowBottom = corners[0].y, rowTop = corners[1].y;
        trackListViewport.GetWorldCorners(corners);
        float viewBottom = corners[0].y, viewTop = corners[1].y;

        float shift = 0f;
        if (rowTop > viewTop) shift = viewTop - rowTop;
        else if (rowBottom < viewBottom) shift = viewBottom - rowBottom;
        if (shift != 0f) trackListContent.position += new Vector3(0f, shift, 0f);
    }

    void ToggleCrossingStyle()
    {
        settings.crossingStyle = settings.Intersections ? 0 : 1;
        crossingStyleButton.SetText(CrossingStyleText);
        OnSettingsChanged();
    }

    string CrossingStyleText => settings.Intersections ? "INTERSECTIONS" : "BRIDGES";

    void RefreshSliders()
    {
        foreach (Action refresh in sliderRefreshers) refresh();
    }

    void UpdateStats()
    {
        int crossings = generator.Crossings.Count;
        string kind = settings.Intersections ? "INTERSECTION" : "BRIDGE";
        statsText.text = $"{generator.Length:0} M LAP   {crossings} {kind}{(crossings == 1 ? "" : "S")}   " +
                         $"{generator.Checkpoints.Count - 1} CHECKPOINTS";
        recordsTitle.text = $"BEST  #{settings.seed} {settings.SpeedClassName}";
        recordsText.text = Leaderboard.Format(Leaderboard.Load(Leaderboard.KeyFor(settings)));
        MarkCurrentTrack();
    }

    void UpdatePlayerList()
    {
        var text = new StringBuilder();
        foreach (LobbyPlayer p in RaceLobby.PlayersOrDefault())
        {
            string color = ColorUtility.ToHtmlStringRGB(p.Color);
            text.AppendLine($"<color=#{color}>P{p.number}  {p.Car.name}</color>");
        }
        playersText.text = text.ToString().TrimEnd();
    }

    void LoadSettings()
    {
        if (rememberSettings && PlayerPrefs.HasKey(PrefsKey))
        {
            try { JsonUtility.FromJsonOverwrite(PlayerPrefs.GetString(PrefsKey), settings); }
            catch (Exception e) { Debug.LogWarning($"Could not load saved track settings: {e.Message}"); }
        }
        settings.Clamp();
    }

    void SaveSettings()
    {
        if (!rememberSettings) return;
        PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(settings));
        PlayerPrefs.Save();
    }

    static void Select(Selectable selectable)
    {
        if (EventSystem.current == null) return;
        RetroUI.MuteHover = true;
        EventSystem.current.SetSelectedGameObject(selectable != null ? selectable.gameObject : null);
        RetroUI.MuteHover = false;
    }

    // ---------------------------------------------------------------- UI: building

    /// <summary>
    /// Builds the setup screen, results and pause menu, or (when the scene starts) finds the ones baked into the
    /// scene by "BezBez > Bake All UI" and hooks them up. Race HUDs and saved track rows are made as needed.
    /// </summary>
    public void BuildAllUI()
    {
        BuildUI();
        pauseMenu = PauseMenu.Create(("RESTART RACE", StartRace), ("EDIT TRACK", () => EnterEditing(snapCamera: false)));
    }

    void BuildUI()
    {
        RetroUI.EnsureEventSystem();
        sliderRefreshers.Clear();
        using var reuse = RetroUI.ReuseBaked();
        Canvas canvas = RetroUI.CreateCanvas("Track Generator Canvas", 10);
        canvasRect = (RectTransform)canvas.transform;

        raceHud = RetroUI.Rect("Race HUD", canvasRect);
        RetroUI.Stretch(raceHud);

        BuildEditorPanel();
        BuildPreviewFrame();
        BuildPlayersPanel();
        BuildResultsPanel();

        hintText = RetroUI.Label(canvasRect, "", 10, RetroUI.White, TextAnchor.MiddleCenter, "Hint");
        if (RetroUI.Fresh(hintText))
        {
            hintText.rectTransform.anchorMin = new Vector2(0f, 0f);
            hintText.rectTransform.anchorMax = new Vector2(1f, 0f);
            hintText.rectTransform.pivot = new Vector2(0.5f, 0f);
            hintText.rectTransform.sizeDelta = new Vector2(0f, 12f);
            hintText.rectTransform.anchoredPosition = new Vector2(0f, 3f);
        }
        RetroUI.Glow(hintText, Color.black);

        OptionsMenu.Prepare(canvasRect);

        // Saved the way the setup screen looks: the results and the saved tracks list are shown when needed.
        resultsPanel.gameObject.SetActive(false);
        tracksView.gameObject.SetActive(false);
    }

    /// <summary>The settings: the whole left half of the screen.</summary>
    void BuildEditorPanel()
    {
        editorPanel = RetroUI.Panel(canvasRect, "Setup Panel", RetroUI.Dim, 0.92f);
        if (RetroUI.Fresh(editorPanel))
        {
            editorPanel.anchorMin = new Vector2(0f, 0f);
            editorPanel.anchorMax = new Vector2(0.5f, 1f);
            editorPanel.offsetMin = new Vector2(0f, 0f);
            editorPanel.offsetMax = new Vector2(0f, 0f);
        }

        var content = RetroUI.Rect("Content", editorPanel);
        RetroUI.Stretch(content, 0f, 0f, 0f, 14f); // room for the hint line
        RetroUI.Column(content, 2f, 10);

        var title = RetroUI.Label(content, "TRACK SETUP", 30, RetroUI.White);
        RetroUI.Glow(title, new Color(RetroUI.Accent.r, RetroUI.Accent.g, RetroUI.Accent.b, 0.35f), 2f);
        RetroUI.Size(title, 24f);

        // Seed: type one in (mouse + keyboard), or roll a random one. Same seed = same records.
        var seedRow = RetroUI.Row(content, 22f, 8f);
        RetroUI.Size(RetroUI.Label(seedRow.transform, "SEED", 20, RetroUI.White), -1f, 92f);
        seedField = RetroUI.InputField(seedRow.transform, "0-9999", 20, RetroUI.Accent, InputField.ContentType.IntegerNumber, 4);
        seedField.navigation = new Navigation { mode = Navigation.Mode.None }; // controllers use RANDOM instead
        seedField.onValueChanged.AddListener(OnSeedTyped);
        seedField.onEndEdit.AddListener(_ => RefreshSeedField());
        RetroUI.Size(seedField, 22f, 60f, 1f);
        RetroUI.Size(RetroUI.Button(seedRow.transform, "RANDOM", RandomSeed, 20, RetroUI.Accent), 22f, 90f);

        AddSlider(content, nameof(TrackSettings.crossings), "CROSSINGS");
        var styleRow = RetroUI.Row(content, 22f, 8f);
        RetroUI.Size(RetroUI.Label(styleRow.transform, "CROSS AS", 20, RetroUI.White), -1f, 92f);
        var styleButton = RetroUI.Button(styleRow.transform, CrossingStyleText, ToggleCrossingStyle, 20, RetroUI.Accent, "Cross As Button");
        crossingStyleButton = styleButton.GetComponent<RetroButton>();
        RetroUI.Size(styleButton, 22f, 0f, 1f);

        AddSlider(content, nameof(TrackSettings.turns), "CORNERS");
        AddSlider(content, nameof(TrackSettings.size), "SIZE");
        AddSlider(content, nameof(TrackSettings.width), "ROAD WIDTH");
        AddSlider(content, nameof(TrackSettings.obstacles), "OBSTACLES");
        AddSlider(content, nameof(TrackSettings.laps), "LAPS");

        var buttons = RetroUI.Row(content, 22f, 6f);
        RetroUI.Size(RetroUI.Button(buttons.transform, "SURPRISE ME", SurpriseMe, 20), 22f, 0f, 1f);
        var speed = RetroUI.Button(buttons.transform, SpeedClassText, CycleSpeedClass, 20, SpeedClassColor, "Speed Class Button");
        speedClassButton = speed.GetComponent<RetroButton>();
        RetroUI.Size(speed, 22f, 0f, 1f);

        statsText = RetroUI.Label(content, "", 10, RetroUI.Dim);
        RetroUI.Size(statsText, 12f);

        var spacer = RetroUI.Rect("Spacer", content);
        RetroUI.Size(spacer).flexibleHeight = 1f;

        startButton = RetroUI.Button(content, "START RACE", StartRace, 30, RetroUI.Accent);
        RetroUI.Size(startButton, 32f);
        var bottom = RetroUI.Row(content, 20f, 6f);
        RetroUI.Size(RetroUI.Button(bottom.transform, "PLAYERS", GoToJoinMenu, 20, RetroUI.White), 20f, 0f, 1f);
        RetroUI.Size(RetroUI.Button(bottom.transform, "OPTIONS", () => OptionsMenu.Open(canvasRect), 20, RetroUI.White), 20f, 0f, 1f);
        RetroUI.Size(RetroUI.Button(bottom.transform, "MAIN MENU", GoToMainMenu, 20, RetroUI.Dim), 20f, 0f, 1f);
    }

    /// <summary>A frame around the track preview in the top-right corner (the preview itself is a PixelSplitScreen view).</summary>
    void BuildPreviewFrame()
    {
        previewFrame = RetroUI.Rect("Preview Frame", canvasRect);
        if (RetroUI.Fresh(previewFrame))
        {
            previewFrame.anchorMin = PreviewArea.min;
            previewFrame.anchorMax = PreviewArea.max;
            previewFrame.offsetMin = previewFrame.offsetMax = Vector2.zero;
        }
        RetroUI.Frame(previewFrame, RetroUI.Dim, 2f);

        var label = RetroUI.Label(previewFrame, "PREVIEW", 10, RetroUI.Accent, TextAnchor.UpperLeft);
        RetroUI.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(6f, -4f), new Vector2(80f, 12f));
        RetroUI.Glow(label, Color.black);
    }

    /// <summary>
    /// Bottom right: who is racing and this seed's best laps, or (with the button in its header) a scrolling
    /// list of saved tracks to load or delete, with a button to save the current one.
    /// </summary>
    void BuildPlayersPanel()
    {
        playersPanel = RetroUI.Panel(canvasRect, "Players Panel", RetroUI.Dim, 0.92f);
        if (RetroUI.Fresh(playersPanel))
        {
            playersPanel.anchorMin = new Vector2(0.5f, 0f);
            playersPanel.anchorMax = new Vector2(1f, 0.5f);
            playersPanel.offsetMin = new Vector2(0f, 14f);
            playersPanel.offsetMax = Vector2.zero;
        }

        // Header: what is shown, and the button that switches.
        const float headerHeight = 26f;
        var header = RetroUI.Rect("Header", playersPanel);
        if (RetroUI.Fresh(header))
        {
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = new Vector2(1f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.offsetMin = new Vector2(10f, -headerHeight);
            header.offsetMax = new Vector2(-6f, -4f);
        }
        panelTitle = RetroUI.Label(header, "", 20, RetroUI.White);
        RetroUI.Stretch(panelTitle.rectTransform);
        panelToggle = RetroUI.Button(header, "SAVED TRACKS", TogglePanelView, 10, RetroUI.Accent, "Panel Toggle Button");
        panelToggleButton = panelToggle.GetComponent<RetroButton>();
        var toggleRect = (RectTransform)panelToggle.transform;
        if (RetroUI.Fresh(toggleRect))
        {
            toggleRect.anchorMin = new Vector2(1f, 0f);
            toggleRect.anchorMax = new Vector2(1f, 1f);
            toggleRect.pivot = new Vector2(1f, 0.5f);
            toggleRect.sizeDelta = new Vector2(86f, 0f);
            toggleRect.anchoredPosition = Vector2.zero;
        }

        // View 1: racers + records.
        racersView = RetroUI.Rect("Racers View", playersPanel);
        RetroUI.Stretch(racersView, 0f, headerHeight - 6f, 0f, 0f);
        playersText = AddColumn(racersView, "RACERS", 0f, 0.45f, 20, out _);
        recordsText = AddColumn(racersView, "BEST LAPS", 0.45f, 1f, 20, out recordsTitle);

        // View 2: saved tracks.
        tracksView = RetroUI.Rect("Saved Tracks View", playersPanel);
        RetroUI.Stretch(tracksView, 8f, headerHeight + 2f, 6f, 6f);

        saveTrackButton = RetroUI.Button(tracksView, "SAVE THIS TRACK", SaveCurrentTrack, 10, RetroUI.Accent);
        var saveRect = (RectTransform)saveTrackButton.transform;
        RetroUI.Place(saveRect, new Vector2(0f, 1f), Vector2.zero, new Vector2(110f, 18f));
        savedStatusText = RetroUI.Label(tracksView, "", 10, RetroUI.Accent);
        RetroUI.Place(savedStatusText.rectTransform, new Vector2(0f, 1f), new Vector2(118f, 0f), new Vector2(120f, 18f));
        savedStatusText.enabled = false;
        trackRows.Clear();

        BuildTrackList(tracksView, 22f);
    }

    /// <summary>A ScrollRect (mouse wheel, drag or scrollbar; a controller's selection scrolls it too).</summary>
    void BuildTrackList(RectTransform parent, float top)
    {
        var scrollRoot = RetroUI.Rect("Track List", parent);
        RetroUI.Stretch(scrollRoot, 0f, top, 0f, 0f);
        var scroll = RetroUI.GetOrAdd<ScrollRect>(scrollRoot.gameObject);
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 20f;
        scroll.inertia = false;

        // The viewport catches the wheel and drags, and clips the rows.
        var viewport = RetroUI.Solid(scrollRoot, new Color(0f, 0f, 0f, 0.01f), "Viewport");
        viewport.raycastTarget = true;
        RetroUI.Stretch(viewport.rectTransform, 0f, 0f, 8f, 0f);
        RetroUI.GetOrAdd<RectMask2D>(viewport.gameObject);
        trackListViewport = viewport.rectTransform;

        trackListContent = RetroUI.Rect("Content", viewport.transform);
        trackListContent.anchorMin = new Vector2(0f, 1f);
        trackListContent.anchorMax = new Vector2(1f, 1f);
        trackListContent.pivot = new Vector2(0.5f, 1f);
        trackListContent.offsetMin = trackListContent.offsetMax = Vector2.zero;
        var layout = RetroUI.Column(trackListContent, 3f, 0);
        layout.padding = new RectOffset(0, 0, 1, 1);
        RetroUI.GetOrAdd<ContentSizeFitter>(trackListContent.gameObject).verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // A thin pixel scrollbar on the right.
        var barBackground = RetroUI.Solid(scrollRoot, new Color(1f, 1f, 1f, 0.08f), "Scrollbar");
        barBackground.raycastTarget = true;
        var barRect = barBackground.rectTransform;
        barRect.anchorMin = new Vector2(1f, 0f);
        barRect.anchorMax = new Vector2(1f, 1f);
        barRect.pivot = new Vector2(1f, 0.5f);
        barRect.sizeDelta = new Vector2(4f, 0f);
        barRect.anchoredPosition = Vector2.zero;
        var slideArea = RetroUI.Rect("Sliding Area", barRect);
        RetroUI.Stretch(slideArea);
        var handle = RetroUI.Solid(slideArea, RetroUI.Dim, "Handle");
        handle.raycastTarget = true;
        handle.rectTransform.sizeDelta = Vector2.zero;
        var bar = RetroUI.GetOrAdd<Scrollbar>(barBackground.gameObject);
        bar.handleRect = handle.rectTransform;
        bar.targetGraphic = handle;
        bar.direction = Scrollbar.Direction.BottomToTop;
        bar.transition = Selectable.Transition.None;
        bar.navigation = new Navigation { mode = Navigation.Mode.None };

        scroll.viewport = trackListViewport;
        scroll.content = trackListContent;
        scroll.verticalScrollbar = bar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
    }

    static Text AddColumn(RectTransform panel, string title, float from, float to, int fontSize, out Text titleLabel)
    {
        var column = RetroUI.Rect(title, panel);
        column.anchorMin = new Vector2(from, 0f);
        column.anchorMax = new Vector2(to, 1f);
        column.offsetMin = column.offsetMax = Vector2.zero;
        RetroUI.Column(column, 2f, 10);
        titleLabel = RetroUI.Label(column, title, 20, RetroUI.Accent);
        RetroUI.Size(titleLabel, 18f);
        var text = RetroUI.Label(column, "", fontSize, RetroUI.White, TextAnchor.UpperLeft);
        text.lineSpacing = 0.8f;
        RetroUI.Size(text, 90f);
        return text;
    }

    /// <summary>Adds a slider row bound to a TrackSettings field; its limits come from the field's [Range].</summary>
    void AddSlider(Transform parent, string fieldName, string label)
    {
        FieldInfo field = typeof(TrackSettings).GetField(fieldName);
        RangeAttribute range = TrackSettings.GetRange(fieldName);
        bool isInt = field.FieldType == typeof(int);

        var row = RetroUI.Row(parent, 22f, 8f);
        RetroUI.Size(RetroUI.Label(row.transform, label, 20, RetroUI.White), -1f, 92f);
        Slider slider = RetroUI.Slider(row.transform, range.min, range.max, isInt, RetroUI.Accent);
        RetroUI.Size(slider, -1f, 80f, 1f);
        Text value = RetroUI.Label(row.transform, "", 20, RetroUI.Accent, TextAnchor.MiddleRight);
        RetroUI.Size(value, -1f, 30f);

        float Read() => isInt ? (int)field.GetValue(settings) : (float)field.GetValue(settings);
        string Format(float v) => isInt ? ((int)v).ToString() : v.ToString("0.0");

        slider.onValueChanged.AddListener(v =>
        {
            if (isInt) field.SetValue(settings, Mathf.RoundToInt(v));
            else field.SetValue(settings, v);
            value.text = Format(v);
            if (Time.unscaledTime - lastSliderSound > 0.06f)
            {
                lastSliderSound = Time.unscaledTime;
                GameAudio.Play(Sfx.UiMove, 0.4f, 0.8f + (v - range.min) / Mathf.Max(0.01f, range.max - range.min) * 0.6f);
            }
            OnSettingsChanged();
        });

        Action refresh = () =>
        {
            float v = Read();
            slider.SetValueWithoutNotify(v);
            value.text = Format(v);
        };
        sliderRefreshers.Add(refresh);
        refresh();
    }

    void BuildResultsPanel()
    {
        resultsPanel = RetroUI.Panel(canvasRect, "Results", RetroUI.Accent, 0.92f);
        RetroUI.Place(resultsPanel, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(280f, 210f));

        var content = RetroUI.Rect("Content", resultsPanel);
        RetroUI.Stretch(content);
        RetroUI.Column(content, 3f, 6).childAlignment = TextAnchor.UpperCenter;

        RetroUI.Size(RetroUI.Label(content, "RESULTS", 20, RetroUI.Accent, TextAnchor.MiddleCenter), 18f);
        resultsText = RetroUI.Label(content, "", 10, RetroUI.White, TextAnchor.UpperCenter);
        RetroUI.Size(resultsText, 150f);

        var buttons = RetroUI.Row(content, 18f, 3f);
        raceAgainButton = RetroUI.Button(buttons.transform, "RACE AGAIN", StartRace, 10, RetroUI.Accent);
        RetroUI.Size(raceAgainButton, 18f, 0f, 1f);
        RetroUI.Size(RetroUI.Button(buttons.transform, "EDIT TRACK", () => EnterEditing(snapCamera: false), 10), 18f, 0f, 1f);
        RetroUI.Size(RetroUI.Button(buttons.transform, "MENU", GoToMainMenu, 10, RetroUI.Dim), 18f, 0f, 1f);
    }

    /// <summary>
    /// One HUD per player, in that player's part of the screen. The info box sits in the outer corner and the
    /// messages at the outer edge, so the middle of the screen stays clear.
    /// </summary>
    void BuildRaceHud(List<LobbyPlayer> players, Rect[] areas)
    {
        RetroUI.ClearChildren(raceHud);
        overviewLabel = null;
        bool quadrants = areas.Length > 2;

        for (int i = 0; i < players.Count && i < areas.Length; i++)
        {
            LobbyPlayer player = players[i];
            var racer = new Racer { player = player, number = player.number, color = player.Color };
            racers.Add(racer);

            racer.screenArea = areas[i];
            racer.area = RetroUI.Rect($"P{racer.number} HUD", raceHud);
            racer.area.anchorMin = areas[i].min;
            racer.area.anchorMax = areas[i].max;
            racer.area.offsetMin = racer.area.offsetMax = Vector2.zero;

            // The "this way" arrow next to the car (positioned every frame).
            racer.arrow = RetroUI.Solid(racer.area, racer.color, "Arrow");
            racer.arrow.sprite = RetroUI.ArrowSprite;
            racer.arrow.rectTransform.sizeDelta = new Vector2(18f, 18f);
            RetroUI.Glow(racer.arrow, Color.black);
            racer.arrow.enabled = false;

            bool right = areas.Length > 1 && areas[i].xMin >= 0.5f;
            bool bottom = quadrants && areas[i].yMax <= 0.5f;
            var corner = new Vector2(right ? 1f : 0f, bottom ? 0f : 1f);

            var box = RetroUI.Panel(racer.area, "Info", racer.color, 0.6f);
            box.GetComponent<Image>().raycastTarget = false;
            RetroUI.Place(box, corner, new Vector2(right ? -4f : 4f, bottom ? 16f : -4f), new Vector2(100f, 56f));

            var content = RetroUI.Rect("Content", box);
            RetroUI.Stretch(content);
            RetroUI.Column(content, 0f, 4);

            var top = RetroUI.Row(content, 16f, 4f);
            RetroUI.Size(RetroUI.Label(top.transform, $"P{racer.number}", 20, racer.color), -1f, 22f);
            racer.lapText = RetroUI.Label(top.transform, "", 20, RetroUI.White, TextAnchor.MiddleRight);
            RetroUI.Size(racer.lapText, -1f, 0f, 1f);

            racer.checkpointText = RetroUI.Label(content, "", 10, RetroUI.Accent);
            RetroUI.Size(racer.checkpointText, 10f);
            racer.timeText = RetroUI.Label(content, "", 10, RetroUI.White);
            RetroUI.Size(racer.timeText, 10f);
            racer.bestText = RetroUI.Label(content, "", 10, RetroUI.Dim);
            RetroUI.Size(racer.bestText, 10f);

            // Countdown and lap messages: small, at the outer edge of the player's view.
            racer.message = RetroUI.Label(racer.area, "", 30, RetroUI.White, TextAnchor.MiddleCenter, "Message");
            RetroUI.Place(racer.message.rectTransform, new Vector2(0.5f, bottom ? 0f : 1f), new Vector2(0f, bottom ? 18f : -8f), new Vector2(200f, 40f));
            RetroUI.Glow(racer.message, Color.black, 2f);
            racer.message.enabled = false;
        }

        if (areas.Length > players.Count)
        {
            var label = overviewLabel = RetroUI.Label(raceHud, "TRACK", 10, RetroUI.Dim, TextAnchor.UpperRight, "Overview Label");
            Rect free = areas[players.Count];
            label.rectTransform.anchorMin = free.min;
            label.rectTransform.anchorMax = free.max;
            label.rectTransform.offsetMin = new Vector2(0f, 0f);
            label.rectTransform.offsetMax = new Vector2(-6f, -4f);
        }
    }

    // ---------------------------------------------------------------- UI: updating

    void UpdateHud()
    {
        int checkpointCount = Mathf.Max(1, generator.Checkpoints.Count - 1);
        foreach (Racer r in racers)
        {
            r.lapText.text = $"LAP {Mathf.Min(r.lapTimes.Count + 1, settings.laps)}/{settings.laps}";
            int passed = r.nextCheckpoint == 0 ? checkpointCount : r.nextCheckpoint - 1;
            r.checkpointText.text = r.finished ? "FINISHED" : $"CHECKPOINT {passed}/{checkpointCount}";

            float time = state == State.Countdown ? 0f
                : r.finished ? r.totalTime
                : Time.time - raceStartTime;
            r.timeText.text = $"TIME  {FormatTime(time)}";
            r.bestText.text = r.lapTimes.Count > 0 ? $"BEST  {FormatTime(r.BestLap)}" : "BEST  --:--.---";

            UpdateArrow(r);
            if (r.message.enabled && Time.time >= r.messageHideTime) r.message.enabled = false;
        }
    }

    /// <summary>
    /// Points the way when the player could be lost: off the road, going the wrong way, or past a checkpoint
    /// they missed (then it points back at that checkpoint).
    /// </summary>
    void UpdateArrow(Racer r)
    {
        bool racing = state == State.Racing && !r.finished && r.car != null && r.controller != null;
        if (!racing)
        {
            r.arrow.enabled = false;
            return;
        }

        bool missed = MissedCheckpoint(r);
        bool lost = !r.controller.OnRoad || r.wrongWayTime > 0.4f || missed;
        r.arrow.enabled = lost && Mathf.Repeat(Time.time, 0.6f) < 0.45f;
        if (!r.arrow.enabled) return;

        Vector2 carPosition = r.car.transform.position;
        Vector2 target = missed
            ? generator.PointAt(generator.Checkpoints[r.nextCheckpoint])
            : generator.PointAt(r.trackIndex + ArrowLookAhead);
        Vector2 direction = target - carPosition;
        if (direction.sqrMagnitude < 0.01f) direction = generator.TangentAt(r.trackIndex);
        direction.Normalize();

        Camera cam = r.view.GetComponent<Camera>();
        Vector3 viewport = cam.WorldToViewportPoint(carPosition);
        var anchor = new Vector2(Mathf.Clamp01(viewport.x), Mathf.Clamp01(viewport.y));
        if (sharedView)
        {
            // The view is the whole screen, but the arrow lives in the player's HUD area.
            Rect area = r.screenArea;
            anchor = new Vector2((anchor.x - area.x) / area.width, (anchor.y - area.y) / area.height);
        }
        RectTransform rect = r.arrow.rectTransform;
        rect.anchorMin = rect.anchorMax = anchor;
        rect.anchoredPosition = direction * 26f;
        rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f);
        if (missed) ShowMessage(r, "MISSED CHECKPOINT", 20, 0.2f);
    }

    void ShowMessage(Racer r, string text, int size, float duration)
    {
        r.message.text = text;
        r.message.fontSize = size;
        r.messageHideTime = Time.time + duration;
        r.message.enabled = true;
    }

    void ShowHint(string text, float duration)
    {
        hintText.text = text;
        hintText.enabled = true;
        hintHideTime = Time.time + duration;
    }

    static string Ordinal(int place) => place switch { 1 => "1ST", 2 => "2ND", 3 => "3RD", _ => place + "TH" };

    static string FormatTime(float seconds) => float.IsInfinity(seconds) ? "--:--.---" : Leaderboard.FormatTime(seconds);
}
