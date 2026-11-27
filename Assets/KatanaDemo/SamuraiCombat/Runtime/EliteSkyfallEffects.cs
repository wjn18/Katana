using UnityEngine;
using UnityEngine.SceneManagement;

namespace OCDesign.Samurai
{
    [DisallowMultipleComponent, DefaultExecutionOrder(320)]
    public sealed class EliteSkyfallEffects : MonoBehaviour
    {
        [SerializeField] SamuraiCombatant actor;
        [SerializeField] SamuraiActionDefinition attack;
        [SerializeField] EliteHammerGroundDust hammer;
        [SerializeField] MeshRenderer[] exhausts;
        [Tooltip("按动画秒数控制喷焰长度。")]
        [SerializeField] AnimationCurve thrust;
        [SerializeField] MeshRenderer shockwave, impactCrown;
        [SerializeField] ParticleSystem dust, rubble, sparks;
        [SerializeField, Min(.2f)] float radius = 4.8f;
        [SerializeField, Min(.1f)] float waveSeconds = .66f;

        const int Sectors = 40, Rings = 6;
        static readonly int AgeId = Shader.PropertyToID("_EffectAge");
        static readonly int PowerId = Shader.PropertyToID("_Power");
        readonly Vector3[] vertices = new Vector3[1 + Sectors * Rings];
        readonly Vector2[] uv = new Vector2[1 + Sectors * Rings];
        readonly bool[] onFloor = new bool[1 + Sectors * Rings];
        readonly int[] indices = new int[Sectors * (2 * Rings - 1) * 3];
        readonly RaycastHit[] floorHits = new RaycastHit[16];
        MaterialPropertyBlock properties;
        sealed class GroundWave
        {
            public MeshRenderer renderer;
            public Mesh mesh;
            public Vector3 position;
            public Quaternion rotation;
            public float power, seconds, elapsed;
        }
        readonly System.Collections.Generic.List<GroundWave> waves = new System.Collections.Generic.List<GroundWave>(3);

        void OnEnable()
        {
            if (hammer) hammer.GroundContact += OnGroundContact;
            if (actor)
            {
                actor.CombatReset += Clear;
                actor.StateChanged += OnStateChanged;
            }
            Clear();
        }

        void OnDisable()
        {
            if (hammer) hammer.GroundContact -= OnGroundContact;
            if (actor)
            {
                actor.CombatReset -= Clear;
                actor.StateChanged -= OnStateChanged;
            }
            Clear();
        }

        void OnDestroy()
        {
            foreach (var wave in waves)
            {
                if (wave.mesh) Destroy(wave.mesh);
                if (wave.renderer && wave.renderer != shockwave) Destroy(wave.renderer.gameObject);
            }
        }

        void OnStateChanged(string state)
        {
            if (!attack || state != attack.stateName) HideExhausts();
        }

        void HideExhausts()
        {
            if (exhausts == null) return;
            foreach (var jet in exhausts) if (jet) jet.enabled = false;
        }

        void Clear()
        {
            HideExhausts();
            if (shockwave) shockwave.enabled = false;
            foreach (var wave in waves) if (wave.renderer) wave.renderer.enabled = false;
            if (impactCrown) impactCrown.enabled = false;
            if (dust) dust.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (rubble) rubble.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (sparks) sparks.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        void LateUpdate()
        {
            if (!actor || !actor.isActiveAndEnabled) { Clear(); return; }
            if (actor.IsAttacking && actor.Actions.ActiveAction == attack && attack && thrust != null)
            {
                float time = actor.StateNormalizedTime * attack.Duration;
                float power = thrust.Evaluate(time);
                if (exhausts != null)
                    for (int i = 0; i < exhausts.Length; i++)
                    {
                        var jet = exhausts[i];
                        if (!jet) continue;
                        float down = Vector3.Dot(jet.transform.forward, Vector3.down);
                        float nozzlePower = power * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.2f, .6f, down));
                        jet.enabled = nozzlePower > .015f;
                        if (jet.enabled) SetEffect(jet, actor.Actions.Clock + i * .073f, nozzlePower);
                    }
            }
            else HideExhausts();

            AdvanceWaves(Time.deltaTime);
        }

        void AdvanceWaves(float dt)
        {
            foreach (var wave in waves)
            {
                if (!wave.renderer.enabled) continue;
                wave.renderer.transform.SetPositionAndRotation(wave.position, wave.rotation);
                wave.elapsed += dt;
                float age = Mathf.Clamp01(wave.elapsed / wave.seconds);
                SetEffect(wave.renderer, age, wave.power);
                wave.renderer.enabled = age < 1f;
                if (wave.renderer == shockwave && impactCrown && impactCrown.enabled)
                {
                    SetEffect(impactCrown, age, 1f);
                    impactCrown.enabled = age < .68f;
                }
            }
        }

