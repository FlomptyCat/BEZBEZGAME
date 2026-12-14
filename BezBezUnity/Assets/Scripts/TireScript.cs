using UnityEngine;
public class TireScript : MonoBehaviour
{
    public GameObject trackPiecePrefab;

    // Customize segment count per wall
    public int segmentsTop = 50;
    public int segmentsBottom = 50;
    public int segmentsLeft = 30;
    public int segmentsRight = 30;

    private Camera cam;

    void Start()
    {
        cam = Camera.main;

        Vector2 bottomLeft = cam.ScreenToWorldPoint(new Vector3(0, 0, 0));
        Vector2 bottomRight = cam.ScreenToWorldPoint(new Vector3(Screen.width, 0, 0));
        Vector2 topRight = cam.ScreenToWorldPoint(new Vector3(Screen.width, Screen.height, 0));
        Vector2 topLeft = cam.ScreenToWorldPoint(new Vector3(0, Screen.height, 0));

        GenerateSide(bottomLeft, bottomRight, segmentsBottom); // Bottom
        GenerateSide(bottomRight, topRight, segmentsRight);    // Right
        GenerateSide(topRight, topLeft, segmentsTop);          // Top
        GenerateSide(topLeft, bottomLeft, segmentsLeft);       // Left
    }

    void GenerateSide(Vector2 start, Vector2 end, int segmentCount)
    {
        Vector2 previousPoint = start;

        for (int i = 1; i <= segmentCount; i++)
        {
            float t = i / (float)segmentCount;
            Vector2 currentPoint = Vector2.Lerp(start, end, t);

            GameObject piece = Instantiate(trackPiecePrefab, currentPoint, Quaternion.identity);

            Vector2 direction = currentPoint - previousPoint;
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            piece.transform.rotation = Quaternion.Euler(0, 0, angle);

            previousPoint = currentPoint;
        }
    }
}
