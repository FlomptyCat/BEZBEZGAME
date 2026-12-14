using UnityEngine;
using System;
using System.Collections.Generic;
public class PylonScript1 : MonoBehaviour
{
    public GameObject trackPiecePrefab;
    
    public float pieceSpacing = 0.5f;
    private Vector2 point0 = new Vector2(0, 1.8f); //start
    private Vector2 point1 = new Vector2(-11.6f, 11.9f);
    private Vector2 point2 = new Vector2(-11.6f, -11.9f);
    private Vector2 point3 = new Vector2(0, -1.8f); //end

    // private List<Vector2> _trackPoints;
    // private const int TrackSegments = 100;


    private float progress = 0f;

    void Start()
    {
        // _trackPoints = new List<Vector2>();
        GeneratePylons();
    }

    void GeneratePylons()
    {
        // Sample curve finely to build a distance map
        int sampleResolution = 100;
        List<Vector2> sampledPoints = new List<Vector2>();
        List<float> accumulatedDistances = new List<float>();

        float totalDistance = 0f;
        Vector2 lastPoint = point0;
        sampledPoints.Add(lastPoint);
        accumulatedDistances.Add(0f);

        for (int i = 1; i <= sampleResolution; i++)
        {
            float t = i / (float)sampleResolution;
            Vector2 currentPoint = GetCubicBezierPoint3(t, point0, point1, point2, point3);
            float segmentDistance = Vector2.Distance(currentPoint, lastPoint);
            totalDistance += segmentDistance;

            sampledPoints.Add(currentPoint);
            accumulatedDistances.Add(totalDistance);
            lastPoint = currentPoint;
        }

        // Now place pylons at evenly spaced distances
        float spacing = pieceSpacing;
        int placed = 0;

        for (float d = 0; d <= totalDistance; d += spacing)
        {
            // Find where in the distance map this falls
            for (int i = 0; i < accumulatedDistances.Count - 1; i++)
            {
                if (accumulatedDistances[i] <= d && accumulatedDistances[i + 1] >= d)
                {
                    float segmentT = Mathf.InverseLerp(
                        accumulatedDistances[i],
                        accumulatedDistances[i + 1],
                        d
                    );

                    Vector2 a = sampledPoints[i];
                    Vector2 b = sampledPoints[i + 1];
                    Vector2 pos = Vector2.Lerp(a, b, segmentT);

                    Vector2 direction = b - a;
                    float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

                    GameObject piece = Instantiate(trackPiecePrefab, pos, Quaternion.Euler(0, 0, angle));
                    placed++;
                    break;
                }
            }
        }

    }
    // Update is called once per frame
    void Update()
    {
        progress += Time.deltaTime;
        if (progress > 1f) progress = 1f;

        transform.position = GetCubicBezierPoint3(progress, point0, point1, point2, point3);
    }

    Vector2 GetCubicBezierPoint3(float t, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
    {
        return Mathf.Pow(1 - t, 3) * p0 +
               3 * Mathf.Pow(1 - t, 2) * t * p1 +
               3 * (1 - t) * Mathf.Pow(t, 2) * p2 +
               Mathf.Pow(t, 3) * p3;
    }
}
