using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace OCDesign.Samurai
{
    [DisallowMultipleComponent, RequireComponent(typeof(CanvasRenderer))]
    [AddComponentMenu("OC Design/Samurai/Damage Numbers")]
    public sealed class SamuraiDamageNumbers : MaskableGraphic
    {
        [Tooltip("上排为普通伤害，下排为暴击。每排依次为 0–9、小数点、小于号。")]
        public Texture2D digits;
        [Min(1f)] public float normalHeight = 58f;
        [Min(1f)] public float criticalHeight = 80f;
        [Min(.1f)] public float normalSeconds = .72f;
        [Min(.1f)] public float criticalSeconds = .92f;

        const int Capacity = 24;
        const int Columns = 12;
        // The painted atlas has 80 × 96 cells. Advances are independent of the slanted overhang.
        static readonly int[] Advances = { 48, 32, 48, 47, 49, 47, 47, 44, 48, 47, 17, 36 };
        static readonly Vector2[] Offsets = {
            new Vector2(26, 27), new Vector2(-44, 38), new Vector2(45, 76), new Vector2(-30, 89)
        };
        readonly List<Popup> visible = new List<Popup>(Capacity);
        SamuraiHUDView hud;
        SamuraiCombatant boundPlayer;
        int nextLane;

        struct Popup
        {
            public Vector3 point;
            public string text;
            public float start, duration;
            public int lane;
            public bool critical, incoming;
        }

        public override Texture mainTexture => digits != null ? digits : base.mainTexture;

        protected override void OnEnable()
        {
            base.OnEnable();
            hud = GetComponentInParent<SamuraiHUDView>();
            if (Application.isPlaying) Bind(hud != null ? hud.player : null);
        }

        protected override void OnDisable()
        {
            Bind(null);
            base.OnDisable();
        }

        void Bind(SamuraiCombatant actor)
        {
            if (ReferenceEquals(boundPlayer, actor)) return;
            if (boundPlayer != null)
            {
                boundPlayer.HealthDamageDealt -= Outgoing;
                boundPlayer.DamageReceived -= Incoming;
                boundPlayer.CombatReset -= Clear;
            }
            Clear();
            boundPlayer = actor;
            if (actor == null) return;
            actor.HealthDamageDealt += Outgoing;
            actor.DamageReceived += Incoming;
            actor.CombatReset += Clear;
        }

        void Clear()
        {
            visible.Clear();
            nextLane = 0;
            SetVerticesDirty();
        }

        void Outgoing(SamuraiDamageFeedback feedback) => Show(feedback, false);
        void Incoming(SamuraiDamageFeedback feedback) => Show(feedback, true);

        void Show(SamuraiDamageFeedback feedback, bool incoming)
        {
            if (digits == null || hud == null || hud.worldCamera == null || Time.timeScale <= 0f
                || !(feedback.HealthDamage > 0f) || float.IsInfinity(feedback.HealthDamage)) return;
            if (!Project(feedback.Hit.Point, out _)) return;
            bool critical = feedback.Hit.IsCritical;
            if (visible.Count == Capacity) visible.RemoveAt(0);
            if (visible.Count == 0) nextLane = 0;
            visible.Add(new Popup
            {
                point = feedback.Hit.Point, critical = critical, incoming = incoming,
                text = feedback.HealthDamage < .005f ? "<0.01" : feedback.HealthDamage.ToString("0.##", CultureInfo.InvariantCulture),
                start = Time.time, duration = Mathf.Max(.1f, critical ? criticalSeconds : normalSeconds), lane = nextLane
            });
            nextLane = (nextLane + 1) % Offsets.Length;
            SetVerticesDirty();
        }

        void LateUpdate()
        {
            if (!Application.isPlaying) return;
            Bind(hud != null ? hud.player : null);
            if (visible.Count == 0) return;
            for (int i = visible.Count - 1; i >= 0; --i)
                if (Time.time - visible[i].start >= visible[i].duration) visible.RemoveAt(i);
            SetVerticesDirty();
        }

        bool Project(Vector3 world, out Vector2 local)
        {
            local = default;
            if (hud == null || hud.worldCamera == null || canvas == null) return false;
            Vector3 p = hud.worldCamera.WorldToViewportPoint(world);
            if (!(p.z > hud.worldCamera.nearClipPlane && p.x >= 0f && p.x <= 1f && p.y >= 0f && p.y <= 1f))
                return false;
            Camera uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform,
                hud.worldCamera.ViewportToScreenPoint(p), uiCamera, out local);
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (digits == null) return;
            foreach (var label in visible)
            {
                if (!Project(label.point, out Vector2 anchor)) continue;
                float age = Mathf.Clamp01((Time.time - label.start) / label.duration);
                float pop = 1f - Mathf.Clamp01(age / .22f);
                float height = (label.critical ? criticalHeight : normalHeight)
                    * (1f + (label.critical ? .32f : .13f) * pop * pop);
                Vector2 offset = Offsets[label.lane];
                offset.x *= 1f + .36f * age;
                offset.y += (label.critical ? 78f : 56.4f) * age * (2f - age);
                Color tint = label.incoming && !label.critical ? new Color(1f, .60f, .61f) : Color.white;
                tint *= color;
                tint.a *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.57f, 1f, age));
                DrawNumber(mesh, label, anchor + offset, height, tint);
            }
        }

        static int Glyph(char c) => c == '.' ? 10 : c == '<' ? 11 : c - '0';

        static void DrawNumber(VertexHelper mesh, Popup label, Vector2 center, float height, Color32 tint)
        {
            float scale = height / 96f;
            int advance = 0;
            foreach (char c in label.text) advance += Advances[Glyph(c)];
            float x = center.x - (advance * .5f + 9f) * scale;
            float y = center.y - height * .5f;
            float v = label.critical ? 0f : .5f;
            foreach (char c in label.text)
            {
                int index = Glyph(c);
                float u = (float)index / Columns, uEnd = (index + 1f) / Columns;
                float right = x + 80f * scale;
                int first = mesh.currentVertCount;
                mesh.AddVert(new Vector3(x, y), tint, new Vector2(u, v));
                mesh.AddVert(new Vector3(x, y + height), tint, new Vector2(u, v + .5f));
                mesh.AddVert(new Vector3(right, y + height), tint, new Vector2(uEnd, v + .5f));
                mesh.AddVert(new Vector3(right, y), tint, new Vector2(uEnd, v));
                mesh.AddTriangle(first, first + 1, first + 2);
                mesh.AddTriangle(first, first + 2, first + 3);
                x += Advances[index] * scale;
            }
        }
    }
}
