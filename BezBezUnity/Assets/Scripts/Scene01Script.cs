using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

public class Scene01Script : MonoBehaviour
{
    private GameState gameState;

    private Label _scoreLabel;
    private Label _pylonsLabel;
    private Label _speedLabel;
    private Label _healthLabel;

    private void Awake()
    {
        GameObject[] objs = GameObject.FindGameObjectsWithTag("GameState");

        if (objs.Length > 1)
        {
            Destroy(this.gameObject);
        }
        DontDestroyOnLoad(this.gameObject);
    }

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;

        //_scoreLabel = root.Q<Label>("Score");
        _pylonsLabel = root.Q<Label>("Pylons");
        _speedLabel = root.Q<Label>("Speed");
        _healthLabel = root.Q<Label>("Health");

        UpdateAllLabels();
    }

    private void Update()
    {
        // You can call this every frame or trigger it after stat changes.
        UpdateAllLabels();
    }

    private void UpdateAllLabels()
    {
        //if (_scoreLabel != null)
        //_scoreLabel.text = $"Score: {gameState.Score}";


        //_pylonsLabel.text = "Pylons Hit:" + gameState.PylonsHit;

        //_speedLabel.text = "Speed:" + gameState.VehicleSpeed + "m/s";

        // if (_healthLabel != null)
        // {
        //     _healthLabel.text = $"Health: {gameState.VehicleHealth:0}%";
        // }
    }
}
