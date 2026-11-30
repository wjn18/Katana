using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace OCDesign.Samurai
{
    [DisallowMultipleComponent, DefaultExecutionOrder(350)]
    public sealed class EliteMoonLatchField : MonoBehaviour
    {
        [SerializeField] Transform strikeFace;
        [SerializeField] SamuraiCombatant actor;
        [SerializeField] EliteHammerGroundDust ground;
        [SerializeField] SamuraiActionDefinition sweep, heavy, skyfall;
        [SerializeField] Material strokes;
        [SerializeField] AudioClip shortCircuit;
        [SerializeField, Min(.24f)] float orbitRadius = .317f;
        [SerializeField] Vector2 sparkInterval = new Vector2(1.25f, 2.85f);
        [SerializeField, Range(0, 1)] float crackleVolume = .32f;

        const int FullCharge = 3, Sides = 8;
        const float TrailLife = .14f, StampLife = .48f, ArcLife = .17f;
        static readonly Color Blue = new Color(.075f, .32f, 1.48f);
        static readonly Color Violet = new Color(.69f, .18f, 1.60f);
        static readonly Color ArcCore = new Color(.54f, .65f, 1.78f);
        static readonly float[] ArcStarts = { 0f, 123f, 254f };
        static readonly float[] ArcLengths = { 88f, 64f, 53f };

        struct Spark
        {
            public Vector3 launch, origin, velocity;
            public float delay, life, width;
            public Color color;
            public bool emitted;
        }
        struct TrailPoint { public Vector3 world; public double time; }
        readonly Spark[] sparks = new Spark[8];
        readonly TrailPoint[] trail = new TrailPoint[32];
        readonly Vector3[] edge = new Vector3[Sides];
        readonly bool[] validEdge = new bool[Sides];
        readonly RaycastHit[] floorHits = new RaycastHit[12];
        readonly Vector3[] path = new Vector3[40];
        readonly List<Vector3> vertices = new List<Vector3>(640), tangents = new List<Vector3>(640);
        readonly List<Vector2> widths = new List<Vector2>(640);
        readonly List<Color> colors = new List<Color>(640);
        readonly List<int> indices = new List<int>(1920);
        System.Random random;
        Mesh mesh;
        MeshRenderer display;
        AudioSource audioSource;
        double nextBurst, burstTime, flashTime, stampTime;
        int sparkCount, trailCount, charge, fullSerial, releasedSerial, stampSerial;
        int trailSerial = -1;
        float sparkAngle, sparkX, noiseSeed, flashAngle;
        bool chargedStamp, dormant, frontSeam;
        Vector3 stampCenter;
        Matrix4x4 previousFacePose;
        double previousPoseTime;

        void OnEnable()
        {
            if (!strikeFace || !strokes || !actor || !ground) return;
            if (!mesh) CreateDisplay();
            actor.HealthDamageDealt += OnDamage;
            actor.CombatReset += Clear;
            ground.GroundContact += OnGround;
            Clear();
        }

        void CreateDisplay()
        {
            random = new System.Random(GetEntityId().GetHashCode());
            var go = new GameObject("Moon latch field") { layer = gameObject.layer, hideFlags = HideFlags.DontSave };
            go.transform.SetParent(strikeFace, false);
            mesh = new Mesh { name = "Moon latch strokes", hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            display = go.AddComponent<MeshRenderer>();
            display.sharedMaterial = strokes;
            display.shadowCastingMode = ShadowCastingMode.Off;
            display.receiveShadows = false;
            display.lightProbeUsage = LightProbeUsage.Off;
            display.reflectionProbeUsage = ReflectionProbeUsage.Off;
            display.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            if (shortCircuit)
            {
                audioSource = go.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioSource.clip = shortCircuit;
                audioSource.spatialBlend = 1f;
                audioSource.dopplerLevel = 0f;
                audioSource.minDistance = 2.2f;
                audioSource.maxDistance = 14f;
                audioSource.rolloffMode = AudioRolloffMode.Linear;
            }
        }

        void OnDisable()
        {
            if (actor) { actor.HealthDamageDealt -= OnDamage; actor.CombatReset -= Clear; }
            if (ground) ground.GroundContact -= OnGround;
            Clear();
        }

        void OnDestroy()
        {
            if (display) Destroy(display.gameObject);
            if (mesh) Destroy(mesh);
        }

        void Clear()
        {
            sparkCount = trailCount = charge = 0;
            fullSerial = releasedSerial = stampSerial = trailSerial = -1;
            stampTime = burstTime = flashTime = double.NegativeInfinity;
            chargedStamp = false;
            dormant = true;
            frontSeam = true;
            previousPoseTime = double.NegativeInfinity;
            if (display) display.enabled = false;
            if (audioSource) audioSource.Stop();
            if (random != null) nextBurst = Time.timeAsDouble + Range(.48f, 1.05f);
        }

        float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
        static Vector3 OnRing(float x, float radius, float degrees)
        {
            float angle = degrees * Mathf.Deg2Rad;
            return new Vector3(x, radius * Mathf.Cos(angle), radius * Mathf.Sin(angle));
        }

        void OnDamage(SamuraiDamageFeedback feedback)
        {
            if (!actor.IsAttacking || actor.IsDead || feedback.HealthDamage <= 0f) return;
            int serial = actor.Actions.AttackSerial;
            if (serial != releasedSerial && charge < FullCharge)
            {
                charge++;
                if (charge == FullCharge) fullSerial = serial;
            }
            Vector3 at = strikeFace.InverseTransformPoint(feedback.Hit.Point);
            flashAngle = Mathf.Atan2(at.z, at.y) * Mathf.Rad2Deg;
            flashTime = Time.timeAsDouble;
        }

        void OnGround(SamuraiActionDefinition move, RaycastHit hit)
        {
            if (!move || (move != heavy && move != skyfall) || !actor.IsAttacking || actor.IsDead) return;
            int serial = actor.Actions.AttackSerial;
            if (stampSerial == serial) return;
            stampSerial = serial;
            chargedStamp = charge == FullCharge && fullSerial != serial;
            if (chargedStamp) { charge = 0; releasedSerial = serial; }
            stampTime = Time.timeAsDouble;
            stampCenter = hit.point + hit.normal * .035f;
            Vector3 along = Vector3.ProjectOnPlane(actor.transform.forward, hit.normal).normalized;
            Vector3 side = Vector3.Cross(hit.normal, along);
            float radius = Mathf.Abs(strikeFace.lossyScale.x) * .59f;
            var physics = gameObject.scene.GetPhysicsScene();
            for (int i = 0; i < Sides; i++)
            {
                float angle = i * (Mathf.PI * 2f / Sides);
                Vector3 corner = hit.point + radius * (along * Mathf.Cos(angle) + side * Mathf.Sin(angle));
                int count = physics.Raycast(corner + hit.normal * .25f, -hit.normal, floorHits, .50f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                float closest = float.PositiveInfinity;
                validEdge[i] = false;
                for (int j = 0; j < count; j++)
                {
                    var h = floorHits[j];
                    if (h.distance >= closest || Vector3.Dot(hit.normal, h.normal) < .72f ||
                        h.collider.GetComponentInParent<SamuraiCombatant>()) continue;
                    closest = h.distance;
                    validEdge[i] = true;
                    edge[i] = h.point + h.normal * .035f;
                }
            }
        }

        void LateUpdate()
        {
            if (!display) return;
            if (!actor.isActiveAndEnabled || actor.IsDead)
            {
                if (!dormant) Clear();
                return;
            }
            dormant = false;
            double now = Time.timeAsDouble;
            if (now >= nextBurst) StartBurst(now);
            vertices.Clear(); widths.Clear(); colors.Clear(); tangents.Clear(); indices.Clear();
            var action = actor.IsAttacking ? actor.Actions.ActiveAction : null;
            float phase = actor.StateNormalizedTime;
            float windup = 0f;
            if (action && (action == sweep || action == heavy || action == skyfall))
            {
                Vector2 window = action.GetDamageWindow(0);
                windup = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(window.x * .34f, window.x, phase)) *
                    (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(window.y, window.y + .12f, phase)));
            }
            float x = Mathf.Lerp(-.177f, -.043f, windup);
            DrawOrbit(now, x, windup, action && action != sweep);
            DrawTrail(now, x, action, phase);
            DrawBurst((float)(now - burstTime), x);
            DrawStamp((float)(now - stampTime));
            previousFacePose = strikeFace.localToWorldMatrix;
            previousPoseTime = now;
            mesh.Clear();
            mesh.SetVertices(vertices); mesh.SetColors(colors);
            mesh.SetUVs(0, widths); mesh.SetUVs(1, tangents); mesh.SetTriangles(indices, 0, true);
            var bounds = mesh.bounds; bounds.Expand(.16f); mesh.bounds = bounds;
            display.enabled = true;
        }

        void DrawOrbit(double now, float x, float windup, bool slam)
        {
            float phase = (float)(now % 4.8) * 75f;
            float close = slam ? windup : 0f;
            Color tone = Color.Lerp(Blue, Violet, close);
            for (int i = 0; i < 3; i++)
            {
                float start = phase + Mathf.Lerp(ArcStarts[i], i * 120f, close);
                Arc(x, orbitRadius, start, Mathf.Lerp(ArcLengths[i], 119f, close), .024f + windup * .007f, tone);
                Arc(x - .020f, orbitRadius + .009f, start + 3f, 12f, .012f, tone);
            }
            for (int i = 0; i < 12; i++)
            {
                bool lit = i / 4 < charge;
                float a = phase + i * 30f;
                path[0] = OnRing(x, orbitRadius + .006f, a);
                path[1] = OnRing(x - (lit ? .050f : .026f), orbitRadius + .006f, a);
                Stroke(2, lit ? .021f : .012f, lit ? Violet : new Color(.08f,.17f,.56f,.72f));
            }
            float flash = 1f - Mathf.Clamp01((float)(now - flashTime) / .17f);
            if (flash > 0f) Arc(x, orbitRadius + .016f, flashAngle - 18f, 36f, .049f,
                new Color(.84f, .52f, 1.88f, flash));
        }

        void Arc(float x, float radius, float start, float length, float width, Color color)
        {
            int n = Mathf.CeilToInt(length / 7f) + 1;
            for (int i = 0; i < n; i++) path[i] = OnRing(x, radius, start + length * i / (n - 1));
            Stroke(n, width, color);
        }

        void DrawTrail(double now, float x, SamuraiActionDefinition action, float phase)
        {
            if (!action || action != sweep) { trailCount = 0; return; }
            int serial = actor.Actions.AttackSerial;
            if (serial != trailSerial) { trailCount = 0; trailSerial = serial; }
            while (trailCount > 0 && now - trail[0].time > TrailLife)
                System.Array.Copy(trail, 1, trail, 0, --trailCount);
            Vector2 window = action.GetDamageWindow(0);
            if (phase >= window.x - .07f && phase <= window.y + .045f)
            {
                Vector3 point = strikeFace.TransformPoint(OnRing(x, orbitRadius, 58f));
                if (trailCount > 0 && (trail[trailCount - 1].world - point).sqrMagnitude > 25f) trailCount = 0;
                if (trailCount == trail.Length) System.Array.Copy(trail, 1, trail, 0, --trailCount);
                if (trailCount == 0 || (point - trail[trailCount - 1].world).sqrMagnitude > .0001f)
                    trail[trailCount++] = new TrailPoint { world = point, time = now };
            }
            if (trailCount < 2) return;
            for (int i = 0; i < trailCount; i++) path[i] = strikeFace.InverseTransformPoint(trail[i].world);
            float fade = 1f - Mathf.Clamp01((float)(now - trail[trailCount - 1].time) / TrailLife);
            Stroke(trailCount, .088f, new Color(.29f, .42f, 1.72f, fade), .09f);
        }

        void StartBurst(double now)
        {
            float min = Mathf.Max(.45f, sparkInterval.x);
            nextBurst = now + Range(min, Mathf.Max(min, sparkInterval.y));
            burstTime = now;
            // The two bevels meet the armour at different radii. Alternate sides so either
            // shoulder view sees some of the faults directly and others beyond the silhouette.
            sparkAngle = (frontSeam ? 1f : -1f) * (random.Next(2) == 0 ? 33f : 48f);
            frontSeam = !frontSeam;
            sparkX = Range(-.205f, -.182f);
            noiseSeed = Range(0f, 6.28f);
            sparkCount = random.Next(4, 8);
            for (int i = 0; i < sparkCount; i++)
            {
                Vector3 velocity = OnRing(Range(-.78f,.85f), Range(.85f,2.15f), sparkAngle + Range(-56f,56f));
                sparks[i] = new Spark { launch = velocity,
                    delay = i < 3 ? i * .010f : .085f + (i - 3) * .009f,
                    life = Range(.19f,.37f), width = Range(.009f,.016f),
                    color = i == 0 ? ArcCore : new Color(Range(.38f,.78f), .24f, 1.72f) };
            }
            if (audioSource) { audioSource.pitch = Range(.90f, 1.15f); audioSource.volume = crackleVolume; audioSource.Play(); }
        }

        Vector3 Seam()
        {
            float surfaceRadius = Mathf.Abs(sparkAngle) < 40f ? .265f : .230f;
            return OnRing(sparkX, surfaceRadius, sparkAngle);
        }

        void DrawBurst(float age, float ringX)
        {
            if (age < 0f || age > .51f) return;
            if (age < ArcLife && (age < .055f || age > .086f))
            {
                Vector3 from = Seam(), to = OnRing(ringX, orbitRadius, sparkAngle + 12f);
                int pulse = Mathf.FloorToInt(age * 29f);
                for (int j = 0; j < 7; j++)
                {
                    float t = j / 6f;
                    path[j] = Vector3.Lerp(from, to, t);
                    float envelope = Mathf.Sin(t * Mathf.PI);
                    path[j].x += .041f * envelope * Mathf.Sin(j * 2.23f + pulse * 1.9f + noiseSeed);
                    path[j].z += .024f * envelope * Mathf.Cos(j * 2.76f + pulse + noiseSeed);
                }
                Stroke(7, .016f, ArcCore);
                Vector3 fork = path[3];
                path[0] = fork; path[1] = fork + new Vector3(.038f,.018f,.012f);
                path[2] = path[1] + new Vector3(.024f,-.009f,.010f);
                Stroke(3, .010f, Blue);
                if (age < .034f || (age >= .086f && age < .120f))
                {
                    path[0] = from - Vector3.right * .024f;
                    path[1] = from + Vector3.right * .031f;
                    Stroke(2, .021f, ArcCore);
                }
            }
            for (int i = 0; i < sparkCount; i++)
            {
                ref var spark = ref sparks[i];
                float t = age - spark.delay;
                if (t < 0f || t > spark.life) continue;
                if (!spark.emitted)
                {
                    // A later pop can occur mid-swing. Release it from the seam at its own birth time.
                    float dt = (float)(Time.timeAsDouble - previousPoseTime);
                    float u = dt > 0f && !float.IsInfinity(dt) ? Mathf.Clamp01(1f - t / dt) : 1f;
                    Vector3 seam = Seam();
                    spark.origin = Vector3.Lerp(previousFacePose.MultiplyPoint3x4(seam), strikeFace.TransformPoint(seam), u);
                    spark.velocity = Vector3.Lerp(previousFacePose.MultiplyVector(spark.launch), strikeFace.TransformVector(spark.launch), u) + Vector3.up * .32f;
                    spark.emitted = true;
                }
                if (t == 0f) continue;
                float tail = Mathf.Max(0f, t - .043f);
                Vector3 a = strikeFace.InverseTransformPoint(spark.origin + spark.velocity * tail + Vector3.down * (4.9f * tail * tail));
                Vector3 b = strikeFace.InverseTransformPoint(spark.origin + spark.velocity * t + Vector3.down * (4.9f * t * t));
                path[0] = a; path[1] = Vector3.Lerp(a,b,.34f); path[2] = Vector3.Lerp(a,b,.82f); path[3] = b;
                var color = spark.color; color.a = 1f - Mathf.SmoothStep(0, 1, t / spark.life);
                Stroke(4, spark.width, color, .05f, .18f);
            }
        }

        void DrawStamp(float age)
        {
            float life = chargedStamp ? .69f : StampLife;
            if (age < 0f || age >= life) return;
            float t = age / life;
            float radius = .45f + .48f * (1f - Mathf.Pow(1f - t, 4f));
            float gap = Mathf.Lerp(.015f, .26f, t * t);
            for (int i = 0; i < Sides; i++)
            {
                int j = (i + 1) % Sides;
                if (!validEdge[i] || !validEdge[j]) continue;
                Vector3 a = Vector3.Lerp(stampCenter, edge[i], radius), b = Vector3.Lerp(stampCenter, edge[j], radius);
                float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.28f + i % 3 * .09f, 1f, t));
                var color = Violet; color.a = fade;
                FloorLine(Vector3.Lerp(a,b,gap), Vector3.Lerp(b,a,gap), .040f, color);
                FloorLine(Vector3.Lerp(stampCenter,a,.76f), a, .018f, color);
                if (!chargedStamp || age < .16f) continue;
                float pulse = Mathf.Clamp01((age - .16f) / .30f);
                float shell = .83f + .17f * pulse;
                color = ArcCore; color.a = Mathf.Sin(pulse * Mathf.PI) * .95f;
                FloorLine(Vector3.Lerp(stampCenter,Vector3.Lerp(edge[i],edge[j],.10f),shell),
                    Vector3.Lerp(stampCenter,Vector3.Lerp(edge[j],edge[i],.10f),shell), .036f, color);
            }
        }

        void FloorLine(Vector3 a, Vector3 b, float width, Color color)
        {
            path[0] = strikeFace.InverseTransformPoint(a); path[1] = strikeFace.InverseTransformPoint(b);
            Stroke(2, width, color);
        }

        // Expand in the shader for the camera actually drawing the stroke. The same mesh serves both views.
        void Stroke(int count, float width, Color color, float tailWidth = 1f, float tipWidth = 1f)
        {
            int first = vertices.Count;
            for (int i = 0; i < count; i++)
            {
                Vector3 direction = path[Mathf.Min(i + 1, count - 1)] - path[Mathf.Max(i - 1, 0)];
                float shape = Mathf.Lerp(tailWidth, 1f, i * 1.5f / (count - 1));
                float half = width * .5f * shape * (i == count - 1 ? tipWidth : 1f);
                vertices.Add(path[i]); vertices.Add(path[i]);
                tangents.Add(direction); tangents.Add(direction);
                widths.Add(new Vector2(-half,-1)); widths.Add(new Vector2(half,1));
                colors.Add(color); colors.Add(color);
                if (i == 0) continue;
                int k = first + i * 2;
                indices.Add(k - 2); indices.Add(k); indices.Add(k - 1);
                indices.Add(k - 1); indices.Add(k); indices.Add(k + 1);
            }
        }
    }
}
