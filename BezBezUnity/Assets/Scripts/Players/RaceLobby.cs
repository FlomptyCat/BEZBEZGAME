using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>Which keys a keyboard player uses. Two players can share one keyboard.</summary>
public enum KeyboardSide { None, Left, Right, Both }

/// <summary>One player who joined in the join menu: their device, car and color.</summary>
public class LobbyPlayer
{
    public int number;                  // 1-based, in join order
    public InputDevice device;          // a Gamepad, the Keyboard, or null = any keyboard keys + any gamepad
    public KeyboardSide keys = KeyboardSide.None;
    public int colorIndex;
    public int carType;
    public bool ready;
    public int joinFrame;

    // Per-player input state (see PlayerControls).
    internal Vector2 smoothedKeys;
    internal int smoothedFrame = -1;
    internal Vector2Int heldStick;

    public Color Color => CarStyles.Colors[colorIndex].color;
    public string ColorName => CarStyles.Colors[colorIndex].name;
    public CarStyles.CarType Car => CarStyles.Cars[carType];
    public Gamepad Gamepad => device as Gamepad;

    /// <summary>"GAMEPAD", "WASD", "ARROWS" or "KEYS + PAD".</summary>
    public string DeviceLabel => Gamepad != null ? "GAMEPAD"
        : keys == KeyboardSide.Left ? "WASD"
        : keys == KeyboardSide.Right ? "ARROWS"
        : "KEYS + PAD";

    /// <summary>The device is still plugged in (a player with no device always counts as connected).</summary>
    public bool Connected => device == null || device.added;
}

/// <summary>
/// The players who joined, kept between scenes (join menu -> track generator -> race), like the
/// PlayerInputManager players in Asteroids Destroyer.
/// </summary>
public static class RaceLobby
{
    public const int MaxPlayers = 4;
    public static readonly List<LobbyPlayer> Players = new List<LobbyPlayer>();

    /// <summary>The scene the join menu starts when everyone is ready: the track race, or the original main game.</summary>
    public static string Destination = SceneNames.TrackGenerator;

    public static void Clear() => Players.Clear();

    /// <summary>
    /// The joined players, or one default player (keyboard + any gamepad) when the race scene was started
    /// directly without going through the join menu.
    /// </summary>
    public static List<LobbyPlayer> PlayersOrDefault()
    {
        if (Players.Count == 0) Add(null, KeyboardSide.Both);
        return Players;
    }

    public static LobbyPlayer Add(InputDevice device, KeyboardSide keys)
    {
        var player = new LobbyPlayer
        {
            number = Players.Count + 1,
            device = device,
            keys = keys,
            colorIndex = FreeColor(Players.Count),
            carType = Players.Count % CarStyles.Cars.Length,
            joinFrame = Time.frameCount,
        };
        Players.Add(player);
        return player;
    }

    public static void Remove(LobbyPlayer player)
    {
        Players.Remove(player);
        for (int i = 0; i < Players.Count; i++) Players[i].number = i + 1;
    }

    public static bool IsJoined(InputDevice device) => Players.Exists(p => p.device == device && device != null);
    public static bool IsJoined(KeyboardSide side) => Players.Exists(p => p.keys == side || p.keys == KeyboardSide.Both);

    static int FreeColor(int slot)
    {
        int preferred = CarStyles.DefaultColors[slot % CarStyles.DefaultColors.Length];
        for (int i = 0; i < CarStyles.Colors.Length; i++)
        {
            int index = (preferred + i) % CarStyles.Colors.Length;
            if (!Players.Exists(p => p.colorIndex == index)) return index;
        }
        return preferred;
    }
}

/// <summary>Car colors (the Asteroids Destroyer neon palette) and car types.</summary>
public static class CarStyles
{
    public readonly struct NamedColor
    {
        public readonly string name;
        public readonly Color color;
        public NamedColor(string name, float r, float g, float b) { this.name = name; color = new Color(r, g, b, 1f); }
    }

