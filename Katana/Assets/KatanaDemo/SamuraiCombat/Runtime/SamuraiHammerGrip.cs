using UnityEngine;

namespace OCDesign.Samurai
{
    [DisallowMultipleComponent]
    public sealed class SamuraiHammerGrip : MonoBehaviour
    {
        [SerializeField] Transform leftPalm;
        [SerializeField] Transform rightBrace;
        [SerializeField] Vector2 shaftRange = new Vector2(-.60f, .80f);
        [SerializeField] float leftGripZ = -.38f;
        [SerializeField] float rightBraceGripZ = .25f;
        const float TransferSeconds = .18f;
        float lastClock;
        float transfer;

        public void ResetGrip()
        {
            lastClock = 0f;
            transfer = 0f;
            ApplyPose(0f);
        }

        // The combat clock also freezes during hit stop. Re-evaluating one tick never advances the transfer.
        public void Evaluate(bool bracing, float clock)
        {
            float elapsed = Mathf.Max(0f, clock - lastClock);
            lastClock = clock;
            transfer = Mathf.MoveTowards(transfer, bracing ? 1f : 0f, elapsed / TransferSeconds);
            ApplyPose(Mathf.SmoothStep(0f, 1f, transfer));
        }

        void ApplyPose(float braceWeight)
        {
            if (!leftPalm || !rightBrace) return;
            if (braceWeight >= 1f)
            {
                transform.SetPositionAndRotation(rightBrace.position, rightBrace.rotation);
                return;
            }

            float scale = transform.lossyScale.z;
            if (scale <= Mathf.Epsilon) return;
            Vector3 rightPalm = rightBrace.position + rightBrace.forward * (rightBraceGripZ * scale);
            Vector3 between = rightPalm - leftPalm.position;
            Vector3 palmLine = between.normalized;
            Vector3 forward = leftPalm.forward;
            float alignment = Vector3.Dot(forward, palmLine);
            // When the hands exchange ends, the wrist supplies the head direction through the release.
            // Either hand order can then resume a two-handed grip without flipping the hammer.
            float swingLimit = .7f * Mathf.Asin(Mathf.Clamp01(Mathf.Abs(alignment)));
            Vector3 axis = Vector3.RotateTowards(forward, alignment < 0f ? -palmLine : palmLine, swingLimit, 0f);
            Quaternion rotation = Quaternion.FromToRotation(forward, axis) * leftPalm.rotation;
            float separation = Vector3.Dot(between, axis) / scale;
            float rightZ = Mathf.Clamp(leftGripZ + separation, shaftRange.x, shaftRange.y);
            float leftZ = Mathf.Clamp(rightZ - separation, shaftRange.x, shaftRange.y);
            Vector3 grip = leftPalm.position + axis * ((rightZ - leftZ) * scale);

            rotation = Quaternion.Slerp(rotation, rightBrace.rotation, braceWeight);
            grip = Vector3.Lerp(grip, rightPalm, braceWeight);
            float station = Mathf.Lerp(rightZ, rightBraceGripZ, braceWeight);
            transform.SetPositionAndRotation(grip - rotation * Vector3.forward * (station * scale), rotation);
        }
    }
}
