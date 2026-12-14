using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The player's saved tracks (track settings, seed included), kept in PlayerPrefs, newest first.
/// </summary>
public static class SavedTracks
{
    public const int MaxTracks = 50;
    const string PrefsKey = "BezBez.SavedTracks";

    [Serializable]
    class Store
    {
        public List<TrackSettings> tracks = new List<TrackSettings>();
    }

    public static List<TrackSettings> Load()
    {
        string json = PlayerPrefs.GetString(PrefsKey, "");
        if (string.IsNullOrEmpty(json)) return new List<TrackSettings>();
        try
        {
            var store = JsonUtility.FromJson<Store>(json);
            var tracks = store?.tracks ?? new List<TrackSettings>();
            tracks.RemoveAll(t => t == null);
            foreach (TrackSettings t in tracks) t.Clamp();
            return tracks;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Could not load saved tracks: {e.Message}");
            return new List<TrackSettings>();
        }
    }

    static void Save(List<TrackSettings> tracks)
    {
        if (tracks.Count > MaxTracks) tracks.RemoveRange(MaxTracks, tracks.Count - MaxTracks);
        PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(new Store { tracks = tracks }));
        PlayerPrefs.Save();
    }

    /// <summary>Saves a copy of the settings at the top of the list. An identical saved track moves to the top instead.</summary>
    /// <returns>False if it was already saved.</returns>
    public static bool Add(TrackSettings settings)
    {
        List<TrackSettings> tracks = Load();
        int existing = IndexOf(tracks, settings);
        if (existing >= 0) tracks.RemoveAt(existing);
        tracks.Insert(0, settings.Clone());
        Save(tracks);
        return existing < 0;
    }

    public static void RemoveAt(int index)
    {
        List<TrackSettings> tracks = Load();
        if (index < 0 || index >= tracks.Count) return;
        tracks.RemoveAt(index);
        Save(tracks);
    }

    public static bool Contains(TrackSettings settings) => IndexOf(Load(), settings) >= 0;

    static int IndexOf(List<TrackSettings> tracks, TrackSettings settings)
    {
        string json = JsonUtility.ToJson(settings);
        return tracks.FindIndex(t => JsonUtility.ToJson(t) == json);
    }
}
