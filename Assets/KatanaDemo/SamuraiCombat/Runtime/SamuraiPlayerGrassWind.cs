using UnityEngine;

namespace OCDesign.Samurai
{
    [DisallowMultipleComponent, RequireComponent(typeof(SamuraiCombatant))]
    [DefaultExecutionOrder(100)]
    public sealed class SamuraiPlayerGrassWind : MonoBehaviour
    {
        // The meadow mesh builders reserve this much extra room for the wind.
        public const float MaxTipBend = 0.24f;

        [Tooltip("玩家周围受风草叶的水平半径（米）。"), Min(0.1f)]
        [SerializeField] private float radius = 1.65f;
        [Tooltip("全速时草尖沿步向的最大位移（米）。"), Range(0f, MaxTipBend)]
        [SerializeField] private float tipBend = 0.21f;
        [Tooltip("达到最大风力所需的水平移动速度（米/秒）。"), Min(0.1f)]
        [SerializeField] private float fullStrengthSpeed = 5f;
        [Tooltip("停步后行走风衰减 95% 所需的秒数。"), Min(0.02f)]
        [SerializeField] private float releaseSeconds = 0.32f;

        [Header("攻击带风")]
        [Tooltip("挥击轨迹两侧影响草叶的半径（米）。"), Min(0.1f)]
        [SerializeField] private float attackRadius = 1.45f;
        [Tooltip("快速挥击时草尖的最大偏移（米）。设为 0 关闭攻击风。"), Range(0f, MaxTipBend)]
        [SerializeField] private float attackTipBend = 0.24f;
        [Tooltip("挥击经过后草叶恢复所需的秒数。"), Range(0.05f, 0.5f)]
        [SerializeField] private float attackReleaseSeconds = 0.32f;

        private static readonly int OriginId = Shader.PropertyToID("_SamuraiGrassWindOrigin");
        private static readonly int BendId = Shader.PropertyToID("_SamuraiGrassWindBend");
        private static readonly int SwingFromId = Shader.PropertyToID("_SamuraiGrassSwingFrom");
        private static readonly int SwingDeltaId = Shader.PropertyToID("_SamuraiGrassSwingDelta");
        private static readonly int SwingBoundsId = Shader.PropertyToID("_SamuraiGrassSwingBounds");
        private static readonly int SwingSettingsId = Shader.PropertyToID("_SamuraiGrassSwingSettings");

        // Short world-space segments retain the curve as the blade changes direction.
        private const int MaxStrokes = 6;
        private struct Stroke
        {
            public Vector3 from, to;
            public double began, updated;
            public float speedFactor;
            public int serial;
        }
        private readonly Stroke[] strokes = new Stroke[MaxStrokes];
        private readonly Vector4[] starts = new Vector4[MaxStrokes];
        private readonly Vector4[] deltas = new Vector4[MaxStrokes];
        private int newest = -1, strokeCount;
        private SamuraiWeaponAttack weapon;
        private SamuraiCombatant actor;
        private Vector3 previousPosition;
        private Vector2 bend;

        private void OnEnable()
        {
            actor = GetComponent<SamuraiCombatant>();
            actor.CombatReset += OnCombatReset;
            OnCombatReset();
        }

        private void OnDisable()
        {
            actor.CombatReset -= OnCombatReset;
            BindWeapon(null);
            ResetWind();
        }

        private void OnCombatReset()
        {
            BindWeapon(actor.Weapon);
            ResetWind();
        }

        private void BindWeapon(SamuraiWeaponAttack current)
        {
            if (weapon == current) return;
            if (weapon != null) weapon.SweepQueried -= RecordSweep;
            weapon = current;
            if (weapon != null) weapon.SweepQueried += RecordSweep;
        }

        private void ResetWind()
        {
            previousPosition = transform.position;
            bend = Vector2.zero;
            Shader.SetGlobalVector(BendId, Vector4.zero);
            ClearStrokes();
        }

        private void LateUpdate()
        {
            BindWeapon(actor.Weapon);
            SampleMovement(transform.position, Time.deltaTime);
            PublishStrokes(Time.timeAsDouble);
        }

        private void ClearStrokes()
        {
            newest = -1;
            strokeCount = 0;
            Shader.SetGlobalVector(SwingSettingsId, Vector4.zero);
        }

