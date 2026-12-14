using UnityEngine;

public class RaceCar2DController : MonoBehaviour
{

    //BEHOLD, THE SPAGHETTI CODE FOR RACE CAR PHYSICS

    [Header("Car Properties")]
    public float mass = 1f;                  // Mass in kg
    public float engineForce = 10f;        // Force in Newtons
    public float airDrag = 1f;               // Drag coefficient (acts like velocity-dependent resistance)

    public float baseFrictionCoefficient = 5f; // Base value for ground friction calculations

    public float offRoadFrictionFactor = 0.8f;

    public float onRoadFrictionFactor = 1.0f;
    public float offRoadSpeed = 8f;           
    public float onRoadSpeed = 30f;            
    public float offRoadTurnSpeed = 70f;      
    public float onRoadTurnSpeed = 100f;       

    public float onMudSpeed = 5f;             
    public float onMudTurnSpeed = 40f;         

    public float onMudFrictionFactor = 2.0f;   

    public float minTurnSpeedThreshold = 0.5f; //threshold which turning is disabled

    // Where steering (x) and throttle (y) come from. Null = the Input Manager axes (arrows and WASD).
    // The track race sets this so each player's own gamepad or keys drive their car.
    public System.Func<Vector2> inputSource;
    // Held = handbrake. Null = no handbrake (e.g. the AI or the old main game).
    public System.Func<bool> handbrakeSource;

    [Header("Grip")]
    [Tooltip("How fast the tires kill sideways sliding, per second. Higher = grippier, goes where it points.")]
    public float sideGrip = 7f;
    [Tooltip("Sideways grip on grass and mud, as a share of sideGrip.")]
    [Range(0f, 1f)] public float offRoadGripFactor = 0.6f;
    [Tooltip("Sideways grip with the handbrake on: low, so the back steps out and the car drifts.")]
    public float handbrakeGrip = 0.6f;
    [Tooltip("Slowing from the handbrake, in units per second squared.")]
    public float handbrakeBraking = 3f;
    [Tooltip("Turning is this much quicker with the handbrake on, to swing the car round.")]
    public float handbrakeTurnBoost = 1.5f;

    public bool Handbrake { get; private set; }

    // Internal state variables
    private float inputVertical;
    private float inputHorizontal;
    private int roadTriggersAtOnce = 0;
    private int mudTriggersAtOnce = 0;

    // manual simulation
    public Vector2 velocity;           
                                       
    private Rigidbody2D rb;            

    // Current dynamic limits based on surface
    private float currentMaxSpeed;
    private float currentTurnSpeed;
    private float currentFriction; 

    //current speed magnitude
    public float CurrentSpeed { get; private set; }

    // Read by CarAudio for the engine, tire and surface sounds.
    public bool OnRoad => roadTriggersAtOnce > 0;
    public bool OnMud => mudTriggersAtOnce > 0;
    public float SteerInput => inputHorizontal;
    public float ThrottleInput => inputVertical;

