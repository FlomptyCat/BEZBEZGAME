// The old main menu background: AI cars racing on a zoomed-in slice of track. Commented out while the
// menu uses the box art; to bring it back, remove the "// " in front of every line below and see
// MainMenuController.BuildBackground.
//
// using System.Collections.Generic;
// using System.Linq;
// using UnityEngine;
//
// /// <summary>
// /// Main menu background: a slice of race track with AI cars racing along it, the camera zoomed in close on
// /// its hairpin. The road comes in at the bottom right, climbs toward the top right, hairpins and runs back
// /// out at the bottom right. The road is laid out relative to the screen, so it fits any window shape.
// ///
// /// The cars are real game cars: <see cref="RaceCar2DController"/> with the same physics values as the player
// /// cars, on a road trigger tagged "Track", driven by an AI that steers at a point ahead on the road and
// /// brakes for the hairpin. So they slide, run wide and leave tire tracks (<see cref="SkidMarks"/>) the way
// /// you do in the game. They come in clusters, and as the AI does not look out for other cars, a car that
// /// brakes later than the one in front can hit it: the cars bounce off each other and spin.
// ///
// /// Each car's engine and tire sound fades in as it nears the middle of the screen and out as it leaves,
// /// panned with its left / right position, with a little Doppler shift as it goes by.
// /// </summary>
// public class MenuRaceShow : MonoBehaviour
// {
//     [Header("Shot")]
//     [Tooltip("Camera half-height in world units (smaller = more zoomed in on the hairpin).")]
//     public float viewSize = 2.2f;
//     [Tooltip("Where the tip of the hairpin sits on screen (0..1).")]
//     public Vector2 hairpinOnScreen = new Vector2(0.62f, 0.72f);
//     public float roadWidth = 1.9f;
//     public float curbWidth = 0.28f;
//     public Color grassColor = new Color(0.25f, 0.47f, 0.23f);
//
//     [Header("Traffic")]
//     [Tooltip("Cars in a cluster (random in this range).")]
//     public Vector2Int clusterSize = new Vector2Int(2, 5);
//     [Tooltip("Seconds between the cars of a cluster.")]
//     public Vector2 carGap = new Vector2(0.12f, 0.35f);
//     [Tooltip("Seconds between clusters.")]
//     public Vector2 clusterGap = new Vector2(1.2f, 2.8f);
//     public int maxCars = 16;
//
//     [Header("Collisions")]
//     [Tooltip("Cars closer than this (center to center) touch.")]
//     public float carRadius = 0.23f;
//     [Tooltip("How bouncy a hit is (0 = cars stick, 1 = perfect bounce).")]
//     [Range(0f, 1f)] public float bounce = 0.45f;
//     [Tooltip("Degrees a hard hit spins a car.")]
//     public float spinOnHit = 28f;
//
//     [Header("Sound")]
//     [Range(0f, 1f)] public float engineVolume = 0.3f;
//     [Range(0f, 1f)] public float skidVolume = 0.16f;
//     [Tooltip("Distance from the middle of the screen (1 = the top / bottom edge) where a car can no longer be heard.")]
//     public float hearingRange = 1.35f;
//
//     // The road, laid out on a 3.4-high "layout screen" (0,0 = bottom left, 1,1 = top right) so the hairpin is
//     // wide enough for the game cars; the camera then zooms in on the hairpin.
//     static readonly Vector2[] Route =
//     {
//         new Vector2(0.48f, -0.40f),
//         new Vector2(0.52f, -0.05f),
//         new Vector2(0.57f, 0.30f),
//         new Vector2(0.62f, 0.60f),
//         new Vector2(0.70f, 0.82f),
//         new Vector2(0.81f, 0.90f),
//         new Vector2(0.92f, 0.82f),
//         new Vector2(0.98f, 0.60f),
//         new Vector2(1.01f, 0.30f),
//         new Vector2(1.04f, -0.05f),
//         new Vector2(1.08f, -0.45f),
//     };
//     const float LayoutSize = 3.4f;
//
//     const float SampleStep = 0.1f;
//     const float TurnRate = 100f * Mathf.Deg2Rad; // the game car's on-road turn speed
//     const float BrakePlanning = 11f;             // deceleration the AI counts on when braking (u/s^2)
//     const float TopSpeed = 7f;                   // terminal on-road speed of the game car
//     const int SortCurb = 0, SortRoad = 1, SortMarkings = 2, SortSkids = 3, SortCars = 5;
//     static readonly Vector2 ParkingSpot = new Vector2(500f, 500f);
//
//     class AiCar
//     {
//         public GameObject go;
//         public RaceCar2DController controller;
//         public Rigidbody2D body;
//         public SpriteRenderer sprite;
//         public SkidMarks skidMarks;
//         public EngineSound engine;
//         public AudioSource skidSound;
//         public bool active;
//         public int index;         // nearest road sample
//         public float lane;        // sideways offset of its line
//         public float aggression;  // > 1 = brakes later, runs wide
//         public float steer, throttle;
//         public float age, lastHit;
//         public float lastCenterDistance = -1f, doppler = 1f;
//     }
//
//     Camera cam;
//     Material material;
//     readonly List<Vector2> path = new List<Vector2>();
//     readonly List<Vector2> tangents = new List<Vector2>();
//     float[] curvature;
//     readonly List<AiCar> cars = new List<AiCar>();
//     float nextSpawn;
//     int clusterLeft;
//
//     /// <summary>Builds the road, points <paramref name="viewCamera"/> at its hairpin and starts the traffic.</summary>
//     public void Begin(Camera viewCamera, Material lineMaterial, Color asphaltColor, Color curbColor)
//     {
//         cam = viewCamera;
//         material = lineMaterial != null ? lineMaterial : new Material(Shader.Find("Sprites/Default"));
//
//         BuildPath();
//         BuildRoad(asphaltColor, curbColor);
//         FrameHairpin();
//
//         for (int i = 0; i < maxCars; i++) cars.Add(CreateCar(i));
//
//         // A cluster already coming round the hairpin when the menu appears.
//         int apex = HairpinIndex();
//         foreach (int back in new[] { 0, 9, 17, 26 })
//             Spawn(Mathf.Max(0, apex - 25 - back));
//         nextSpawn = Time.time + Random.Range(clusterGap.x, clusterGap.y) * 0.5f;
//         Debug.Log($"Menu race show: {path.Count * SampleStep:0.0} units of road, {cars.Count(c => c.active)} cars on it, " +
//                   $"clusters of {clusterSize.x}-{clusterSize.y} every {clusterGap.x:0.0}-{clusterGap.y:0.0} s.");
//     }
//
//     // ---------------------------------------------------------------- road
//
//     Vector2 LayoutToWorld(Vector2 v)
//     {
//         float aspect = Mathf.Max(0.5f, (float)Screen.width / Mathf.Max(1, Screen.height));
//         return new Vector2((v.x - 0.5f) * 2f * LayoutSize * aspect, (v.y - 0.5f) * 2f * LayoutSize);
//     }
//
//     int HairpinIndex()
//     {
//         int best = 0;
//         for (int i = 1; i < curvature.Length; i++)
//             if (Mathf.Abs(curvature[i]) > Mathf.Abs(curvature[best])) best = i;
//         return best;
//     }
//
//     /// <summary>Zooms the camera in so the tip of the hairpin sits at <see cref="hairpinOnScreen"/>.</summary>
//     void FrameHairpin()
//     {
//         float aspect = Mathf.Max(0.5f, (float)Screen.width / Mathf.Max(1, Screen.height));
//         Vector2 tip = path[HairpinIndex()];
//         Vector2 center = tip - new Vector2((hairpinOnScreen.x - 0.5f) * 2f * viewSize * aspect, (hairpinOnScreen.y - 0.5f) * 2f * viewSize);
//
//         cam.orthographic = true;
//         cam.orthographicSize = viewSize;
//         cam.transform.SetPositionAndRotation(new Vector3(center.x, center.y, -10f), Quaternion.identity);
//         cam.backgroundColor = grassColor;
//         cam.clearFlags = CameraClearFlags.SolidColor;
//     }
//
//     /// <summary>A Catmull-Rom curve through the route, resampled every <see cref="SampleStep"/> units.</summary>
//     void BuildPath()
//     {
//         var points = new List<Vector2>();
//         foreach (Vector2 v in Route) points.Add(LayoutToWorld(v));
//
//         var dense = new List<Vector2>();
//         for (int i = 0; i < points.Count - 1; i++)
//         {
//             Vector2 p0 = points[Mathf.Max(0, i - 1)], p1 = points[i], p2 = points[i + 1], p3 = points[Mathf.Min(points.Count - 1, i + 2)];
//             for (int s = 0; s < 40; s++)
//             {
//                 float t = s / 40f;
//                 dense.Add(0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t + (-p0 + 3f * p1 - 3f * p2 + p3) * t * t * t));
//             }
//         }
//         dense.Add(points[points.Count - 1]);
//
//         path.Clear();
//         path.Add(dense[0]);
//         float carried = 0f; // distance walked since the last sample
//         for (int i = 1; i < dense.Count; i++)
//         {
//             Vector2 a = dense[i - 1], b = dense[i];
//             float length = Vector2.Distance(a, b);
//             float at = SampleStep - carried;
//             while (at <= length)
//             {
//                 path.Add(Vector2.Lerp(a, b, at / length));
//                 at += SampleStep;
//             }
//             carried = length - (at - SampleStep);
//         }
//
//         int n = path.Count;
//         tangents.Clear();
//         for (int i = 0; i < n; i++) tangents.Add((path[Mathf.Min(n - 1, i + 1)] - path[Mathf.Max(0, i - 1)]).normalized);
//
//         var raw = new float[n];
//         for (int i = 1; i < n - 1; i++) raw[i] = Vector2.SignedAngle(tangents[i - 1], tangents[i + 1]) * Mathf.Deg2Rad / (2f * SampleStep);
//         curvature = new float[n];
//         for (int i = 0; i < n; i++)
//         {
//             float sum = 0f;
//             int count = 0;
//             for (int j = Mathf.Max(0, i - 5); j <= Mathf.Min(n - 1, i + 5); j++, count++) sum += raw[j];
//             curvature[i] = sum / count;
//         }
//     }
//
//     Vector2 Normal(int i) => new Vector2(-tangents[i].y, tangents[i].x);
//
//     void BuildRoad(Color asphaltColor, Color curbColor)
//     {
//         var root = new GameObject("Menu Track Slice").transform;
//         root.SetParent(transform, false);
//
//         var points = new Vector3[path.Count];
//         for (int i = 0; i < path.Count; i++) points[i] = path[i];
//
//         var curbMaterial = new Material(material) { name = "Menu Curb", mainTexture = MakeTexture(curbColor, Color.white) };
//         var dashMaterial = new Material(material) { name = "Menu Dash", mainTexture = MakeTexture(Color.white, Color.clear) };
//         Line("Curbs", root, curbMaterial, roadWidth + curbWidth * 2f, Color.white, SortCurb, points, new Vector2(0.6f, 1f));
//         Line("Asphalt", root, material, roadWidth, asphaltColor, SortRoad, points, Vector2.one);
//         Line("Center Line", root, dashMaterial, 0.1f, new Color(1f, 1f, 1f, 0.75f), SortMarkings, points, new Vector2(1f / 0.7f, 1f));
//
//         // The road trigger, so the cars get the game's on-road grip and speed.
//         var road = new GameObject("Road Trigger") { tag = "Track" };
//         road.transform.SetParent(root, false);
//         var outline = new Vector2[path.Count * 2];
//         float half = roadWidth * 0.5f + curbWidth;
//         for (int i = 0; i < path.Count; i++)
//         {
//             outline[i] = path[i] + Normal(i) * half;
//             outline[path.Count * 2 - 1 - i] = path[i] - Normal(i) * half;
//         }
//         var polygon = road.AddComponent<PolygonCollider2D>();
//         polygon.isTrigger = true;
//         polygon.points = outline;
//     }
//
//     static Texture2D MakeTexture(Color a, Color b)
//     {
//         var texture = new Texture2D(2, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
//         texture.SetPixels(new[] { a, b });
//         texture.Apply();
//         return texture;
//     }
//
//     static void Line(string name, Transform parent, Material mat, float width, Color color, int order, Vector3[] points, Vector2 textureScale)
//     {
//         var go = new GameObject(name);
//         go.transform.SetParent(parent, false);
//         var line = go.AddComponent<LineRenderer>();
//         line.sharedMaterial = mat;
//         line.useWorldSpace = true;
//         line.alignment = LineAlignment.TransformZ;
//         line.startWidth = line.endWidth = width;
//         line.startColor = line.endColor = color;
//         line.numCornerVertices = 3;
//         line.textureMode = LineTextureMode.Tile;
//         line.textureScale = textureScale;
//         line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
//         line.receiveShadows = false;
//         line.sortingOrder = order;
//         line.positionCount = points.Length;
//         line.SetPositions(points);
//     }
//
//     // ---------------------------------------------------------------- cars
//
//     /// <summary>A game car (same physics values as the player car prefabs), parked off screen until needed.</summary>
//     AiCar CreateCar(int number)
//     {
//         var go = new GameObject($"AI Car {number + 1}");
//         go.SetActive(false); // set everything up before the car's Awake runs
//         go.transform.SetParent(transform, false);
//         go.transform.position = ParkingSpot;
//
//         var sprite = go.AddComponent<SpriteRenderer>();
//         sprite.sharedMaterial = material;
//         sprite.sortingOrder = SortCars;
//         sprite.enabled = false;
//
//         var body = go.AddComponent<Rigidbody2D>();
//         body.bodyType = RigidbodyType2D.Kinematic;
//         body.gravityScale = 0f;
//         var box = go.AddComponent<BoxCollider2D>();
//         box.size = new Vector2(0.3f, 0.5f);
//
//         var controller = go.AddComponent<RaceCar2DController>();
//         controller.engineForce = 12f;          // as on PlayerRaceCar / PlayerRaceCar2
//         controller.offRoadFrictionFactor = 1.5f;
//         controller.enabled = false;
//
//         var skidMarks = go.AddComponent<SkidMarks>(); // the same tire tracks as the player cars
//         skidMarks.sortingOrder = SortSkids;
//
//         var car = new AiCar { go = go, controller = controller, body = body, sprite = sprite, skidMarks = skidMarks };
//         controller.inputSource = () => new Vector2(car.steer, car.throttle);
//
//         go.SetActive(true);
//
//         // Sounds: silent until the car comes near the middle of the screen.
//         car.engine = go.AddComponent<EngineSound>();
//         car.engine.volume = engineVolume;
//         car.engine.Fade = 0f;
//         car.skidSound = go.AddComponent<AudioSource>();
//         car.skidSound.clip = GameAudio.Loop("skid_loop");
//         car.skidSound.loop = true;
//         car.skidSound.playOnAwake = false;
//         car.skidSound.spatialBlend = 0f;
//         car.skidSound.volume = 0f;
//         if (car.skidSound.clip != null)
//         {
//             car.skidSound.Play();
//             car.skidSound.time = Random.value * car.skidSound.clip.length;
//         }
//         return car;
//     }
//
//     /// <summary>Puts a free car on the road at sample <paramref name="index"/>, already up to speed.</summary>
//     bool Spawn(int index)
//     {
//         AiCar car = cars.Find(c => !c.active);
//         if (car == null) return false;
//
//         car.active = true;
//         car.age = 0f;
//         car.lastHit = -10f;
//         car.index = index;
//         car.lane = Random.Range(-0.25f, 0.25f) * roadWidth;
//         car.aggression = Random.Range(0.9f, 1.3f);
//         car.lastCenterDistance = -1f;
//         car.doppler = 1f;
//         car.sprite.sprite = CarStyles.GetSprite(Random.Range(0, CarStyles.Cars.Length));
//         car.sprite.color = CarStyles.Colors[Random.Range(0, CarStyles.Colors.Length)].color;
//         car.sprite.enabled = true;
//
//         Vector2 position = path[index] + Normal(index) * car.lane;
//         float angle = Mathf.Atan2(tangents[index].y, tangents[index].x) * Mathf.Rad2Deg - 90f;
//         car.go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, 0f, angle));
//         car.body.position = position;
//         car.body.rotation = angle;
//         car.controller.velocity = tangents[index] * Mathf.Min(PlannedSpeed(car, index, 0f), Random.Range(5.5f, TopSpeed));
//         car.steer = 0f;
//         car.throttle = 1f;
//         car.controller.enabled = true;
//         return true;
//     }
//
//     void Park(AiCar car)
//     {
//         car.active = false;
//         car.controller.enabled = false;
//         car.controller.velocity = Vector2.zero;
//         car.sprite.enabled = false;
//         car.go.transform.position = ParkingSpot;
//         car.body.position = ParkingSpot;
//         car.engine.Fade = 0f;
//         car.skidSound.volume = 0f;
//         car.skidMarks.Break();
//     }
//
//     void Update()
//     {
//         if (curvature == null) return;
//         float dt = Time.deltaTime;
//
//         // Cars come in clusters: a few close together, then a pause.
//         if (Time.time >= nextSpawn)
//         {
//             if (clusterLeft <= 0) clusterLeft = Random.Range(clusterSize.x, clusterSize.y + 1);
//             if (Spawn(0)) clusterLeft--;
//             nextSpawn = Time.time + (clusterLeft > 0 ? Random.Range(carGap.x, carGap.y) : Random.Range(clusterGap.x, clusterGap.y));
//         }
//
//         foreach (AiCar car in cars)
//         {
//             if (!car.active) continue;
//             car.age += dt;
//             Think(car);
//         }
//         Collide();
//
//         foreach (AiCar car in cars)
//         {
//             if (!car.active) continue;
//             UpdateSound(car, dt);
//
//             bool offScreen = !OnScreen(car.go.transform.position, 0.15f);
//             bool done = car.index >= path.Count - 4;
//             bool lost = Vector2.Distance(car.go.transform.position, path[car.index]) > roadWidth * 2.5f;
//             if (offScreen && (done || lost || car.age > 25f)) Park(car);
//         }
//     }
//
//     bool OnScreen(Vector3 position, float margin)
//     {
//         Vector3 v = cam.WorldToViewportPoint(position);
//         return v.x > -margin && v.x < 1f + margin && v.y > -margin && v.y < 1f + margin;
//     }
//
//     /// <summary>
//     /// The AI: aim at a point ahead on its line (further ahead the faster it goes), and use gas or brake to
//     /// hold the speed the road ahead allows. It does not watch the other cars. The car's own physics does the
//     /// rest, slides included.
//     /// </summary>
//     void Think(AiCar car)
//     {
//         Vector2 position = car.go.transform.position;
//         car.index = ClosestIndex(position, car.index);
//         float speed = car.controller.CurrentSpeed;
//
//         int ahead = Mathf.Min(path.Count - 1, car.index + Mathf.RoundToInt((0.7f + speed * 0.16f) / SampleStep));
//         Vector2 target = path[ahead] + Normal(ahead) * car.lane;
//         Vector2 toTarget = target - position;
//         Vector3 up = car.go.transform.up;
//         float heading = Mathf.Atan2(up.y, up.x) * Mathf.Rad2Deg;
//         float desired = Mathf.Atan2(toTarget.y, toTarget.x) * Mathf.Rad2Deg;
//         float error = Mathf.DeltaAngle(heading, desired);
//         car.steer = Mathf.Clamp(-error / 20f, -1f, 1f); // positive input turns the car right
//
//         float wanted = PlannedSpeed(car, car.index, speed);
//         car.throttle = speed < 1f ? 1f
//             : speed < wanted - 0.2f ? 1f
//             : speed > wanted + 0.5f ? -1f
//             : 0.25f;
//
//         car.engine.Throttle = Mathf.Max(0f, car.throttle);
//         car.engine.Speed01 = speed / TopSpeed;
//     }
//
//     /// <summary>
//     /// Cars that touch push apart and trade speed along the line between them (a bump from behind shoves
//     /// the car in front), and a hard hit spins both a little.
//     /// </summary>
//     void Collide()
//     {
//         float minDistance = carRadius * 2f;
//         for (int a = 0; a < cars.Count; a++)
//         {
//             AiCar first = cars[a];
//             if (!first.active) continue;
//             for (int b = a + 1; b < cars.Count; b++)
//             {
//                 AiCar second = cars[b];
//                 if (!second.active) continue;
//                 Vector2 pa = first.body.position, pb = second.body.position;
//                 Vector2 delta = pb - pa;
//                 float distance = delta.magnitude;
//                 if (distance >= minDistance) continue;
//
//                 Vector2 normal = distance > 0.0001f ? delta / distance : Random.insideUnitCircle.normalized;
//                 float push = (minDistance - distance) * 0.5f;
//                 Move(first, -normal * push);
//                 Move(second, normal * push);
//
//                 float closing = Vector2.Dot(second.controller.velocity - first.controller.velocity, normal);
//                 if (closing >= 0f) continue; // already moving apart
//                 float impulse = -(1f + bounce) * closing * 0.5f;
//                 first.controller.velocity -= normal * impulse;
//                 second.controller.velocity += normal * impulse;
//
//                 float strength = Mathf.Clamp01(-closing / 4f);
//                 Spin(first, Random.Range(-1f, 1f) * spinOnHit * strength);
//                 Spin(second, Random.Range(-1f, 1f) * spinOnHit * strength);
//
//                 if (Time.time - Mathf.Max(first.lastHit, second.lastHit) > 0.25f && strength > 0.1f)
//                 {
//                     float fade = Mathf.Max(first.engine.Fade, second.engine.Fade);
//                     GameAudio.Play(Sfx.Bump, Mathf.Clamp01(0.3f + strength * 0.7f) * fade, Random.Range(0.85f, 1.1f));
//                 }
//                 first.lastHit = second.lastHit = Time.time;
//             }
//         }
//     }
//
//     static void Move(AiCar car, Vector2 offset)
//     {
//         car.body.position += offset;
//         car.go.transform.position = car.body.position;
//     }
//
//     static void Spin(AiCar car, float degrees)
//     {
//         car.body.rotation += degrees;
//         car.go.transform.rotation = Quaternion.Euler(0f, 0f, car.body.rotation);
//     }
//
//     /// <summary>The fastest this driver dares to go here: the tightest bend ahead it can still brake for.</summary>
//     float PlannedSpeed(AiCar car, int index, float speed)
//     {
//         float wanted = TopSpeed + 1f;
//         float lookDistance = speed * speed / (2f * BrakePlanning) + 1.5f;
//         int samples = Mathf.CeilToInt(lookDistance / SampleStep);
//         for (int j = 0; j <= samples && index + j < path.Count; j++)
//         {
//             float radius = 1f / Mathf.Max(Mathf.Abs(curvature[index + j]), 0.01f);
//             float cornerSpeed = radius * TurnRate * 0.85f * car.aggression;
//             wanted = Mathf.Min(wanted, Mathf.Sqrt(cornerSpeed * cornerSpeed + 2f * BrakePlanning * j * SampleStep));
//         }
//         return Mathf.Max(wanted, 2f);
//     }
//
//     int ClosestIndex(Vector2 position, int hint)
//     {
//         int best = hint;
//         float bestDistance = float.MaxValue;
//         for (int i = Mathf.Max(0, hint - 10); i < Mathf.Min(path.Count, hint + 50); i++)
//         {
//             float d = (path[i] - position).sqrMagnitude;
//             if (d < bestDistance)
//             {
//                 bestDistance = d;
//                 best = i;
//             }
//         }
//         return best;
//     }
//
//     // ---------------------------------------------------------------- sound
//
//     /// <summary>
//     /// Loudest in the middle of the screen, fading out toward the edges; panned with the car's left / right
//     /// position, pitched up while coming closer to the middle and down while going away.
//     /// </summary>
//     void UpdateSound(AiCar car, float dt)
//     {
//         Vector3 viewport = cam.WorldToViewportPoint(car.go.transform.position);
//         float dx = (viewport.x - 0.5f) * 2f, dy = (viewport.y - 0.5f) * 2f; // -1..1 at the screen edges
//         float distance = Mathf.Sqrt(dx * dx + dy * dy);
//         float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, hearingRange, distance));
//         fade *= fade;
//
//         float closing = car.lastCenterDistance < 0f || dt <= 0f ? 0f : (distance - car.lastCenterDistance) / dt;
//         car.lastCenterDistance = distance;
//         float dopplerTarget = 1f - Mathf.Clamp(closing * 0.05f, -0.12f, 0.12f);
//         car.doppler = Mathf.Lerp(car.doppler, dopplerTarget, 1f - Mathf.Exp(-dt * 6f));
//
//         float pan = Mathf.Clamp(dx * 0.85f, -1f, 1f);
//         car.engine.Fade = fade;
//         car.engine.Pan = pan;
//         car.engine.PitchScale = car.doppler;
//
//         float target = skidVolume * GameAudio.SfxVolume * fade * car.skidMarks.Slip;
//         car.skidSound.volume = Mathf.MoveTowards(car.skidSound.volume, target, dt * 2f);
//         car.skidSound.panStereo = pan;
//         car.skidSound.pitch = (0.9f + car.controller.CurrentSpeed / TopSpeed * 0.2f) * car.doppler;
//     }
// }