    public readonly struct CarType
    {
        public readonly string name;
        public readonly string spriteResource;
        public CarType(string name, string spriteResource) { this.name = name; this.spriteResource = spriteResource; }
    }

    public static readonly NamedColor[] Colors =
    {
        new NamedColor("NEON RED", 1f, 0.12f, 0.2f),
        new NamedColor("ELECTRIC ORANGE", 1f, 0.45f, 0.05f),
        new NamedColor("NEON CORAL", 1f, 0.45f, 0.4f),
        new NamedColor("NEON YELLOW", 1f, 0.93f, 0.12f),
        new NamedColor("ELECTRIC LIME", 0.8f, 1f, 0f),
        new NamedColor("UFO GREEN", 0.24f, 0.82f, 0.44f),
        new NamedColor("CHARTREUSE", 0.5f, 1f, 0f),
        new NamedColor("ELECTRIC BLUE", 0.15f, 0.45f, 1f),
        new NamedColor("NEON AQUA", 0.2f, 1f, 0.85f),
        new NamedColor("ELECTRIC CYAN", 0f, 0.92f, 1f),
        new NamedColor("NEON PINK", 1f, 0.38f, 0.78f),
        new NamedColor("HOT PINK", 1f, 0.1f, 0.55f),
        new NamedColor("NEON MAGENTA", 0.95f, 0.15f, 1f),
        new NamedColor("PROTON PURPLE", 0.6f, 0.3f, 1f),
    };

    /// <summary>Starting color per join slot: red, blue, yellow, green.</summary>
    public static readonly int[] DefaultColors = { 0, 7, 3, 5 };

    /// <summary>White car sprites, so any color can be applied as a tint.</summary>
    public static readonly CarType[] Cars =
    {
        new CarType("FORMULA", "BezBez/Cars/CarF1"),
        new CarType("RACER", "BezBez/Cars/CarRacer"),
    };

    static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

    public static Sprite GetSprite(int carType)
    {
        string path = Cars[Mathf.Clamp(carType, 0, Cars.Length - 1)].spriteResource;
        if (!sprites.TryGetValue(path, out Sprite sprite) || sprite == null)
        {
            sprite = Resources.Load<Sprite>(path);
            if (sprite != null) sprite.texture.filterMode = FilterMode.Point;
            sprites[path] = sprite;
        }
        return sprite;
    }
}

/// <summary>
/// Reads a lobby player's input straight from their own device (Input System), so every gamepad drives
/// its own car. Keyboard players use WASD (left) or the arrow keys (right).
///
///   Drive:     left stick / d-pad steer, RT or A = gas, LT or X = brake / reverse   |   WASD / arrows
///   Menus:     d-pad / stick, A = join / ready, B = back, START                        |   WASD + E / SPACE, Q
///                                                                                     |   arrows + ENTER, BACKSPACE
/// </summary>
public static class PlayerControls
{
    const float StickDeadZone = 0.2f;
    const float StickPress = 0.6f;
    const float KeySmoothing = 3f; // like the Input Manager axes: 1/3 s from 0 to full

    // ---------------------------------------------------------------- driving

    /// <summary>x = steering (-1 left .. 1 right), y = throttle (-1 brake/reverse .. 1 gas).</summary>
    public static Vector2 Drive(LobbyPlayer p)
    {
        if (p == null || !p.Connected) return Vector2.zero;

        // Keys ease in and out like the old Input Manager axes; analog input is used as is.
        if (p.smoothedFrame != Time.frameCount)
        {
            p.smoothedFrame = Time.frameCount;
            Vector2 keys = DriveKeys(p.keys);
            float step = KeySmoothing * Time.deltaTime;
            p.smoothedKeys = new Vector2(Mathf.MoveTowards(p.smoothedKeys.x, keys.x, step), Mathf.MoveTowards(p.smoothedKeys.y, keys.y, step));
        }

        Vector2 drive = p.smoothedKeys;
        foreach (Gamepad pad in PadsOf(p))
        {
            Vector2 stick = pad.leftStick.ReadValue();
            float steer = Mathf.Abs(stick.x) > StickDeadZone ? stick.x : 0f;
            steer += pad.dpad.x.ReadValue();
            float gas = Mathf.Max(pad.rightTrigger.ReadValue(), pad.buttonSouth.isPressed ? 1f : 0f);
            float brake = Mathf.Max(pad.leftTrigger.ReadValue(), pad.buttonWest.isPressed ? 1f : 0f);
            drive += new Vector2(steer, gas - brake);
        }
        return new Vector2(Mathf.Clamp(drive.x, -1f, 1f), Mathf.Clamp(drive.y, -1f, 1f));
    }

