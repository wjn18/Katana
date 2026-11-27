using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OCDesign.Samurai
{
    // The attack commits its world direction immediately. Ease the rendered model through
    // the windup while the controller, root motion and weapon sweeps use the committed pose.
    internal sealed class SamuraiActionTurnPresentation
    {
        readonly Transform root, model;
        readonly SamuraiActionController actions;
        float startPhase, endPhase, initialOffset;
        Quaternion baseRotation;
        int renderDepth;
        bool listening;

        internal SamuraiActionTurnPresentation(Transform root, Transform model, SamuraiActionController actions)
        {
            this.root = root;
            this.model = model;
            this.actions = actions;
        }

        float Offset => listening ? initialOffset * (1f - Mathf.SmoothStep(0f, 1f,
            Mathf.InverseLerp(startPhase, endPhase, actions.StateNormalizedTime))) : 0f;
        internal float VisibleYaw => root.eulerAngles.y + Offset;

        internal void Begin(float previousYaw, float start, float end)
        {
            Stop();
            initialOffset = -Mathf.DeltaAngle(previousYaw, root.eulerAngles.y);
            if (!Application.isPlaying || end <= start || Mathf.Abs(initialOffset) < .05f) return;
            startPhase = start;
            endPhase = end;
            listening = true;
            RenderPipelineManager.beginContextRendering += BeginRender;
            RenderPipelineManager.endContextRendering += EndRender;
        }

        void BeginRender(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (renderDepth > 0) { renderDepth++; return; }
            float offset = Offset;
            if (!model || Mathf.Abs(offset) < .01f) { Stop(); return; }
            baseRotation = model.localRotation;
            renderDepth = 1;
            model.rotation = Quaternion.AngleAxis(offset, Vector3.up) * model.rotation;
        }

        void EndRender(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (renderDepth > 0 && --renderDepth == 0 && model) model.localRotation = baseRotation;
        }

        internal void Stop()
        {
            if (!listening) return;
            if (renderDepth > 0 && model) model.localRotation = baseRotation;
            renderDepth = 0;
            listening = false;
            RenderPipelineManager.beginContextRendering -= BeginRender;
            RenderPipelineManager.endContextRendering -= EndRender;
        }
    }
}