        void SetEffect(Renderer target, float age, float power)
        {
            properties ??= new MaterialPropertyBlock();
            properties.SetFloat(AgeId, age);
            properties.SetFloat(PowerId, power);
            target.SetPropertyBlock(properties);
        }

        internal float PowerForImpact(SamuraiActionDefinition move, int window)
        {
            if (move == attack) return 1f;
            float signatureStrength = attack ? attack.ImpactStrengthAt(0) : 85f;
            return Mathf.Clamp(.72f * move.ImpactStrengthAt(window) / Mathf.Max(1f, signatureStrength), .18f, .60f);
        }

        void OnGroundContact(SamuraiActionDefinition move, RaycastHit hit)
        {
            if (!isActiveAndEnabled || !move) return;
            bool signature = move == attack;
            float power = hammer.ContactPower;
            var forward = Vector3.ProjectOnPlane(transform.forward, hit.normal);
            Quaternion orientation = Quaternion.LookRotation(forward, hit.normal);
            if (shockwave)
            {
                var wave = GetWave(signature);
                wave.position = hit.point;
                wave.rotation = orientation;
                wave.power = power;
                wave.elapsed = 0f;
                wave.seconds = waveSeconds * Mathf.Lerp(.33f, 1f, power);
                wave.renderer.transform.SetPositionAndRotation(wave.position, orientation);
                FitWaveToGround(hit, wave);
                SetEffect(wave.renderer, 0f, power);
                wave.renderer.enabled = true;
                if (signature && impactCrown)
                {
                    SetEffect(impactCrown, 0f, 1f);
                    impactCrown.enabled = true;
                }
            }
            var random = new System.Random(unchecked(179 + actor.Actions.AttackSerial * 37
                + (signature ? 0 : Mathf.RoundToInt(actor.StateNormalizedTime * 1000f))));
            float density = power * Mathf.Lerp(.30f, 1f, power);
            Emit(dust, Mathf.RoundToInt(28 * density), hit, orientation, random, power);
            Emit(rubble, Mathf.RoundToInt(34 * density), hit, orientation, random, power);
            Emit(sparks, Mathf.RoundToInt(46 * density), hit, orientation, random, power);
            if (power < .5f) return;
            foreach (var feedback in FindObjectsByType<SamuraiCombatCameraFeedback>())
                if (feedback.gameObject.scene == gameObject.scene)
                    feedback.PlayGroundImpact(hit.point, 15f * power, power * power);
        }

        internal bool CanLandAt(SamuraiActionDefinition move, Vector3 point)
        {
            if (move == attack && Mathf.Abs(point.y - transform.position.y) > 1.25f) return false;
            return ClearPath(transform.position + Vector3.up * .65f, point + Vector3.up * .12f);
        }

        bool ClearPath(Vector3 origin, Vector3 end)
        {
            Vector3 delta = end - origin;
            float distance = delta.magnitude;
            if (distance < .08f) return true;
            int count = gameObject.scene.GetPhysicsScene().Raycast(origin, delta / distance, floorHits,
                distance - .04f, actor.Profile.obstructionMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!floorHits[i].collider.GetComponentInParent<SamuraiCombatant>()) return false;
            return true;
        }

