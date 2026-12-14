using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Every sound effect in the game (files in Resources/BezBez/Sfx).</summary>
public enum Sfx
{
    UiMove, UiSelect, UiBack,
    Join, Leave, Ready, Unready,
    Countdown, Go, Checkpoint, Lap, FinalLap, Finish, Record, WrongWay,
    Bump, Pylon, Splash,
    Pause, Unpause, Letter,
}

public enum MusicTrack { None, Menu, Race }

/// <summary>
/// Music and sound effects for the whole game, on one object that survives scene loads, so the menu music
/// keeps playing from the main menu into the join menu and the track setup.
/// Volumes are saved in PlayerPrefs and changed on the OPTIONS page.
/// </summary>
public static class GameAudio
{
    const string MusicKey = "BezBez.Volume.Music";
    const string SfxKey = "BezBez.Volume.Sfx";
    const float MusicMix = 0.45f; // the music files are loud next to the chip sounds
    const int SfxVoices = 8;

    static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
    static GameObject host;
    static AudioSource music;
    static AudioSource[] voices;
    static int nextVoice;
    static MusicTrack currentTrack;
    static float musicVolume = -1f, sfxVolume = -1f;

    public static float MusicVolume
    {
        get
        {
            if (musicVolume < 0f) musicVolume = PlayerPrefs.GetFloat(MusicKey, 0.7f);
            return musicVolume;
        }
        set
        {
            musicVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(MusicKey, musicVolume);
            if (music != null) music.volume = musicVolume * MusicMix;
        }
    }

    public static float SfxVolume
    {
        get
        {
            if (sfxVolume < 0f) sfxVolume = PlayerPrefs.GetFloat(SfxKey, 0.8f);
            return sfxVolume;
        }
        set
        {
            sfxVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(SfxKey, sfxVolume);
        }
    }

    public static void SaveVolumes() => PlayerPrefs.Save();

    // ---------------------------------------------------------------- scene music

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        Time.timeScale = 1f;
        AudioListener.pause = false;

        if (scene.name == SceneNames.MainMenu || scene.name == SceneNames.PlayerJoin || scene.name == SceneNames.TrackGenerator)
            PlayMusic(MusicTrack.Menu);
        else if (scene.name == SceneNames.MainGame)
            PlayMusic(MusicTrack.Race);
    }

    /// <summary>Starts a track. If it is already playing it just keeps going (no restart between menus).</summary>
    public static void PlayMusic(MusicTrack track)
    {
        EnsureHost();
        if (track == currentTrack && (track == MusicTrack.None || music.isPlaying)) return;
        currentTrack = track;
        music.Stop();
        if (track == MusicTrack.None) return;

        music.clip = Load(track == MusicTrack.Menu ? "BezBez/Music/DizzyRacing" : "BezBez/Music/PixelSprinterLoop");
        music.volume = MusicVolume * MusicMix;
        if (music.clip != null) music.Play();
    }

    // ---------------------------------------------------------------- sound effects

    public static void Play(Sfx sfx, float volume = 1f, float pitch = 1f)
    {
        AudioClip clip = Clip(sfx);
        if (clip == null || SfxVolume <= 0f) return;
        EnsureHost();
        AudioSource voice = voices[nextVoice];
        nextVoice = (nextVoice + 1) % voices.Length;
        voice.pitch = pitch;
        voice.PlayOneShot(clip, volume * SfxVolume);
    }

    public static AudioClip Clip(Sfx sfx) => Load("BezBez/Sfx/" + FileName(sfx));

    /// <summary>A looping clip such as "engine_low" or "skid_loop" (for car sounds).</summary>
    public static AudioClip Loop(string name) => Load("BezBez/Sfx/" + name);

    static string FileName(Sfx sfx) => sfx switch
    {
        Sfx.UiMove => "ui_move",
        Sfx.UiSelect => "ui_select",
        Sfx.UiBack => "ui_back",
        Sfx.Join => "join",
        Sfx.Leave => "leave",
        Sfx.Ready => "ready",
        Sfx.Unready => "unready",
        Sfx.Countdown => "countdown",
        Sfx.Go => "go",
        Sfx.Checkpoint => "checkpoint",
        Sfx.Lap => "lap",
        Sfx.FinalLap => "final_lap",
        Sfx.Finish => "finish",
        Sfx.Record => "record",
        Sfx.WrongWay => "wrong_way",
        Sfx.Bump => "bump",
        Sfx.Pylon => "pylon",
        Sfx.Splash => "splash",
        Sfx.Pause => "pause",
        Sfx.Unpause => "unpause",
        Sfx.Letter => "letter",
        _ => "ui_move",
    };

    static AudioClip Load(string path)
    {
        if (!clips.TryGetValue(path, out AudioClip clip) || clip == null)
        {
            clip = Resources.Load<AudioClip>(path);
            clips[path] = clip;
        }
        return clip;
    }

    static void EnsureHost()
    {
        if (host != null) return;
        host = new GameObject("BezBez Audio");
        Object.DontDestroyOnLoad(host);

        music = host.AddComponent<AudioSource>();
        music.loop = true;
        music.playOnAwake = false;
        music.ignoreListenerPause = true; // keeps playing in the pause menu
        currentTrack = MusicTrack.None;

        voices = new AudioSource[SfxVoices];
        for (int i = 0; i < voices.Length; i++)
        {
            voices[i] = host.AddComponent<AudioSource>();
            voices[i].playOnAwake = false;
            voices[i].ignoreListenerPause = true; // menu sounds work while paused
        }
    }
}
