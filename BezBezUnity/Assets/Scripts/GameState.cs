using UnityEngine;

public class GameState : MonoBehaviour
{
    public static GameState Instance { get; private set; }

    private int _score = 0;
    
    private float _vehicleHealth = 100f;
    RaceCar2DController _vehicle;
    PylonBounce pylonBounce;

    public int Score
    {
        get => _score;
        set => _score = value;
    }

    public int PylonsHit
    {
        get => pylonBounce.pylonsHit;
        set => pylonBounce.pylonsHit = value;
    }

    public float VehicleSpeed
    {
        get => _vehicle.CurrentSpeed;
        //set => _vehicle.CurrentSpeed = value;
    }

    public float VehicleHealth
    {
        get => _vehicleHealth;
        set => _vehicleHealth = Mathf.Clamp(value, 0, 100);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        
    }

    
    public void DamageVehicle(float amount) 
    {
        VehicleHealth -= amount;
    } 
    public void ResetGameStats()
    {
        _score = 0;
        pylonBounce.pylonsHit = 0;
        _vehicleHealth = 100f;
        
    }
}
