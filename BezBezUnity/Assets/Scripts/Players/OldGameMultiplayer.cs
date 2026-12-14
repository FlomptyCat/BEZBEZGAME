using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Multiplayer and controller support for the original main game (SampleScene), without changing the scene:
/// when it loads, the scene's own car becomes player 1, driven by that player's gamepad or keys, and every
/// other player who joined in the join menu gets a copy of that same car (same settings) next to it, in the
/// color and car type they picked. Cars bump into each other (CarBumper). A single player keeps the car's look.
/// </summary>
public static class OldGameMultiplayer
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single); // the scene play started in
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != SceneNames.MainGame) return;

        RaceCar2DController original = null;
        foreach (RaceCar2DController c in Object.FindObjectsByType<RaceCar2DController>(FindObjectsSortMode.InstanceID))
        {
            if (c.gameObject.scene != scene) continue;
            original = c;
            break;
        }
        if (original == null) return;

        List<LobbyPlayer> players = RaceLobby.PlayersOrDefault();
        int count = Mathf.Min(players.Count, RaceLobby.MaxPlayers);
        Transform start = original.transform;

        for (int i = 0; i < count; i++)
        {
            LobbyPlayer player = players[i];
            RaceCar2DController car = original;
            if (i > 0)
            {
                // Side by side with player 1, alternating left and right.
                int row = (i + 1) / 2;
                float side = i % 2 == 1 ? 1f : -1f;
                Vector3 position = start.position + start.right * (0.6f * row * side) - start.up * (0.3f * row);
                car = Object.Instantiate(original.gameObject, position, start.rotation, start.parent).GetComponent<RaceCar2DController>();
                car.velocity = Vector2.zero;
            }
            car.name = count > 1 ? $"P{player.number} {original.name}" : original.name;
            car.inputSource = () => PlayerControls.Drive(player);
            if (car.GetComponent<CarBumper>() == null) car.gameObject.AddComponent<CarBumper>();

            if (count > 1) Paint(car.gameObject, player);
        }
    }

    /// <summary>The player's color and car type, so everyone can tell their car apart.</summary>
    static void Paint(GameObject car, LobbyPlayer player)
    {
        var sprite = car.GetComponentInChildren<SpriteRenderer>();
        if (sprite == null) return;
        Sprite white = CarStyles.GetSprite(player.carType);
        if (white != null) sprite.sprite = white;
        sprite.color = player.Color;
    }
}
