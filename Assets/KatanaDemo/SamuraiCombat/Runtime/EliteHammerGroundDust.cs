using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace OCDesign.Samurai
{
    [DefaultExecutionOrder(310), DisallowMultipleComponent]
    public sealed class EliteHammerGroundDust : MonoBehaviour
    {
        [System.Serializable]
        struct Strike
        {
            [Min(0)] public int damageWindow;
            [Range(0f, 1f)] public float phase;
            [Tooltip("接触帧锤面采样点，相对于角色根节点。")] public Vector3 point;
            public bool graze;
        }

        [System.Serializable]
        struct StrikeTrack
        {
            public SamuraiActionDefinition action;
            public Strike[] strikes;
        }

        [SerializeField] SamuraiCombatant actor;
        [SerializeField] SamuraiActionDefinition slam;
        [SerializeField] Transform hammer;
        [Tooltip("锤头表面局部坐标，随正式握锤姿态扫掠。")]
        [SerializeField] Vector3[] facePoints = System.Array.Empty<Vector3>();
        [Tooltip("按挥击发生顺序记录。同一伤害窗内再次举锤并落下时，可配置独立的触地点。")]
        [SerializeField] StrikeTrack[] groundStrikes = System.Array.Empty<StrikeTrack>();
        [SerializeField] Material dustMaterial;
        [SerializeField, Range(.3f, 2f)] float puffWidth = 1.45f;
        [SerializeField, Range(.15f, 1f)] float puffSeconds = .52f;

        const float ContactStart = 36f / 60f;
        const float ContactEnd = 54f / 60f;
        readonly RaycastHit[] hits = new RaycastHit[16];
        Matrix4x4 previousPose;
        Vector3 previousRootPosition;
        Quaternion previousRootRotation;
        Strike[] strikes;
        int nextStrike;
        float previousTime;
        int serial = -1;
        int lastContactWindow = -1;
        ParticleSystem dust;
        EliteSkyfallEffects skyfall;
        public event System.Action<SamuraiActionDefinition, RaycastHit> GroundContact;
        internal float ContactPower { get; private set; }

        void OnEnable()
        {
            TryGetComponent(out skyfall);
            if (actor) actor.CombatReset += ResetEffect;
            ResetEffect();
        }

        void OnDisable()
        {
            if (actor) actor.CombatReset -= ResetEffect;
            ResetEffect();
        }

        void ResetEffect()
        {
            serial = -1;
            lastContactWindow = -1;
            strikes = null;
            ContactPower = 0f;
            if (dust) dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        void LateUpdate()
        {
            if (!actor || !actor.isActiveAndEnabled || !actor.IsAttacking ||
                !actor.Actions.ActiveAction || !hammer || !dustMaterial)
            {
                serial = -1;
                return;
            }

            var pose = hammer.localToWorldMatrix;
            var action = actor.Actions.ActiveAction;
            float time = actor.StateNormalizedTime * action.Duration;
            if (serial != actor.Actions.AttackSerial)
            {
                serial = actor.Actions.AttackSerial;
                lastContactWindow = -1;
                nextStrike = 0;
                strikes = null;
                foreach (var track in groundStrikes)
                    if (track.action == action) { strikes = track.strikes; break; }
                previousTime = 0f;
                previousPose = pose;
                previousRootPosition = transform.position;
                previousRootRotation = transform.rotation;
            }
            if (time <= previousTime) return;
            if (strikes != null && strikes.Length > 0)
                SampleStrikes(action, time, pose);
            else
            {
                for (int i = lastContactWindow + 1; i < action.DamageWindowCount; i++)
                {
                    Vector2 window = action.GetDamageWindow(i) * action.Duration;
                    float nextStart = i + 1 < action.DamageWindowCount
                        ? action.GetDamageWindow(i + 1).x * action.Duration : action.Duration;
                    float begin = action == slam ? ContactStart : window.x;
                    float end = action == slam ? ContactEnd : Mathf.Min(window.y + .15f, nextStart);
                    if (time < begin) break;
                    if (previousTime >= end) continue;
                    float from = Mathf.InverseLerp(previousTime, time, begin);
                    float to = Mathf.InverseLerp(previousTime, time, end);
                    if (FindFirstContact(pose, from, to, time - previousTime, out var contact, out var travel))
                    {
                        EmitContact(action, i, false, contact, travel);
                    }
                }
            }
            previousPose = pose;
            previousTime = time;
            previousRootPosition = transform.position;
            previousRootRotation = transform.rotation;
        }

        void SampleStrikes(SamuraiActionDefinition action, float time, Matrix4x4 pose)
        {
            // Prefer the moving hammer face on real terrain. A sampled point at the beat
            // recovers brief contacts that fall completely between two rendered poses.
            while (nextStrike < strikes.Length)
            {
                var strike = strikes[nextStrike];
                float beat = strike.phase * action.Duration;
                float begin = beat - .11f, end = beat + .13f;
                if (action.rootMotionHeight != null && action.rootMotionHeight.length > 0)
                    begin = Mathf.Max(begin, action.GetDamageWindow(strike.damageWindow).x * action.Duration);
                if (time < begin) return;
                float from = Mathf.InverseLerp(previousTime, time, begin);
                float to = Mathf.InverseLerp(previousTime, time, end);
                if (previousTime < end && FindFirstContact(pose, from, to, time - previousTime, out var hit, out var travel))
                    EmitContact(action, strike.damageWindow, strike.graze, hit, travel);
                else if (previousTime <= beat && time >= beat && ContactAtBeat(action, strike, beat, time, out hit))
                    EmitContact(action, strike.damageWindow, strike.graze, hit, transform.forward);
                else if (time < end) return;
                nextStrike++;
            }
        }

        bool ContactAtBeat(SamuraiActionDefinition action, Strike strike, float beat, float time, out RaycastHit contact)
        {
            float t = Mathf.InverseLerp(previousTime, time, beat);
            Vector3 point = Vector3.Lerp(previousRootPosition, transform.position, t)
                + Quaternion.Slerp(previousRootRotation, transform.rotation, t) * Vector3.Scale(transform.lossyScale, strike.point);
            // A mostly horizontal pass needs actual contact. A downward blow can
            // stop just shy of the surface in the retargeted animation.
            float clearance = strike.graze ? .07f : .32f;
            const float above = .22f;
            int count = gameObject.scene.GetPhysicsScene().Raycast(point + Vector3.up * above, Vector3.down,
                hits, above + clearance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            contact = default;
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.normal.y < .55f || h.collider.GetComponentInParent<SamuraiCombatant>() ||
                    (contact.collider && h.distance >= contact.distance) || (skyfall && !skyfall.CanLandAt(action, h.point))) continue;
                contact = h;
            }
            return contact.collider;
        }

        void EmitContact(SamuraiActionDefinition action, int window, bool graze, RaycastHit hit, Vector3 travel)
        {
            lastContactWindow = window;
            ContactPower = skyfall ? skyfall.PowerForImpact(action, window) * (graze ? .65f : 1f) : 1f;
            Burst(hit, travel);
            GroundContact?.Invoke(action, hit);
        }

        bool FindFirstContact(Matrix4x4 pose, float from, float to, float elapsed, out RaycastHit contact, out Vector3 travel)
        {
            // On long frames the hammer rotates past the floor between endpoint samples.
            // Subdivide the rigid head's motion before testing its surface against the courtyard.
            if (elapsed <= 1f / 24f)
                return SweepSurface(previousPose, pose, from, to, out contact, out travel);
            int steps = Mathf.Clamp(Mathf.CeilToInt(Quaternion.Angle(previousPose.rotation, pose.rotation) / 12f), 1, 8);
            var start = InterpolatePose(pose, from);
            for (int i = 1; i <= steps; i++)
            {
                var end = InterpolatePose(pose, Mathf.Lerp(from, to, i / (float)steps));
                if (SweepSurface(start, end, 0f, 1f, out contact, out travel)) return true;
                start = end;
            }
            contact = default;
            travel = Vector3.zero;
            return false;
        }

        Matrix4x4 InterpolatePose(Matrix4x4 pose, float t)
        {
            if (t <= 0f) return previousPose;
            if (t >= 1f) return pose;
            return Matrix4x4.TRS(Vector3.Lerp(previousPose.GetColumn(3), pose.GetColumn(3), t),
                Quaternion.Slerp(previousPose.rotation, pose.rotation, t), Vector3.Lerp(previousPose.lossyScale, pose.lossyScale, t));
        }

        bool SweepSurface(Matrix4x4 start, Matrix4x4 end, float from, float to, out RaycastHit contact, out Vector3 travel)
        {
            contact = default;
            travel = Vector3.zero;
            float earliest = float.PositiveInfinity;
            var physics = gameObject.scene.GetPhysicsScene();
            foreach (var localPoint in facePoints)
            {
                Vector3 a = start.MultiplyPoint3x4(localPoint);
                Vector3 step = end.MultiplyPoint3x4(localPoint) - a;
                Vector3 sweep = step * (to - from);
                float length = sweep.magnitude;
                if (sweep.y >= 0f || length < .001f) continue;
                int count = physics.Raycast(a + from * step, sweep / length, hits, length,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    var hit = hits[i];
                    float fraction = hit.distance / length;
                    if (fraction >= earliest || hit.normal.y < .55f ||
                        hit.collider.GetComponentInParent<SamuraiCombatant>()) continue;
                    if (skyfall && !skyfall.CanLandAt(actor.Actions.ActiveAction, hit.point)) continue;
                    earliest = fraction;
                    contact = hit;
                    travel = step;
                }
            }
            return contact.collider != null;
        }

        void Burst(RaycastHit hit, Vector3 travel)
        {
            if (!dust) CreateDust();
            Vector3 along = Vector3.ProjectOnPlane(travel, hit.normal).normalized;
            if (along.sqrMagnitude < .01f) along = Vector3.ProjectOnPlane(transform.forward, hit.normal).normalized;
            Vector3 side = Vector3.Cross(hit.normal, along);
            dust.Play(false);
            for (int i = 0; i < 4; i++)
            {
                float fan = (i - 1.5f) / 1.5f;
                float width = puffWidth * Mathf.Lerp(.52f, 1f, ContactPower) * (1f - .31f * Mathf.Abs(fan));
                var puff = new ParticleSystem.EmitParams
                {
                    position = hit.point + hit.normal * (.09f * width) + side * (.14f * width * fan),
                    velocity = along * (.58f + .19f * i) + side * (fan * 1.25f) + hit.normal * (.18f + .045f * i),
                    startSize3D = new Vector3(width, width * (.47f + .055f * i), width),
                    startLifetime = puffSeconds * (.82f + .06f * i),
                    startColor = new Color(.48f + .035f * i, .50f + .03f * i, .62f + .03f * i, .82f)
                };
                dust.Emit(puff, 1);
            }
        }

        void CreateDust()
        {
            var go = new GameObject("Hammer ground dust") { hideFlags = HideFlags.DontSave, layer = gameObject.layer };
            go.transform.SetParent(transform, false);
            dust = go.AddComponent<ParticleSystem>();
            dust.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = dust.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startSize3D = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            main.maxParticles = 16;
            var emission = dust.emission;
            emission.enabled = false;
            var shape = dust.shape;
            shape.enabled = false;
            var sheet = dust.textureSheetAnimation;
            sheet.enabled = true;
            sheet.numTilesX = sheet.numTilesY = 8;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, .9999f));
            var growth = dust.sizeOverLifetime;
            growth.enabled = true;
            growth.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, .48f, 1f, 1.12f));
            var renderer = dust.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = dustMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }
}

