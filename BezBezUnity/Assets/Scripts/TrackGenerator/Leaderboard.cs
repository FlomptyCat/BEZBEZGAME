using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

/// <summary>
/// Top 5 best lap times with three-letter initials, saved per track seed and speed class (PlayerPrefs): each
/// seed has its own board for 50cc, 100cc, 150cc and 200cc, whatever the other sliders are set to.
/// </summary>
public static class Leaderboard
{
    public const int Size = 5;
    const string PrefsPrefix = "BezBez.Leaderboard.Seed.";

    [Serializable]
    public class Entry
    {
        public string initials;
        public float time;
    }

    [Serializable]
    class Board
    {
        public List<Entry> entries = new List<Entry>();
    }

    /// <summary>
    /// The board for a track: scores are kept per seed and speed class. 50cc keeps the plain seed key, so
    /// boards saved before speed classes existed still count as 50cc.
    /// </summary>
    public static string KeyFor(TrackSettings s) => KeyFor(s.seed, s.speedClass);

    public static string KeyFor(int seed, int speedClass = 0) =>
        speedClass <= 0
            ? seed.ToString(CultureInfo.InvariantCulture)
            : seed.ToString(CultureInfo.InvariantCulture) + "." + TrackSettings.SpeedClassNames[Mathf.Min(speedClass, TrackSettings.SpeedClassNames.Length - 1)];

    /// <summary>The best lap on this track's board (seed and speed class), or +infinity.</summary>
    public static float BestTime(TrackSettings s)
    {
        List<Entry> board = Load(KeyFor(s));
        return board.Count > 0 ? board[0].time : float.PositiveInfinity;
    }

    public static List<Entry> Load(string key)
    {
        string json = PlayerPrefs.GetString(PrefsPrefix + key, "");
        if (string.IsNullOrEmpty(json)) return new List<Entry>();
        try
        {
            var board = JsonUtility.FromJson<Board>(json);
            return board?.entries?.Where(e => e != null).OrderBy(e => e.time).Take(Size).ToList() ?? new List<Entry>();
        }
        catch (Exception)
        {
            return new List<Entry>();
        }
    }

    public static void Save(string key, List<Entry> entries)
    {
        var board = new Board { entries = entries.OrderBy(e => e.time).Take(Size).ToList() };
        PlayerPrefs.SetString(PrefsPrefix + key, JsonUtility.ToJson(board));
        PlayerPrefs.Save();
    }

    /// <summary>
    /// Which of these new times make the top 5 (beating at least one saved time, or filling an empty spot).
    /// Several players can qualify in the same race; they compete with each other for the spots too.
    /// </summary>
    public static List<int> Qualifiers(List<Entry> board, IList<float> newTimes)
    {
        var all = board.Select(e => (time: e.time, candidate: -1))
            .Concat(newTimes.Select((t, i) => (time: t, candidate: i)))
            .Where(x => x.time > 0f && !float.IsInfinity(x.time))
            .OrderBy(x => x.time)
            .Take(Size);
        return all.Where(x => x.candidate >= 0).Select(x => x.candidate).ToList();
    }

    /// <summary>"1  ABC  00:12.345" lines; empty spots show dashes.</summary>
    public static string Format(List<Entry> entries, string highlightColor = null, ICollection<Entry> highlight = null)
    {
        var lines = new List<string>();
        for (int i = 0; i < Size; i++)
        {
            if (i < entries.Count)
            {
                string line = $"{i + 1}  {entries[i].initials}  {FormatTime(entries[i].time)}";
                if (highlight != null && highlightColor != null && highlight.Contains(entries[i])) line = $"<color=#{highlightColor}>{line}</color>";
                lines.Add(line);
            }
            else lines.Add($"{i + 1}  ---  --:--.---");
        }
        return string.Join("\n", lines);
    }

    public static string FormatTime(float seconds)
    {
        int minutes = Mathf.FloorToInt(seconds / 60f);
        return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00.000}", minutes, seconds - minutes * 60f);
    }
}
