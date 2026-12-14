using System;
using UnityEngine;

/// <summary>Game settings from the OPTIONS page (besides the volumes, see GameAudio). Saved in PlayerPrefs.</summary>
public static class GameOptions
{
    const string SplitScreenKey = "BezBez.Options.SplitScreen";

    /// <summary>Raised when an option changes (e.g. from the pause menu during a race).</summary>
    public static event Action Changed;

    /// <summary>
    /// On: every player gets their own part of the screen, following their car. Off: all players share one
    /// full-screen view, fixed over the whole track.
    /// </summary>
    public static bool SplitScreen
    {
        get => PlayerPrefs.GetInt(SplitScreenKey, 1) == 1;
        set
        {
            if (value == SplitScreen) return;
            PlayerPrefs.SetInt(SplitScreenKey, value ? 1 : 0);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
