using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Pool = UnityEngine.Pool;

namespace OCDesign.Samurai
{
    // 扇面在出波时贴地并锁定。渲染和受击查询使用同一组可通行地面格及波前距离。
    internal sealed class SamuraiStrikeWave
    {
        const int Sides = 24, Rings = 20, Columns = Sides + 1;
        const int CrestStepsPerRing = 8;
        const float CrestHalfWidth = .22f, VisualTail = 3.45f;
        static readonly int FrontId = Shader.PropertyToID("_WaveFront");
        static readonly int HalfCellsId = Shader.PropertyToID("_WaveHalfCells");
        static readonly int SectorId = Shader.PropertyToID("_StrikeSector");
        static readonly int WakeCellsId = Shader.PropertyToID("_WakeCells");
        // 三个棱角围成不对称截面，两端分别收口。
        static readonly int[] SplinterTriangles = { 0, 2, 1, 0, 3, 2, 0, 1, 3, 4, 1, 2, 4, 2, 3, 4, 3, 1 };
        readonly SamuraiActionDefinition action;
        readonly PhysicsScene physics;
        readonly Quaternion facing;
        readonly RaycastHit[] hits = new RaycastHit[24];
        readonly Vector3[] surface = new Vector3[(Rings + 1) * Columns];
        readonly bool[] floor = new bool[(Rings + 1) * Columns];
        readonly float[] reach = new float[Columns];
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        Collider[] candidates = new Collider[32];
        Mesh mesh;
        MeshRenderer renderer;
        float lastFront;
        public Vector3 Origin { get; private set; }

        SamuraiStrikeWave(SamuraiActionDefinition action, PhysicsScene physics, Quaternion facing)
        {
            this.action = action;
            this.physics = physics;
            this.facing = facing;
            lastFront = action.groundWaveRadii.x;
            // 分段按弧长定密度，使宽扫与窄劈的刻度在相同视距下接近等大。
            float halfAngle = action.groundWaveHalfAngle * Mathf.Deg2Rad;
            properties.SetVector(SectorId, new Vector4(action.groundWaveRadii.x, action.groundWaveRadii.y, halfAngle, 0f));
            properties.SetFloat(HalfCellsId, Mathf.Max(2, Mathf.RoundToInt(
                action.groundWaveRadii.y * halfAngle / .95f)));
        }

        public static SamuraiStrikeWave Launch(SamuraiActionDefinition action, Transform owner, Vector3 origin,
            Quaternion facing, int obstacleMask, IWeaponTrailFilter filter)
        {
            if (action.groundWaveRadii.x < 0 || action.groundWaveRadii.y <= action.groundWaveRadii.x ||
                action.groundWaveHalfAngle <= 0 || action.groundWaveSpeed <= 0) return null;
            var scene = owner.gameObject.scene;
            var wave = new SamuraiStrikeWave(action, scene.GetPhysicsScene(), facing);
            if (!wave.TryFloor(origin, obstacleMask, filter, out var foot)) return null;
            wave.Origin = foot;
            wave.BuildSurface(scene, owner.gameObject.layer, obstacleMask, filter);
            return wave;
        }

