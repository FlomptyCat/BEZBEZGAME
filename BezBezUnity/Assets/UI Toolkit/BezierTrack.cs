using UnityEngine;
using System;
using System.Collections.Generic;
public class BezierTrack : MonoBehaviour
{
    public GameObject trackPiecePrefab;
    public int segments = 300;
    public float pieceSpacing = 0.5f;
    private Vector2 point0 = new Vector2(0, 0); //start
    private Vector2 point1 = new Vector2(10, 11);
    private Vector2 point2 = new Vector2(10, -11);
    private Vector2 point3 = new Vector2(0, 0); //end

    // private List<Vector2> _trackPoints;
    // private const int TrackSegments = 100;
    
    [Range(0f, 1f)]
    private TrailRenderer trail;

    public float speed = 0.2f;
    private float progress = 0f;
    
    void Start()
    {
        // _trackPoints = new List<Vector2>();
        GenerateTrack();
        trail = GetComponent<TrailRenderer>();
        trail.startWidth = 2f;           
        trail.endWidth = 2f; 
        
    }

    void GenerateTrack()
    {
        Vector2 previousPoint = point0;

        for (int i = 1; i <= segments; i++)
        {
            float t = i / (float)segments;
            Vector2 currentPoint = GetCubicBezierPoint(t, point0, point1, point2, point3);

            // Create a track piece
            GameObject piece = Instantiate(trackPiecePrefab, currentPoint, Quaternion.identity);

            // Rotate to align with the path direction
            Vector2 direction = currentPoint - previousPoint;
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            piece.transform.rotation = Quaternion.Euler(0, 0, angle);

            previousPoint = currentPoint;
        }
    }

    // Update is called once per frame
    void Update()
    {
        progress += Time.deltaTime * speed;
        if (progress > 1f) progress = 1f;

        transform.position = GetCubicBezierPoint(progress, point0, point1, point2, point3);
    }

    Vector2 GetCubicBezierPoint(float t, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
    {
        return Mathf.Pow(1 - t, 3) * p0 +
               3 * Mathf.Pow(1 - t, 2) * t * p1 +
               3 * (1 - t) * Mathf.Pow(t, 2) * p2 +
               Mathf.Pow(t, 3) * p3;
    }
    
}