        GroundWave GetWave(bool signature)
        {
            foreach (var wave in waves)
                if (signature ? wave.renderer == shockwave : wave.renderer != shockwave && !wave.renderer.enabled)
                    return wave;
            var renderer = shockwave;
            if (!signature)
            {
                var go = new GameObject("Hammer ground wave", typeof(MeshFilter), typeof(MeshRenderer))
                    { layer = shockwave.gameObject.layer, hideFlags = HideFlags.DontSave };
                go.transform.SetParent(shockwave.transform.parent, false);
                renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = shockwave.sharedMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            var created = new GroundWave { renderer = renderer, mesh = new Mesh { name = "Hammer impact surface", hideFlags = HideFlags.DontSave } };
            created.mesh.MarkDynamic();
            renderer.GetComponent<MeshFilter>().sharedMesh = created.mesh;
            waves.Add(created);
            return created;
        }

        void FitWaveToGround(RaycastHit contact, GroundWave wave)
        {
            bool signature = wave.renderer == shockwave;
            int rings = signature ? Rings : 3, sectors = signature ? Sectors : 20;
            float reach = radius * wave.power;
            var frame = wave.renderer.transform;
            var physics = gameObject.scene.GetPhysicsScene();
            vertices[0] = Vector3.up * .035f;
            uv[0] = new Vector2(.5f, .5f);
            onFloor[0] = true;
            int count = 0;
            for (int ring = 1; ring <= rings; ring++)
            {
                float distance = ring / (float)rings;
                for (int side = 0; side < sectors; side++)
                {
                    int index = 1 + (ring - 1) * sectors + side;
                    float angle = 2f * Mathf.PI * side / sectors;
                    var disk = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                    uv[index] = disk * .5f + Vector2.one * .5f;
                    Vector3 expected = frame.TransformPoint(new Vector3(disk.x * reach, 0f, disk.y * reach));
                    int hits = physics.Raycast(expected + Vector3.up * .72f, Vector3.down, floorHits, 1.44f,
                        actor.Profile.obstructionMask, QueryTriggerInteraction.Ignore);
                    float closest = float.MaxValue;
                    onFloor[index] = false;
                    for (int i = 0; i < hits; i++)
                    {
                        var h = floorHits[i];
                        float offset = Mathf.Abs(h.point.y - expected.y);
                        if (offset >= closest || h.normal.y < .55f || h.collider.GetComponentInParent<SamuraiCombatant>()) continue;
                        closest = offset;
                        onFloor[index] = true;
                        vertices[index] = frame.InverseTransformPoint(h.point + h.normal * .035f);
                    }
                    if (onFloor[index] && !ClearPath(contact.point + contact.normal * .35f,
                            frame.TransformPoint(vertices[index]) + contact.normal * .35f))
                        onFloor[index] = false;
                }
                for (int side = 0; side < sectors; side++)
                {
                    int outer = 1 + (ring - 1) * sectors + side;
                    int next = 1 + (ring - 1) * sectors + (side + 1) % sectors;
                    int inner = ring == 1 ? 0 : outer - sectors;
                    AddTriangle(inner, next, outer, ref count);
                    if (ring > 1) AddTriangle(inner, next - sectors, next, ref count);
                }
            }
            int vertexCount = 1 + rings * sectors;
            wave.mesh.Clear();
            wave.mesh.SetVertices(vertices, 0, vertexCount);
            wave.mesh.SetUVs(0, uv, 0, vertexCount);
            wave.mesh.SetTriangles(indices, 0, count, 0);
        }

        void AddTriangle(int a, int b, int c, ref int count)
        {
            if (!onFloor[a] || !onFloor[b] || !onFloor[c]) return;
            indices[count++] = a;
            indices[count++] = b;
            indices[count++] = c;
        }

        void Emit(ParticleSystem system, int count, RaycastHit hit, Quaternion orientation, System.Random random, float power)
        {
            if (!system) return;
            bool cloud = system == dust, stone = system == rubble;
            system.transform.SetPositionAndRotation(hit.point, orientation);
            system.Play(false);
            for (int i = 0; i < count; i++)
            {
                float a = Mathf.PI * 2f * (i + (float)random.NextDouble()) / count;
                Vector3 outward = orientation * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float speed = (float)random.NextDouble(), size = (float)random.NextDouble();
                bool column = cloud && power >= .5f && i % 4 == 0;
                float width = cloud ? Mathf.Lerp(1.45f, 2.8f, size) : stone ? Mathf.Lerp(.10f, .33f, size) : Mathf.Lerp(.023f, .057f, size);
                var particle = new ParticleSystem.EmitParams
                {
                    position = hit.point + (outward * (cloud ? .55f + speed * .65f : .15f + speed * .45f) + hit.normal * (cloud ? .22f : .12f)) * power,
                    velocity = (outward * (column ? 1.6f : Mathf.Lerp(cloud ? 2.4f : 2.7f, cloud ? 5.4f : 7.2f, speed))
                        + hit.normal * (cloud ? (column ? 3.1f : .7f) + size * 1.1f : (stone ? 3.4f : 5.5f) + size * 4f)) * Mathf.Sqrt(power),
                    startLifetime = (cloud ? .63f + size * .46f : stone ? .52f + size * .4f : .19f + size * .30f) * Mathf.Lerp(.4f, 1f, power),
                    startSize3D = new Vector3(width, width * (cloud ? .84f : stone ? .7f : 5.5f), width) * Mathf.Lerp(.17f, 1f, power),
                    rotation3D = stone ? new Vector3(57f * size, 360f * speed, 143f * size) : Vector3.zero,
                    startColor = cloud ? Color.Lerp(new Color(.31f,.33f,.42f,.73f), new Color(.68f,.69f,.79f,.78f), size)
                        : stone ? Color.Lerp(new Color(.19f,.20f,.25f), new Color(.43f,.44f,.52f), size)
                        : Color.Lerp(new Color(.37f,.32f,.94f), new Color(.76f,.70f,1f), size)
                };
                system.Emit(particle, 1);
            }
        }
    }
}
