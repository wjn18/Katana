using UnityEngine;

namespace OCDesign.Samurai
{
    [DefaultExecutionOrder(350), DisallowMultipleComponent, RequireComponent(typeof(MeshRenderer), typeof(AudioSource))]
    public sealed class EliteGroundWaveWarning : MonoBehaviour
    {
        [SerializeField] SamuraiCombatant actor;
        [Tooltip("从冲击波出手往前数的秒数。")]
        [SerializeField, Min(.05f)] float leadSeconds = .6f;

        const float FlashSeconds = .36f;
        static readonly int ProgressId = Shader.PropertyToID("_Progress");
        MeshRenderer ring;
        AudioSource latch;
        MaterialPropertyBlock properties;
        int soundedSerial = -1;

        void Awake()
        {
            ring = GetComponent<MeshRenderer>();
            latch = GetComponent<AudioSource>();
            properties = new MaterialPropertyBlock();
            // The shader faces each rendering camera. Keep a volume around the moving head.
            ring.localBounds = new Bounds(Vector3.zero, Vector3.one * 1.4f);
            ring.enabled = false;
        }

        void OnEnable()
        {
            if (actor) actor.CombatReset += ResetCue;
        }

        void OnDisable()
        {
            if (actor) actor.CombatReset -= ResetCue;
            Hide();
        }

        void ResetCue()
        {
            soundedSerial = -1;
            Hide();
        }

        void Hide()
        {
            if (!ring || !ring.enabled) return;
            ring.enabled = false;
            latch.Stop();
        }

        void LateUpdate()
        {
            var move = actor && actor.isActiveAndEnabled && actor.IsAttacking ? actor.Actions.ActiveAction : null;
            if (!move || !move.groundWaveMaterial)
            {
                Hide();
                return;
            }

            // Both final strikes are past the first damage window and use the base playback speed.
            float remaining = (move.groundWavePhase - actor.StateNormalizedTime) * move.Duration
                / move.AttackPlaybackSpeed(move.groundWavePhase);
            float age = leadSeconds - remaining;
            float duration = Mathf.Min(leadSeconds, FlashSeconds);
            if (age < 0f || age >= duration)
            {
                Hide();
                return;
            }

            if (soundedSerial != actor.Actions.AttackSerial)
            {
                soundedSerial = actor.Actions.AttackSerial;
                latch.Play();
            }
            properties.SetFloat(ProgressId, age / duration);
            ring.SetPropertyBlock(properties);
            ring.enabled = true;
        }
    }
}