        bool TryFloor(Vector3 expected, int mask, IWeaponTrailFilter filter, out Vector3 point)
        {
            int count = physics.Raycast(expected + Vector3.up * .62f, Vector3.down, hits, 1.24f, mask, QueryTriggerInteraction.Ignore);
            point = default;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.normal.y < .58f || hit.distance >= nearest || !filter.IsEnvironment(hit.collider)) continue;
                nearest = hit.distance;
                point = hit.point;
            }
            return nearest < float.PositiveInfinity;
        }

        bool Blocked(Vector3 from, Vector3 to, int mask, IWeaponTrailFilter filter)
        {
            var delta = to - from;
            int count = physics.Raycast(from + Vector3.up * .27f, delta.normalized, hits, delta.magnitude, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (filter.IsEnvironment(hits[i].collider)) return true;
            return false;
        }

        void BuildSurface(Scene scene, int layer, int mask, IWeaponTrailFilter filter)
        {
            var uv = new Vector2[surface.Length];
            using var indexPool = Pool.ListPool<int>.Get(out var triangles);
            for (int side = 0; side <= Sides; side++)
            {
                float u = 2f * side / Sides - 1f;
                Vector3 direction = Quaternion.Euler(0, u * action.groundWaveHalfAngle, 0) * Vector3.forward;
                floor[side] = true;
                uv[side] = new Vector2(u, 0f);
                Vector3 previous = Origin;
                for (int ring = 1; ring <= Rings; ring++)
                {
                    float radius = action.groundWaveRadii.y * ring / Rings;
                    int index = ring * Columns + side;
                    var expected = Origin + facing * (direction * radius);
                    expected.y = previous.y;
                    if (!TryFloor(expected, mask, filter, out var next) || Blocked(previous, next, mask, filter)) break;
                    floor[index] = true;
                    reach[side] = radius;
                    surface[index] = direction * radius + Vector3.up * (next.y - Origin.y);
                    uv[index] = new Vector2(u, radius);
                    previous = next;
                    if (side == 0 || !floor[index - 1]) continue;
                    int inner = index - Columns;
                    triangles.Add(inner - 1); triangles.Add(index - 1); triangles.Add(index);
                    triangles.Add(inner - 1); triangles.Add(index); triangles.Add(inner);
                }
            }

            var go = new GameObject("Strike ground wave", typeof(MeshFilter), typeof(MeshRenderer))
                { hideFlags = HideFlags.DontSave, layer = layer };
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.SetPositionAndRotation(Origin + Vector3.up * .055f, facing);
            mesh = new Mesh { name = "Strike wave floor", hideFlags = HideFlags.DontSave };
            using var vertexPool = Pool.ListPool<Vector3>.Get(out var vertices);
            using var uvPool = Pool.ListPool<Vector2>.Get(out var coords);
            using var partPool = Pool.ListPool<Vector4>.Get(out var parts);
            vertices.AddRange(surface);
            coords.AddRange(uv);
            for (int i = 0; i < surface.Length; i++) parts.Add(Vector4.zero);
            AddCrestSurface(vertices, coords, parts, triangles);
            AddDigitalFragments(vertices, coords, parts, triangles);
            AddImpactBursts(vertices, coords, parts, triangles);
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, coords);
            mesh.SetUVs(1, parts);
            mesh.SetTriangles(triangles, 0);
            var bounds = mesh.bounds;
            // 覆盖着色器抬起的波峰和碎片。
            bounds.Expand(new Vector3(2f, 5.0f, 2f));
            mesh.bounds = bounds;
            mesh.UploadMeshData(true);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = action.groundWaveMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        void AddCrestSurface(List<Vector3> vertices, List<Vector2> uv, List<Vector4> parts, List<int> triangles)
        {
            // 截面随地形倾斜，向前翻起的棱面只占用已采样的可行走地面。
            int first = vertices.Count;
            int rows = Rings * CrestStepsPerRing;
            float ringDepth = action.groundWaveRadii.y / Rings;
            for (int row = 0; row <= rows; row++)
            {
                int ring = Mathf.Min(row / CrestStepsPerRing, Rings - 1);
                float along = (row - ring * CrestStepsPerRing) / (float)CrestStepsPerRing;
                float radius = action.groundWaveRadii.y * row / rows;
                for (int col = 0; col < Columns; col++)
                {
                    int a = ring * Columns + col;
                    vertices.Add(Vector3.Lerp(surface[a], surface[a + Columns], along));
                    uv.Add(new Vector2(2f * col / Sides - 1f, radius));
                    float end = Mathf.Min(reach[col], Mathf.Min(reach[Mathf.Max(0, col - 1)], reach[Mathf.Min(Sides, col + 1)]));
                    float slope = (surface[a + Columns].y - surface[a].y) / ringDepth;
                    parts.Add(new Vector4(Mathf.Max(0f, end - radius), 1f, -1f, slope));
                }
            }

            for (int ring = 0; ring < Rings; ring++)
            for (int col = 0; col < Sides; col++)
            {
                int outer = (ring + 1) * Columns + col;
                if (!floor[outer] || !floor[outer + 1]) continue;
                bool leftEdge = col == 0 || !floor[outer - 1];
                bool rightEdge = col == Sides - 1 || !floor[outer + 2];
                int a = first + ring * CrestStepsPerRing * Columns + col;
                for (int step = 0; step < CrestStepsPerRing; step++, a += Columns)
                {
                    int b = a + Columns;
                    triangles.Add(a); triangles.Add(b); triangles.Add(b + 1);
                    triangles.Add(a); triangles.Add(b + 1); triangles.Add(a + 1);
                    if (leftEdge) CloseEdge(a, b, -2f);
                    if (rightEdge) CloseEdge(b + 1, a + 1, -2f);
                }
                // 墙、断崖和最大射程处都以实际可行走格的边界收口。
                if (ring == Rings - 1 || !floor[outer + Columns] || !floor[outer + Columns + 1])
                    CloseEdge(a, a + 1, -3f);
            }

            void CloseEdge(int from, int to, float kind)
            {
                int start = vertices.Count;
                for (int i = 0; i < 4; i++)
                {
                    int source = (i & 1) == 0 ? from : to;
                    vertices.Add(vertices[source]);
                    uv.Add(uv[source]);
                    var part = parts[source];
                    part.y = i < 2 ? 0f : 1f;
                    part.z = kind;
                    parts.Add(part);
                }
                triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 3);
                triangles.Add(start); triangles.Add(start + 3); triangles.Add(start + 2);
            }
        }

        // 飞屑的出生点落在实际地面格内，交错的格号与着色器 WakeGrid 对齐。
        void AddDigitalFragments(List<Vector3> vertices, List<Vector2> uv, List<Vector4> parts, List<int> triangles)
        {
            float range = action.groundWaveRadii.y;
            float halfAngle = action.groundWaveHalfAngle * Mathf.Deg2Rad;
            int cols = Mathf.Clamp(Mathf.RoundToInt(2f * range * halfAngle / .36f), 4, 56);
            int rows = Mathf.Clamp(Mathf.CeilToInt(range / .32f), 4, 48);
            properties.SetVector(WakeCellsId, new Vector4(cols, rows / range, VisualTail, Sides));
            for (int row = 0; row < rows; row++)
            {
                float stagger = Mathf.Repeat(row * .618034f, 1f);
                for (int col = 0; col <= cols; col++)
                {
                    float anchorX = .27f + .46f * Mathf.Repeat(col * .56984f + row * .75488f + .17f, 1f);
                    float anchorY = .27f + .46f * Mathf.Repeat(col * .43858f + row * .32719f + .29f, 1f);
                    float u = (col + anchorX - stagger) / cols;
                    float radius = (row + anchorY) * range / rows;
                    if (u <= 0f || u >= 1f || radius < action.groundWaveRadii.x) continue;
                    float sector = u * Sides, radial = radius * Rings / range;
                    int side = (int)sector, ring = (int)radial;
                    int a = ring * Columns + side, b = a + Columns;
                    if (!floor[b] || !floor[b + 1]) continue;
                    Vector3 inner = Vector3.Lerp(surface[a], surface[a + 1], sector - side);
                    Vector3 outer = Vector3.Lerp(surface[b], surface[b + 1], sector - side);
                    Vector3 center = Vector3.Lerp(inner, outer, radial - ring);
                    float space = Mathf.Min(reach[side], reach[side + 1]) - radius;
                    float slope = (outer.y - inner.y) * Rings / range;
                    var sample = new Vector2(u * 2f - 1f, radius);
                    int pieces = (col + 2 * row) % 3 == 0 ? 2 : 1;
                    for (int piece = 0; piece < pieces; piece++)
                    {
                        int first = vertices.Count;
                        // 整数部分为碎片种类，小数部分是可用的前向距离（米）。
                        float kind = 1f + piece + Mathf.Clamp(space, 0f, .98f);
                        for (int corner = 0; corner < 4; corner++)
                        {
                            vertices.Add(center);
                            uv.Add(sample);
                            parts.Add(new Vector4((corner & 1) == 0 ? -1f : 1f, corner < 2 ? -1f : 1f, kind, slope));
                        }
                        triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 1);
                        triangles.Add(first + 1); triangles.Add(first + 2); triangles.Add(first + 3);
                    }

                    // 落锤点同时迸开一簇棱片；沿途每四列、三行选一个错位落点。
                    bool atImpact = radius - action.groundWaveRadii.x < .43f && Mathf.Abs(sample.x) * radius * halfAngle < .58f;
                    int groupX = col / 4, groupY = row / 3;
                    int slot = (groupX * 7 + groupY * 17 + groupX * groupY * 3) % 12;
                    if (atImpact ? (col + row) % 2 != 0 : col % 4 + row % 3 * 4 != slot) continue;
                    int start = vertices.Count;
                    float splinter = (atImpact ? 4f : 3f) + Mathf.Clamp(space, 0f, .98f);
                    for (int corner = 0; corner < 5; corner++)
                    {
                        vertices.Add(center);
                        uv.Add(sample);
                        parts.Add(new Vector4(corner, 0f, splinter, slope));
                    }
                    foreach (int index in SplinterTriangles) triangles.Add(start + index);
                }
            }
        }

        // 每个爆点固定在地上，只有波前经过才会亮起、扬尘。全部使用同一个网格和时钟。
        void AddImpactBursts(List<Vector3> vertices, List<Vector2> uv, List<Vector4> parts, List<int> triangles)
        {
            float start = action.groundWaveRadii.x, range = action.groundWaveRadii.y;
            float halfAngle = action.groundWaveHalfAngle * Mathf.Deg2Rad;
            AddSite(0f, start, true, .17f);
            int band = 0;
            for (float radial = start + 1.80f; radial < range; radial += 2.12f)
            {
                int sites = Mathf.Clamp(Mathf.RoundToInt(radial * 2f * halfAngle / 3.1f), 1, 4);
                for (int lane = 0; lane < sites; lane++)
                {
                    float seed = Mathf.Repeat(.31f + band * .618f + lane * .414f, 1f);
                    float side = 2f * (lane + .32f + .36f * seed) / sites - 1f;
                    AddSite(side, radial + (seed - .5f) * .64f, false, seed);
                }
                band++;
            }

            void AddSite(float side, float radius, bool initial, float seed)
            {
                if (radius <= 0f || radius >= range || !HeightAt(side * action.groundWaveHalfAngle, radius, out float height)) return;
                float angle = side * halfAngle;
                var center = new Vector3(Mathf.Sin(angle) * radius, height, Mathf.Cos(angle) * radius);
                float room = Mathf.Min(initial ? 1.45f : .91f, radius * Mathf.Sin((1f - Mathf.Abs(side)) * halfAngle));
                // 尘团的整个水平投影都要落在扇面内。临墙和断崖时按地面采样压窄。
                float spreadAngle = Mathf.Asin(Mathf.Clamp01(room / radius));
                int left = Mathf.FloorToInt(Mathf.InverseLerp(-halfAngle, halfAngle, angle - spreadAngle) * Sides);
                int right = Mathf.CeilToInt(Mathf.InverseLerp(-halfAngle, halfAngle, angle + spreadAngle) * Sides);
                for (int i = left; i <= right; i++) room = Mathf.Min(room, reach[i] - radius);
                if (room < .12f) return;
                var sample = new Vector2(side, radius);
                int lobes = initial ? 5 : 3;
                for (int i = 0; i < lobes; i++)
                    AddQuad(center, sample, (initial ? 6f : 5f) + Mathf.Repeat(seed + (float)i / lobes, 1f) * .99f, room);
                AddQuad(center, sample, (initial ? 8f : 7f) + seed * .99f, room);
            }

            void AddQuad(Vector3 center, Vector2 sample, float kind, float room)
            {
                int startIndex = vertices.Count;
                for (int corner = 0; corner < 4; corner++)
                {
                    vertices.Add(center);
                    uv.Add(sample);
                    parts.Add(new Vector4((corner & 1) == 0 ? -1f : 1f, corner < 2 ? -1f : 1f, kind, room));
                }
                triangles.Add(startIndex); triangles.Add(startIndex + 2); triangles.Add(startIndex + 1);
                triangles.Add(startIndex + 1); triangles.Add(startIndex + 2); triangles.Add(startIndex + 3);
            }
        }

        public void Sample(float phase, int hitMask, IWeaponTrailFilter filter, List<WeaponTrailContact> contacts)
        {
            if (!renderer || !renderer.enabled) return;
            float front = action.groundWaveRadii.x + (phase - action.groundWavePhase) * action.Duration * action.groundWaveSpeed;
            properties.SetFloat(FrontId, front);
            renderer.SetPropertyBlock(properties);
            float range = action.groundWaveRadii.y;
            if (lastFront <= range + CrestHalfWidth)
            {
                float near = Mathf.Max(0, lastFront - CrestHalfWidth);
                float far = Mathf.Min(range, front + CrestHalfWidth);
                if (near <= far) Collect(near, far, hitMask, filter, contacts);
            }
            lastFront = front;
            renderer.enabled = front < range + VisualTail;
        }

        void Collect(float near, float far, int mask, IWeaponTrailFilter filter, List<WeaponTrailContact> contacts)
        {
            int count;
            while ((count = physics.OverlapSphere(Origin, far + 2f, candidates, mask, QueryTriggerInteraction.Collide)) == candidates.Length)
                Array.Resize(ref candidates, candidates.Length * 2);
            for (int i = 0; i < count; i++)
            {
                var collider = candidates[i];
                if (!filter.IsTarget(collider)) continue;
                var local = Quaternion.Inverse(facing) * (collider.bounds.center - Origin);
                float half = action.groundWaveHalfAngle;
                float angle = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -half, half);
                Vector3 axis = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                float radius = Mathf.Clamp(Vector3.Dot(local, axis), near, far);
                if (!HeightAt(angle, radius, out float height)) continue;
                Vector3 foot = Origin + facing * (axis * radius) + Vector3.up * height;
                Vector3 seed = foot + Vector3.up * Mathf.Clamp(collider.bounds.center.y - foot.y, .04f, .85f);
                Vector3 point = collider.ClosestPoint(seed);
                if ((point - seed).sqrMagnitude > .0025f) continue;
                contacts.Add(new WeaponTrailContact { Collider = collider, Point = point, BladeBase = foot + Vector3.up * .35f,
                    Time = Mathf.InverseLerp(near, far, radius), Motion = facing * axis, HasMotion = true });
            }
            contacts.Sort((a, b) => a.Time.CompareTo(b.Time));
        }

        bool HeightAt(float angle, float radius, out float height)
        {
            float col = Mathf.InverseLerp(-action.groundWaveHalfAngle, action.groundWaveHalfAngle, angle) * Sides;
            float row = Mathf.Clamp01(radius / action.groundWaveRadii.y) * Rings;
            int c = Mathf.Min((int)col, Sides - 1), r = Mathf.Min((int)row, Rings - 1);
            int a = r * Columns + c, b = a + Columns;
            float u = col - c, v = row - r;
            height = Mathf.Lerp(Mathf.Lerp(surface[a].y, surface[a + 1].y, u),
                Mathf.Lerp(surface[b].y, surface[b + 1].y, u), v);
            return floor[b] && floor[b + 1];
        }

        public void Dispose()
        {
            if (renderer) { renderer.enabled = false; CoreUtils.Destroy(renderer.gameObject); }
            CoreUtils.Destroy(mesh);
        }
    }
}
