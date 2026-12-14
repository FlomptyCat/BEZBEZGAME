using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The player join menu, like Asteroids Destroyer's: every gamepad (and each half of the keyboard) presses a
/// button to join, picks a car color (up / down) and car type (left / right), and readies up. When everyone
/// who joined is ready, a 3-2-1 countdown starts and the game moves on to the track setup.
/// The Canvas UI is baked into the scene ("BezBez > Bake All UI"); the code finds it when the scene starts.
/// </summary>
public class JoinMenuController : MonoBehaviour
{
    public float countdownSeconds = 3f;

    class Card
    {
        public RectTransform root;
        public Image frame;
        public Outline glow;
        public GameObject joined, empty;
        public Text number, device, colorName, carName, status, joinPrompt;
        public Image car;
    }

    readonly List<Card> cards = new List<Card>();
    Text countdownText;
    float countdownEnd = -1f;
    int lastCountdownNumber = -1;

    void Start()
    {
        Time.timeScale = 1f;

        // Coming back from the race: everyone stays joined but has to ready up again.
        RaceLobby.Players.RemoveAll(p => p.device == null || !p.Connected);
        for (int i = 0; i < RaceLobby.Players.Count; i++)
        {
            RaceLobby.Players[i].number = i + 1;
            RaceLobby.Players[i].ready = false;
        }

        GameAudio.PlayMusic(MusicTrack.Menu); // continues from the main menu
        BuildUI();
    }

    void Update()
    {
        HandleJoins();

        foreach (LobbyPlayer p in RaceLobby.Players.ToArray())
        {
            if (!p.Connected)
            {
                RaceLobby.Remove(p);
                continue;
            }
            HandlePlayer(p);
        }

        Keyboard kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame)
        {
            LoadScene(SceneNames.MainMenu);
            return;
        }