    static Vector2 DriveKeys(KeyboardSide side)
    {
        Keyboard kb = Keyboard.current;
        if (kb == null || side == KeyboardSide.None) return Vector2.zero;
        bool left = side == KeyboardSide.Left || side == KeyboardSide.Both;
        bool right = side == KeyboardSide.Right || side == KeyboardSide.Both;

        float x = 0f, y = 0f;
        if ((left && kb[Key.D].isPressed) || (right && kb[Key.RightArrow].isPressed)) x += 1f;
        if ((left && kb[Key.A].isPressed) || (right && kb[Key.LeftArrow].isPressed)) x -= 1f;
        if ((left && kb[Key.W].isPressed) || (right && kb[Key.UpArrow].isPressed)) y += 1f;
        if ((left && kb[Key.S].isPressed) || (right && kb[Key.DownArrow].isPressed)) y -= 1f;
        return new Vector2(x, y);
    }

    // ---------------------------------------------------------------- menus

    /// <summary>A direction pressed this frame (d-pad, stick flick, WASD or arrows), else zero.</summary>
    public static Vector2Int Navigate(LobbyPlayer p)
    {
        if (p == null || !p.Connected || p.joinFrame == Time.frameCount) return Vector2Int.zero;

        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            bool left = p.keys == KeyboardSide.Left || p.keys == KeyboardSide.Both;
            bool right = p.keys == KeyboardSide.Right || p.keys == KeyboardSide.Both;
            if ((left && kb[Key.W].wasPressedThisFrame) || (right && kb[Key.UpArrow].wasPressedThisFrame)) return Vector2Int.up;
            if ((left && kb[Key.S].wasPressedThisFrame) || (right && kb[Key.DownArrow].wasPressedThisFrame)) return Vector2Int.down;
            if ((left && kb[Key.A].wasPressedThisFrame) || (right && kb[Key.LeftArrow].wasPressedThisFrame)) return Vector2Int.left;
            if ((left && kb[Key.D].wasPressedThisFrame) || (right && kb[Key.RightArrow].wasPressedThisFrame)) return Vector2Int.right;
        }

        Vector2Int result = Vector2Int.zero;
        bool anyPad = false;
        Vector2Int stickNow = Vector2Int.zero;
        foreach (Gamepad pad in PadsOf(p))
        {
            anyPad = true;
            if (pad.dpad.up.wasPressedThisFrame) result = Vector2Int.up;
            else if (pad.dpad.down.wasPressedThisFrame) result = Vector2Int.down;
            else if (pad.dpad.left.wasPressedThisFrame) result = Vector2Int.left;
            else if (pad.dpad.right.wasPressedThisFrame) result = Vector2Int.right;

            Vector2 stick = pad.leftStick.ReadValue();
            if (stick.magnitude > StickPress)
                stickNow = Mathf.Abs(stick.x) > Mathf.Abs(stick.y)
                    ? new Vector2Int(stick.x > 0f ? 1 : -1, 0)
                    : new Vector2Int(0, stick.y > 0f ? 1 : -1);
        }

