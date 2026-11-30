using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OCDesign.Samurai
{
    // Apply the additive bend only while rendering. Combat, weapon sweeps and paired
    // poses always sample the animator's original bones, including on a frozen frame.
    internal sealed class SamuraiHitFlinch
    {
        // Based on the rise and return of the torso in COMMON_00262 (0.15 s).
        // Start partway into the rise so the contact frame already reads at low FPS.
        const float ReferenceDuration = .15f;
        static readonly AnimationCurve Envelope = new AnimationCurve(
            new Keyframe(0f, .30f, 0f, 16f),
            new Keyframe(.045f, 1f, 0f, 0f),
            new Keyframe(.085f, .64f, -15f, -15f),
            new Keyframe(ReferenceDuration, 0f, 0f, 0f));

        readonly Transform actor;
        readonly Transform spine;
        readonly List<SkinnedMeshRenderer> skinsToRestore = new List<SkinnedMeshRenderer>();
        Vector3 localAxis;
        Quaternion baseRotation;
        float peakDegrees, duration;
        double started;
        int renderDepth;
        bool listening;

        internal SamuraiHitFlinch(Animator animator, Transform actor)
        {
            this.actor = actor;
            if (!animator) return;
            if (animator.isHuman)
                spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            if (!spine)
                foreach (var bone in animator.GetComponentsInChildren<Transform>(true))
                    if (bone.name == "Spine") { spine = bone; break; }
        }

        internal void Play(SamuraiDamageHit hit, float degrees, float seconds)
        {
            if (!spine || degrees <= 0f || seconds <= 0f) { Stop(); return; }
            switch (SamuraiHitReactionSelector.Direction(hit, actor))
            {
                case SamuraiHitDirection.Left:  localAxis = new Vector3(0f, .38f, -1f); break;
                case SamuraiHitDirection.Right: localAxis = new Vector3(0f, -.38f, 1f); break;
                case SamuraiHitDirection.Back:  localAxis = Vector3.right; break;
                default:                       localAxis = Vector3.left; break;
            }
            peakDegrees = degrees;
            duration = seconds;
            started = Time.timeAsDouble;
            if (listening) return;
            // The render callback bends the spine after Unity's normal skinning pass.
            // The body and its outline must sample the bones again for this draw.
            actor.GetComponentsInChildren(true, skinsToRestore);
            skinsToRestore.RemoveAll(skin => skin.forceMatrixRecalculationPerRender);
            foreach (var skin in skinsToRestore) skin.forceMatrixRecalculationPerRender = true;
            listening = true;
            RenderPipelineManager.beginContextRendering += BeginRender;
            RenderPipelineManager.endContextRendering += EndRender;
        }

        void BeginRender(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (renderDepth > 0) { renderDepth++; return; }
            float age = (float)(Time.timeAsDouble - started);
            if (!spine || age >= duration) { Stop(); return; }
            baseRotation = spine.localRotation;
            renderDepth = 1;
            float angle = peakDegrees * Envelope.Evaluate(age * ReferenceDuration / duration);
            spine.rotation = Quaternion.AngleAxis(angle, actor.TransformDirection(localAxis)) * spine.rotation;
        }

        void EndRender(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (renderDepth > 0 && --renderDepth == 0 && spine)
                spine.localRotation = baseRotation;
        }

        internal void Stop()
        {
            if (!listening) return;
            if (renderDepth > 0 && spine) spine.localRotation = baseRotation;
            renderDepth = 0;
            RenderPipelineManager.beginContextRendering -= BeginRender;
            RenderPipelineManager.endContextRendering -= EndRender;
            foreach (var skin in skinsToRestore)
                if (skin) skin.forceMatrixRecalculationPerRender = false;
            skinsToRestore.Clear();
            listening = false;
        }
    }
}
