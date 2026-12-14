using UnityEngine;

public class PylonBounce : MonoBehaviour
{
    public float mass = 0.2f;             // Mass in kg (used in F = ma)
    public float restitution = 5f;
    public float speed = 30f;           // Max speed (m/s)
    public float airDrag = 0.1f;          // Drag coefficient (affects F_drag = -kv)
    public float Friction = 0.1f;       // Friction coefficient μ (simplified)
    public int pylonsHit;
    RaceCar2DController car;

    private Rigidbody2D rb;
    private Vector2 velocity;

    void Start()
    {

        rb = GetComponent<Rigidbody2D>();
        rb.mass = mass;
        //linear drag F_drag = -k * v
        rb.linearDamping = airDrag;
        rb.gravityScale = 0f;
    }

    // Update is called once per frame
    void FixedUpdate()
    {

        // Cap velocity
        if (rb.linearVelocity.magnitude > speed)
        {
            transform.position += (Vector3)(velocity * Time.fixedDeltaTime);
        }

        


        // F_drag = -k * v → a_drag = F_drag / m = -kv / m
        Vector2 dragForce = -rb.linearVelocity * airDrag;
        Vector2 dragAccel = dragForce / mass;
        rb.AddForce(dragAccel, ForceMode2D.Force);
    }


    // void OnCollisionEnter2D(Collision2D collision)
    // {
    //     if (collision.collider.CompareTag("Player"))
    //     {
    //         Debug.Log("Pylon collided");

    //         RaceCar2DController car = collision.collider.GetComponent<RaceCar2DController>();
    //         Vector2 carVelocity = car.GetVelocity(); // use your custom velocity method
    //         float carMass = car.mass;
    //         // Transfer momentum: p = mv → impulse = change in momentum
    //         Vector2 impulse = (carVelocity * carMass) / rb.mass;

    //         // Apply impulse to pylon as force
    //         rb.AddForce(impulse * restitution, ForceMode2D.Impulse);
    //     }
    // }
    void OnCollisionEnter2D(Collision2D collision)
    {
        if (collision.collider.CompareTag("Player"))
        {
            Debug.Log("Pylon collided");

            RaceCar2DController carController = collision.collider.GetComponent<RaceCar2DController>();
            Rigidbody2D carRb = collision.collider.GetComponent<Rigidbody2D>(); // Need cars Rigidbody

            Vector2 carVelocity = carController.GetVelocity(); // custom velocity method
            float carMass = carController.mass;               // Using mass variable from the controller

            ContactPoint2D contact = collision.GetContact(0); // Get info about the collision point
            Vector2 normal = contact.normal; // Normal vector pointing away from the pylon's surface towards the car
            Vector2 pylonVelocity = velocity; // pylon's velocity before impact
            float pylonMass = rb.mass;         // pylons mass from its Rigidbody

            Vector2 relativeVelocity = pylonVelocity - carVelocity;
            float velocityAlongNormal = Vector2.Dot(relativeVelocity, normal);

            if (velocityAlongNormal >= 0)
            {
                return; // Objects are separating or at rest relative to the normal
            }

            float e = Mathf.Clamp01(restitution);

            float j = -(1f + e) * velocityAlongNormal;
            j /= (1f / pylonMass) + (1f / carMass); // Divide by the sum of inverse masses

            Vector2 impulseVector = j * normal;

            rb.AddForce(impulseVector, ForceMode2D.Impulse);

            carRb.AddForce(-impulseVector, ForceMode2D.Impulse);

        }
    }
}