        private void RecordSweep(WeaponTrailSweep sweep)
        {
            // The combat sampler already clips these endpoints to each active window, including misses.
            if (attackTipBend <= 0f || Time.deltaTime <= 0f) return;
            Vector3 from = Vector3.Lerp(sweep.FromBase, sweep.FromTip, 0.75f);
            Vector3 to = Vector3.Lerp(sweep.ToBase, sweep.ToTip, 0.75f);
            Vector3 motion = to - from;
            float distance = motion.magnitude;
            if (distance < 0.0001f) return;

            double now = Time.timeAsDouble;
            float speedFactor = Mathf.Clamp01(distance / (6f * Time.deltaTime));
            int serial = actor.Actions.AttackSerial;
            if (newest >= 0)
            {
                ref Stroke last = ref strokes[newest];
                Vector3 prior = last.to - last.from;
                if (serial == last.serial && now - last.began < 0.055 &&
                    (from - last.to).sqrMagnitude < 0.0001f &&
                    Vector3.Dot(prior.normalized, motion) > 0.8f * distance)
                {
                    last.to = to;
                    last.updated = now;
                    last.speedFactor = Mathf.Max(last.speedFactor, speedFactor);
                    return;
                }
            }
            newest = (newest + 1) % MaxStrokes;
            strokeCount = Mathf.Min(strokeCount + 1, MaxStrokes);
            strokes[newest] = new Stroke { from = from, to = to, began = now, updated = now,
                speedFactor = speedFactor, serial = serial };
        }

        private void PublishStrokes(double now)
        {
            if (strokeCount == 0) return;
            float reach = Mathf.Max(0.1f, attackRadius);
            float lifetime = Mathf.Max(0.05f, attackReleaseSeconds);
            float amplitude = Mathf.Clamp(attackTipBend, 0f, MaxTipBend);
            Bounds bounds = default;
            int active = 0;
            for (int i = 0; i < strokeCount; i++)
            {
                Stroke s = strokes[i];
                float fade = Mathf.SmoothStep(1f, 0f, (float)(now - s.updated) / lifetime);
                float strength = amplitude * s.speedFactor * fade;
                if (strength <= 0f) continue;
                Vector3 span = s.to - s.from;
                float length = span.magnitude;
                if (length < 0.0001f) continue;
                starts[active] = new Vector4(s.from.x, s.from.y, s.from.z, 1f / length);
                deltas[active] = new Vector4(span.x, span.y, span.z, strength);
                if (active == 0) bounds = new Bounds(s.from, Vector3.zero);
                bounds.Encapsulate(s.from);
                bounds.Encapsulate(s.to);
                active++;
            }
            if (active == 0) { ClearStrokes(); return; }
            Shader.SetGlobalVectorArray(SwingFromId, starts);
            Shader.SetGlobalVectorArray(SwingDeltaId, deltas);
            Shader.SetGlobalVector(SwingBoundsId, new Vector4(bounds.min.x - reach, bounds.min.z - reach,
                bounds.max.x + reach, bounds.max.z + reach));
            Shader.SetGlobalVector(SwingSettingsId, new Vector4(active, 1f / (reach * reach), MaxTipBend, 0f));
        }

        private void SampleMovement(Vector3 position, float dt)
        {
            Vector3 delta = position - previousPosition;
            previousPosition = position;
            // Warps and respawns must not blow a gust across the destination.
            float continuousStep = Mathf.Min(2f, 0.2f + 16f * dt);
            if (delta.sqrMagnitude > continuousStep * continuousStep)
            {
                ResetWind();
                return;
            }
            if (dt <= 0f) return;

            Vector2 velocity = new Vector2(delta.x, delta.z) / dt;
            Vector2 target = Vector2.ClampMagnitude(velocity / Mathf.Max(0.1f, fullStrengthSpeed), 1f)
                * Mathf.Clamp(tipBend, 0f, MaxTipBend);
            float decay = target.sqrMagnitude < bend.sqrMagnitude ? 3f / Mathf.Max(0.02f, releaseSeconds) : 18f;
            bend = Vector2.Lerp(bend, target, 1f - Mathf.Exp(-decay * dt));
            if (bend.sqrMagnitude < 1e-10f) bend = Vector2.zero;

            Shader.SetGlobalVector(OriginId, new Vector4(position.x, position.y, position.z, 1f / Mathf.Max(0.1f, radius)));
            Shader.SetGlobalVector(BendId, new Vector4(bend.x, bend.y, 0.28f * bend.magnitude, 0f));
        }
    }
}
