using UnityEngine;

namespace OCDesign.Samurai
{
    [DisallowMultipleComponent, DefaultExecutionOrder(340)]
    public sealed class EliteMoonLatchDial : MonoBehaviour
    {
        [SerializeField] Transform outerCyanRing;
        [SerializeField] Transform innerAmberRing;

        const double CycleSeconds = 6.0;

        // Paired execution poses can restore child rotations earlier in LateUpdate.
        void LateUpdate()
        {
            // Both rings use the game clock, so pausing and resuming preserves their phase.
            float angle = (float)(Time.timeAsDouble % CycleSeconds * (360.0 / CycleSeconds));
            if (outerCyanRing) outerCyanRing.localRotation = Quaternion.AngleAxis(angle, Vector3.forward);
            if (innerAmberRing) innerAmberRing.localRotation = Quaternion.AngleAxis(-2f * angle, Vector3.forward);
        }
    }
}