    // used by PylonBounce 
    public Vector2 GetVelocity()
    {
        return velocity;
    }
    public float GetMass()
    {
        return mass;
    }

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.gravityScale = 0f;
        rb.mass = mass;
        UpdateSurfaceProperties();
    }

    void Update()
    {
        if (inputSource != null)
        {
            Vector2 drive = inputSource();
            inputVertical = drive.y;
            inputHorizontal = drive.x;
            return;
        }
        inputVertical = Input.GetAxis("Vertical");     // Acceleration/Braking input
        inputHorizontal = Input.GetAxis("Horizontal"); // Steering input
    }

    // Stop where it is when the car is frozen (countdown, finished), instead of keeping the old input.
    void OnDisable()
    {
        inputVertical = 0f;
        inputHorizontal = 0f;
    }


    void FixedUpdate()
    {
        float deltaTime = Time.fixedDeltaTime;
        Handbrake = handbrakeSource != null && handbrakeSource();

        // TIRE GRIP (track race only, where the car has a handbrake; the original main game is unchanged):
        // the tires stop the car sliding sideways, so it goes where it points.
        // The handbrake mostly lets go of that grip (drift) and slows the car.
        if (handbrakeSource != null)
        {
            Vector2 forward = transform.up;
            Vector2 side = transform.right;
            float along = Vector2.Dot(velocity, forward);
            float across = Vector2.Dot(velocity, side);
            float grip = Handbrake ? handbrakeGrip : sideGrip * (roadTriggersAtOnce > 0 && mudTriggersAtOnce == 0 ? 1f : offRoadGripFactor);
            across *= Mathf.Exp(-grip * deltaTime);
            if (Handbrake) along = Mathf.MoveTowards(along, 0f, handbrakeBraking * deltaTime);
            velocity = forward * along + side * across;
        }

        //APPLY ENGINE FORCE 
        if (Mathf.Abs(inputVertical) > 0.01f)
        {
            Vector2 forceDirection = transform.up; // Forward direction
            float eNM = engineForce / mass;
            Vector2 engineAccel = eNM * inputVertical * forceDirection;
            velocity += engineAccel * deltaTime;
        }

        //APPLY AIR DRAG
    Vector2 vXAD = -velocity * airDrag;
        Vector2 dragAccel = vXAD / mass;
        velocity += dragAccel * deltaTime;

        //APPLY GROUND FRICTION/RESISTANCE
        if (velocity.sqrMagnitude > 0.01f) // Only apply if moving
        {
            // Friction opposes velocity direction
            Vector2 frictionAccel = -velocity.normalized * baseFrictionCoefficient * currentFriction;

            if (frictionAccel.magnitude * deltaTime > velocity.magnitude)
            {
                velocity = Vector2.zero;
            }
            else
            {
                velocity += frictionAccel * deltaTime;
            }
        }

        // CLAMP VELOCITY TO CURRENT MAX SPEED
        if (velocity.magnitude > currentMaxSpeed)
        {
            velocity = velocity.normalized * currentMaxSpeed;
        }

        // UPDATE POSITION
        Vector3 newPosition = transform.position + (Vector3)(velocity * deltaTime);
        rb.MovePosition(newPosition);

        // UPDATE ROTATION
        if (Mathf.Abs(inputHorizontal) > 0.01f && CurrentSpeed > minTurnSpeedThreshold)
        {
            // Calculate the change in angle
            float turnAmount = -inputHorizontal * currentTurnSpeed * deltaTime * (Handbrake ? handbrakeTurnBoost : 1f);
            // Apply the rotation using Rigidbody's method
            rb.MoveRotation(rb.rotation + turnAmount);
        }

        CurrentSpeed = velocity.magnitude;
    }
    void OnCollisionEnter2D(Collision2D collision)
    {

        if (collision.collider.CompareTag("TireBarrier"))
        {
            Debug.Log("Tire collided");
            float restitution = 0.8f; // How much velocity is kept
            Vector2 normal = collision.contacts[0].normal;
            // Reflect velocity and apply restitution
            velocity = Vector2.Reflect(velocity, normal) * restitution;
        }

    }
    void OnTriggerEnter2D(Collider2D collider)
    {
        if (collider.CompareTag("Track"))
        {
            roadTriggersAtOnce++;
        }
        else if (collider.CompareTag("MudPit"))
        {
            mudTriggersAtOnce++;
        }
        UpdateSurfaceProperties();
    }

    void OnTriggerExit2D(Collider2D collider)
    {
        if (collider.CompareTag("Track"))
        {
            roadTriggersAtOnce--;
        }
        else if (collider.CompareTag("MudPit"))
        {
            mudTriggersAtOnce--;
        }
        // Ensure count dont go below zero 
        if (roadTriggersAtOnce < 0) 
        {
            roadTriggersAtOnce = 0;
        }
        if (mudTriggersAtOnce < 0)
        { 
            mudTriggersAtOnce = 0;
        }
        
        UpdateSurfaceProperties();
    }
    void UpdateSurfaceProperties()
    {
        //(Mud > Track > OffRoad)
        if (mudTriggersAtOnce > 0) // Mud
        {
            currentMaxSpeed = onMudSpeed;
            currentTurnSpeed = onMudTurnSpeed;
            currentFriction = onMudFrictionFactor;
        }
        else if (roadTriggersAtOnce > 0) // Track
        {
            currentMaxSpeed = onRoadSpeed;
            currentTurnSpeed = onRoadTurnSpeed;
            currentFriction = onRoadFrictionFactor;
        }
        else // Default OffRoad
        {
            currentMaxSpeed = offRoadSpeed;
            currentTurnSpeed = offRoadTurnSpeed;
            currentFriction = offRoadFrictionFactor;
        }
        
    }
}