        UpdateCountdown();
        RefreshCards();
    }

    // ---------------------------------------------------------------- joining

    void HandleJoins()
    {
        if (RaceLobby.Players.Count >= RaceLobby.MaxPlayers) return;

        foreach (Gamepad pad in Gamepad.all)
        {
            if (RaceLobby.IsJoined(pad)) continue;
            if (pad.buttonSouth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame) Join(pad, KeyboardSide.None);
            else if (pad.buttonEast.wasPressedThisFrame && RaceLobby.Players.Count == 0) LoadScene(SceneNames.MainMenu);
            if (RaceLobby.Players.Count >= RaceLobby.MaxPlayers) return;
        }

        Keyboard kb = Keyboard.current;
        if (kb == null) return;
        if (!RaceLobby.IsJoined(KeyboardSide.Left) && PlayerControls.ConfirmKey(KeyboardSide.Left)) Join(kb, KeyboardSide.Left);
        if (RaceLobby.Players.Count >= RaceLobby.MaxPlayers) return;
        if (!RaceLobby.IsJoined(KeyboardSide.Right) && PlayerControls.ConfirmKey(KeyboardSide.Right)) Join(kb, KeyboardSide.Right);
    }

    static void Join(InputDevice device, KeyboardSide keys)
    {
        RaceLobby.Add(device, keys);
        GameAudio.Play(Sfx.Join);
    }

    /// <summary>Up / down = color, left / right = car, confirm = ready, back = un-ready, then leave.</summary>
    static void HandlePlayer(LobbyPlayer p)
    {
        if (PlayerControls.Back(p))
        {
            if (p.ready)
            {
                p.ready = false;
                GameAudio.Play(Sfx.Unready);
            }
            else
            {
                RaceLobby.Remove(p);
                GameAudio.Play(Sfx.Leave);
            }
            return;
        }

        if (PlayerControls.Confirm(p))
        {
            p.ready = !p.ready;
            GameAudio.Play(p.ready ? Sfx.Ready : Sfx.Unready);
            return;
        }

        if (p.ready) return;
        Vector2Int move = PlayerControls.Navigate(p);
        if (move == Vector2Int.zero) return;

        int colors = CarStyles.Colors.Length, cars = CarStyles.Cars.Length;
        if (move.y != 0) p.colorIndex = ((p.colorIndex + move.y) % colors + colors) % colors; // up = next color
        if (move.x != 0) p.carType = ((p.carType + move.x) % cars + cars) % cars;
        GameAudio.Play(Sfx.UiMove, 0.7f, move.x != 0 ? 0.8f : 1.2f);
    }

    void UpdateCountdown()
    {
        bool allReady = RaceLobby.Players.Count > 0 && RaceLobby.Players.TrueForAll(p => p.ready);
        if (!allReady)
        {
            countdownEnd = -1f;
            lastCountdownNumber = -1;
            countdownText.text = RaceLobby.Players.Count == 0 ? "" : "WAITING FOR EVERYONE TO READY UP";
            countdownText.fontSize = 20;
            return;
        }

        if (countdownEnd < 0f) countdownEnd = Time.unscaledTime + countdownSeconds;
        float remaining = countdownEnd - Time.unscaledTime;
        if (remaining <= 0f)
        {
            GameAudio.Play(Sfx.Go);
            LoadScene(RaceLobby.Destination);
            return;
        }
        int number = Mathf.CeilToInt(remaining);
        if (number != lastCountdownNumber)
        {
            lastCountdownNumber = number;
            GameAudio.Play(Sfx.Countdown);
        }
        countdownText.text = $"STARTING IN {Mathf.CeilToInt(remaining)}";
        countdownText.fontSize = 30;
    }

    static void LoadScene(string sceneName)
    {
        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError($"Scene '{sceneName}' is not in the build scene list. Use the menu 'BezBez > Add Menu Scenes To Build Settings'.");
            return;
        }
        SceneManager.LoadScene(sceneName);
    }

    // ---------------------------------------------------------------- UI

    /// <summary>Builds the menu, or (when the scene starts) finds the one baked into the scene by "BezBez > Bake All UI".</summary>
    public void BuildUI()
    {
        RetroUI.EnsureEventSystem();
        cards.Clear();
        using var reuse = RetroUI.ReuseBaked();
        Transform canvas = RetroUI.CreateCanvas("Join Menu Canvas", 0).transform;

        var space = RetroUI.Solid(canvas, RetroUI.Black, "Starfield");
        RetroUI.Stretch(space.rectTransform);
        RetroUI.GetOrAdd<UIPixelStarfield>(space.gameObject);

        var title = RetroUI.Label(canvas, "JOIN THE RACE", 40, RetroUI.White, TextAnchor.MiddleCenter, "Title");
        RetroUI.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(400f, 40f));
        RetroUI.Glow(title, new Color(1f, 1f, 1f, 0.25f), 2f);
        RetroUI.Glow(title, new Color(RetroUI.Accent.r, RetroUI.Accent.g, RetroUI.Accent.b, 0.35f), 3f);

        const float cardWidth = 140f, gap = 10f;
        float left = -(RaceLobby.MaxPlayers * cardWidth + (RaceLobby.MaxPlayers - 1) * gap) * 0.5f + cardWidth * 0.5f;
        for (int i = 0; i < RaceLobby.MaxPlayers; i++)
            cards.Add(BuildCard(canvas, i, new Vector2(left + i * (cardWidth + gap), 4f), new Vector2(cardWidth, 222f)));

        countdownText = RetroUI.Label(canvas, "", 20, RetroUI.Accent, TextAnchor.MiddleCenter, "Countdown");
        RetroUI.Place(countdownText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(500f, 30f));
        RetroUI.Glow(countdownText, Color.black, 2f);

        var help = RetroUI.Label(canvas,
            "GAMEPAD  A JOIN / READY   B BACK   D-PAD CHANGE CAR          KEYS  WASD + E   /   ARROWS + ENTER          ESC  MENU",
            10, RetroUI.Dim, TextAnchor.MiddleCenter, "Controls");
        RetroUI.Place(help.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(620f, 12f));
    }

    Card BuildCard(Transform canvas, int index, Vector2 position, Vector2 size)
    {
        var card = new Card();
        var background = RetroUI.Solid(canvas, new Color(0f, 0f, 0f, 0.8f), $"P{index + 1} Card");
        card.root = RetroUI.Place(background.rectTransform, new Vector2(0.5f, 0.5f), position, size);
        card.frame = RetroUI.Frame(card.root, RetroUI.Dim);
        card.glow = RetroUI.GetOrAdd<Outline>(card.frame.gameObject);
        card.glow.effectDistance = new Vector2(2f, -2f);
        card.glow.enabled = false;

        // Empty slot
        card.empty = RetroUI.Rect("Empty", card.root).gameObject;
        RetroUI.Stretch((RectTransform)card.empty.transform);
        var emptyNumber = RetroUI.Label(card.empty.transform, $"P{index + 1}", 30, RetroUI.Dim, TextAnchor.UpperCenter);
        RetroUI.Place(emptyNumber.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(120f, 30f));
        card.joinPrompt = RetroUI.Label(card.empty.transform, "PRESS\nA  /  E  /  ENTER\nTO JOIN", 20, RetroUI.White, TextAnchor.MiddleCenter);
        card.joinPrompt.lineSpacing = 0.9f;
        RetroUI.Place(card.joinPrompt.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -6f), new Vector2(130f, 70f));

        // Joined player
        card.joined = RetroUI.Rect("Joined", card.root).gameObject;
        Transform joined = card.joined.transform;
        RetroUI.Stretch((RectTransform)joined);

        card.number = RetroUI.Label(joined, $"P{index + 1}", 30, RetroUI.White, TextAnchor.UpperLeft);
        RetroUI.Place(card.number.rectTransform, new Vector2(0f, 1f), new Vector2(8f, -6f), new Vector2(60f, 30f));
        card.device = RetroUI.Label(joined, "", 10, RetroUI.Dim, TextAnchor.UpperRight);
        RetroUI.Place(card.device.rectTransform, new Vector2(1f, 1f), new Vector2(-8f, -10f), new Vector2(80f, 12f));

        card.car = RetroUI.Solid(joined, Color.white, "Car");
        card.car.preserveAspect = true;
        RetroUI.Place(card.car.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -92f), new Vector2(60f, 100f));
        card.car.rectTransform.pivot = new Vector2(0.5f, 0.5f); // centered, whatever the sprite size

        card.carName = RetroUI.Label(joined, "", 20, RetroUI.White, TextAnchor.MiddleCenter);
        RetroUI.Place(card.carName.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 54f), new Vector2(136f, 18f));
        card.colorName = RetroUI.Label(joined, "", 10, RetroUI.White, TextAnchor.MiddleCenter);
        RetroUI.Place(card.colorName.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 38f), new Vector2(136f, 12f));
        card.status = RetroUI.Label(joined, "", 20, RetroUI.Dim, TextAnchor.MiddleCenter);
        card.joined.SetActive(false); // shown when a player joins
        RetroUI.Place(card.status.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(136f, 20f));
        return card;
    }

    void RefreshCards()
    {
        bool blink = Mathf.Repeat(Time.unscaledTime, 1f) < 0.65f;

        for (int i = 0; i < cards.Count; i++)
        {
            Card card = cards[i];
            LobbyPlayer p = i < RaceLobby.Players.Count ? RaceLobby.Players[i] : null;
            card.joined.SetActive(p != null);
            card.empty.SetActive(p == null);

            if (p == null)
            {
                card.frame.color = RetroUI.Dim;
                card.glow.enabled = false;
                card.joinPrompt.enabled = blink;
                continue;
            }

            Color color = p.Color;
            card.frame.color = color;
            card.glow.enabled = p.ready;
            card.glow.effectColor = new Color(color.r, color.g, color.b, 0.5f);
            card.number.color = color;
            card.device.text = p.DeviceLabel;

            Sprite sprite = CarStyles.GetSprite(p.carType);
            if (card.car.sprite != sprite)
            {
                card.car.sprite = sprite;
                if (sprite != null)
                {
                    // Draw every car at 2 UI units per sprite pixel, so both car types are to scale.
                    card.car.rectTransform.sizeDelta = sprite.rect.size * 2f;
                }
            }
            card.car.color = color;

            card.carName.text = p.ready ? p.Car.name : $"<  {p.Car.name}  >";
            card.colorName.text = p.ready ? p.ColorName : $"^  {p.ColorName}  v";
            card.colorName.color = color;
            card.status.text = p.ready ? "READY!" : ReadyPrompt(p);
            card.status.color = p.ready ? RetroUI.Accent : (blink ? RetroUI.White : RetroUI.Dim);
        }
    }

    static string ReadyPrompt(LobbyPlayer p) => p.Gamepad != null ? "A  READY"
        : p.keys == KeyboardSide.Right ? "ENTER  READY"
        : "E  READY";
}