        if (anyPad)
        {
            // The stick counts once per flick, not every frame it is held.
            if (stickNow != Vector2Int.zero && stickNow != p.heldStick && result == Vector2Int.zero) result = stickNow;
            p.heldStick = stickNow;
        }
        return result;
    }

    /// <summary>Join / ready / accept: A, E or SPACE (WASD player), ENTER or RIGHT SHIFT (arrows player).</summary>
    public static bool Confirm(LobbyPlayer p)
    {
        if (p == null || !p.Connected || p.joinFrame == Time.frameCount) return false;
        foreach (Gamepad pad in PadsOf(p))
            if (pad.buttonSouth.wasPressedThisFrame) return true;
        return ConfirmKey(p.keys);
    }

    /// <summary>Back / un-ready / leave: B, Q (WASD player), BACKSPACE (arrows player).</summary>
    public static bool Back(LobbyPlayer p)
    {
        if (p == null || !p.Connected || p.joinFrame == Time.frameCount) return false;
        foreach (Gamepad pad in PadsOf(p))
            if (pad.buttonEast.wasPressedThisFrame) return true;
        return BackKey(p.keys);
    }

    /// <summary>Put the car back on the track: Y or SELECT, R (WASD player), RIGHT CTRL (arrows player).</summary>
    public static bool Respawn(LobbyPlayer p)
    {
        if (p == null || !p.Connected) return false;
        foreach (Gamepad pad in PadsOf(p))
            if (pad.buttonNorth.wasPressedThisFrame || pad.selectButton.wasPressedThisFrame) return true;
        Keyboard kb = Keyboard.current;
        if (kb == null) return false;
        bool left = p.keys == KeyboardSide.Left || p.keys == KeyboardSide.Both;
        bool right = p.keys == KeyboardSide.Right || p.keys == KeyboardSide.Both;
        return (left && kb[Key.R].wasPressedThisFrame) || (right && kb[Key.RightCtrl].wasPressedThisFrame);
    }

    /// <summary>Handbrake (held): RB, LEFT SHIFT (WASD player), RIGHT SHIFT (arrows player).</summary>
    public static bool Handbrake(LobbyPlayer p)
    {
        if (p == null || !p.Connected) return false;
        foreach (Gamepad pad in PadsOf(p))
            if (pad.rightShoulder.isPressed) return true;
        Keyboard kb = Keyboard.current;
        if (kb == null) return false;
        bool left = p.keys == KeyboardSide.Left || p.keys == KeyboardSide.Both;
        bool right = p.keys == KeyboardSide.Right || p.keys == KeyboardSide.Both;
        return (left && kb[Key.LeftShift].isPressed) || (right && kb[Key.RightShift].isPressed);
    }

    /// <summary>The gamepad START button (pause / menu).</summary>
    public static bool Start(LobbyPlayer p)
    {
        if (p == null || !p.Connected) return false;
        foreach (Gamepad pad in PadsOf(p))
            if (pad.startButton.wasPressedThisFrame) return true;
        return false;
    }

    public static bool ConfirmKey(KeyboardSide side)
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return false;
        bool left = side == KeyboardSide.Left || side == KeyboardSide.Both;
        bool right = side == KeyboardSide.Right || side == KeyboardSide.Both;
        return (left && (kb[Key.E].wasPressedThisFrame || kb[Key.Space].wasPressedThisFrame))
            || (right && (kb[Key.Enter].wasPressedThisFrame || kb[Key.NumpadEnter].wasPressedThisFrame || kb[Key.RightShift].wasPressedThisFrame));
    }

    static bool BackKey(KeyboardSide side)
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return false;
        bool left = side == KeyboardSide.Left || side == KeyboardSide.Both;
        bool right = side == KeyboardSide.Right || side == KeyboardSide.Both;
        return (left && kb[Key.Q].wasPressedThisFrame) || (right && kb[Key.Backspace].wasPressedThisFrame);
    }

    /// <summary>The player's own gamepad; a default player (no device) listens to every gamepad.</summary>
    static IEnumerable<Gamepad> PadsOf(LobbyPlayer p)
    {
        if (p.Gamepad != null)
        {
            if (p.Gamepad.added) yield return p.Gamepad;
        }
        else if (p.device == null)
        {
            foreach (Gamepad pad in Gamepad.all) yield return pad;
        }
    }
}
