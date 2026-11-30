using UnityEngine;

namespace OCDesign.Samurai
{
    /// <summary>第三人称环绕相机；输入由玩家输入组件提供，环境避障忽略所有战斗角色及其子碰撞体。</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class SamuraiOrbitCamera : MonoBehaviour
    {
        public Transform target;
        public SamuraiPlayerInput input;
        public SamuraiTargetLock targetLock;
        public Vector3 targetOffset = new Vector3(0f, 1.15f, 0f);
        [Tooltip("沿镜头右方和上方平移的距离（米）。正值让角色偏向画面左下。")]
        public Vector2 framingOffset;
        [Min(0.2f)] public float distance = 4.5f;
        public Vector2 distanceLimits = new Vector2(1.8f, 7f);
        public Vector2 pitchLimits = new Vector2(8f, 68f);
        public float initialYaw;
        public float initialPitch = 24f;
        [Min(0.001f)] public float sensitivity = 0.12f;
        [Min(0f)] public float scrollSensitivity = 0.0035f;
        [Min(0f)] public float followSmoothTime = 0.055f;
        [Min(0f)] public float distanceSmoothTime = 0.12f;
        [Min(0f)] public float lockRotationSmoothTime = 0.14f;
        [Header("普通体型目标锁定取景")]
        [Tooltip("普通体型目标的最低锁定俯角；抬高视线，避免目标被主角斗笠和身体挡住。出生和复位镜头仍使用 initialPitch。")]
        [Range(8f, 68f)] public float humanTargetLockPitch = 20f;
        [Tooltip("普通体型目标的锁定侧偏角；负值让主角偏画面左侧。沿用锁定旋转平滑，不改变角色朝向。")]
        [Range(-30f, 30f)] public float humanTargetLockYawOffset = 0f;
        [Tooltip("按角色胶囊的世界高度取景：低于 X 完整应用，高于 Y 保留原锁定视角；中间平滑过渡。")]
        public Vector2 humanTargetLockHeightRange = new Vector2(2f, 3f);
        [Header("中架势冬月位移镜头")]
        public bool middleFrostMoonLagEnabled = true;
        [Tooltip("仅中冬月快速位移时，镜头暂留在移动前的位置；不会改动角色运动。")]
        [Range(0f, 1f)] public float middleFrostMoonLagStrength = .9f;
        [Min(0f)] public float middleFrostMoonMaxLag = 1.35f;
        [Min(.01f)] public float middleFrostMoonLagSeconds = .18f;
        [Min(.01f)] public float middleFrostMoonCatchUpSeconds = .10f;
        [Min(.01f)] public float middleFrostMoonMinSpeed = 1.3f;
        [Min(0.01f)] public float collisionRadius = 0.22f;
        [Min(0.01f)] public float collisionPadding = 0.07f;
        [Tooltip("环境碰撞层；触发器、跟随角色及所有战斗角色（含子碰撞体）自动忽略，不受锁定或生死状态影响。")]
        public LayerMask obstacleMask = ~0;
        [Tooltip("渐隐挡住玩家视线的已配置建筑构件，同时显示角色和周围场景。")]
        public bool softenPlayerOcclusion = true;

        private const float FlightFootMargin = .12f;
        private readonly RaycastHit[] collisionHits = new RaycastHit[48];
        private SamuraiCameraOcclusion occlusion;
        private Camera view;
        private Vector3 pivot;
        private Vector3 pivotVelocity;
        private float yaw;
        private float pitch;
        private float currentDistance;
        private float distanceVelocity;
        private float yawVelocity;
        private float pitchVelocity;
        private float framingDistance;
        private float airbornePlayerFraming;
        private float flightViewLift;
        public float FlightViewLift => flightViewLift;
        private bool initialized;
        private Transform followedTarget;
        private SamuraiCombatant followedActor;
        private Vector3 previousTargetPosition;
        private Vector3 frostMoonLag;

        /// <summary>碰撞与锁定求值后的无震屏姿态；表现组件只能在此结果上添加旋转。</summary>
        public Quaternion UnshakenRotation { get; private set; } = Quaternion.identity;
        public Vector3 UnshakenPosition { get; private set; }
        public bool HasSolvedPose { get; private set; }
        /// <summary>额外水平取景滞后；不含原有普通跟随平滑，不移动相机之外的对象。</summary>
        public Vector3 FrostMoonLagOffset => frostMoonLag;
        public bool IsMiddleFrostMoonLagActive { get; private set; }
        public event System.Action ViewReset;

        public void Configure(Transform followTarget, SamuraiPlayerInput playerInput = null, SamuraiTargetLock lockComponent = null)
        {
            target = followTarget;
            input = playerInput;
            targetLock = lockComponent != null ? lockComponent : playerInput != null ? playerInput.targetLock :
                target != null ? target.GetComponent<SamuraiTargetLock>() : null;
            ResetView();
        }

        private void OnEnable()
        {
            view = GetComponent<Camera>();
            if (Application.isPlaying)
                occlusion = new SamuraiCameraOcclusion(this);
            ResetView();
        }

        private void OnDisable()
        {
            occlusion?.Dispose();
            occlusion = null;
            ViewReset?.Invoke();
            HasSolvedPose = false;
            initialized = false;
            BindFollowTarget(null);
            ClearFrostMoonLag();
        }

        /// <summary>鼠标位移是本帧像素，不再乘 deltaTime；未捕获鼠标时不转镜头。</summary>
        public void ApplyLook(Vector2 pixels, float scroll)
        {
            if (!isActiveAndEnabled || target == null || (input != null && !input.HasCursorCapture)) return;
            if (!initialized) ResetView();
            if (BackstabFramingTarget == null && (targetLock == null || !targetLock.IsLocked))
            {
                yaw = Mathf.Repeat(yaw + pixels.x * sensitivity + 180f, 360f) - 180f;
                pitch = Mathf.Clamp(pitch - pixels.y * sensitivity, pitchLimits.x, pitchLimits.y);
                yawVelocity = pitchVelocity = 0f;
            }
            distance = Mathf.Clamp(distance - scroll * scrollSensitivity, distanceLimits.x, distanceLimits.y);
        }

        /// <summary>角色复位或传送后清理相机跟随惯性。</summary>
        public void ResetView() => ResetView(target ? target.eulerAngles.y + initialYaw : 0f, initialPitch);

        internal void ResetView(float heading, float elevation)
        {
            ViewReset?.Invoke();
            HasSolvedPose = false;
            BindFollowTarget(target);
            ClearFrostMoonLag();
            initialized = target != null;
            pivotVelocity = Vector3.zero;
            airbornePlayerFraming = flightViewLift = 0f;
            distanceVelocity = 0f;
            yawVelocity = pitchVelocity = 0f;
            if (!initialized) return;
            previousTargetPosition = target.position;
            pivot = target.position + targetOffset;
            yaw = heading;
            pitch = Mathf.Clamp(elevation, pitchLimits.x, pitchLimits.y);
            currentDistance = distance;
            framingDistance = distance;
            PlaceCamera(0f);
        }

        private void LateUpdate() => TickCamera(Time.deltaTime);

        /// <summary>实际LateUpdate与暂停Play检查共用同一求解；deltaTime为游戏时间。</summary>
        public void TickCamera(float deltaTime)
        {
            if (target == null)
            {
                BindFollowTarget(null);
                ClearFrostMoonLag();
                HasSolvedPose = initialized = false;
                return;
            }
            if (!initialized || followedTarget != target) ResetView();
            if (deltaTime <= 0f || Time.timeScale <= 0f) return;
            bool middleFrostMoon = IsMiddleFrostMoon();
            // 只冻结冬月特殊镜头；其他动作仍沿用原有跟随行为。
            if (followedActor != null && followedActor.IsHitStopped
                && (middleFrostMoon || frostMoonLag.sqrMagnitude > .000001f)) return;
            Vector3 targetDelta = target.position - previousTargetPosition;
            previousTargetPosition = target.position;
            if (targetDelta.sqrMagnitude > 25f) { ResetView(); return; }
            Vector3 destination = target.position + targetOffset;
            framingDistance = distance;
            // A paired backstab frames both actors even without a user lock, and keeps its
            // receiver through the lethal contact until the complete reaction has played.
            var framingTarget = BackstabFramingTarget;
            if (framingTarget == null && targetLock != null) framingTarget = targetLock.CurrentTarget;
            var strike = framingTarget != null && framingTarget.IsAttacking ? framingTarget.Actions.ActiveAction : null;
            float phase = strike != null ? framingTarget.StateNormalizedTime : 0f;
            float lift = strike != null ? strike.FlightHeight(phase) : 0f;
            bool aerialWindup = strike != null && strike.rootMotionHeight != null && strike.rootMotionHeight.length > 0
                && (phase < strike.WindupEnd || lift > 0f);
            airbornePlayerFraming = Mathf.MoveTowards(airbornePlayerFraming, aerialWindup ? 1f : 0f, deltaTime / .35f);
            flightViewLift = Mathf.MoveTowards(flightViewLift, lift, (lift > flightViewLift ? 22f : 10f) * deltaTime);
            if (framingTarget != null)
            {
                float humanFraming = HumanTargetFramingWeight(framingTarget);
                Vector3 targetPoint = SamuraiTargetLock.AimPoint(framingTarget);
                // 起跳前把支点和镜距平滑交还给玩家。空中才锁定时，也只用鬼将地面的高度过渡。
                targetPoint.y -= lift;
                Vector3 direction = targetPoint - destination;
                Vector3 planar = new Vector3(direction.x, 0f, direction.z);
                float targetWeight = .5f * Mathf.SmoothStep(1f, 0f, airbornePlayerFraming);
                destination = Vector3.Lerp(destination, targetPoint, targetWeight);
                if (planar.sqrMagnitude > 0.0025f)
                {
                    float desiredYaw = Mathf.Atan2(planar.x, planar.z) * Mathf.Rad2Deg
                        + humanTargetLockYawOffset * humanFraming;
                    yaw = lockRotationSmoothTime <= 0f ? desiredYaw : Mathf.SmoothDampAngle(yaw, desiredYaw,
                        ref yawVelocity, lockRotationSmoothTime, Mathf.Infinity, deltaTime);
                }
                float desiredPitch = Mathf.Clamp(Mathf.Lerp(initialPitch,
                    Mathf.Max(initialPitch, humanTargetLockPitch), humanFraming), pitchLimits.x, pitchLimits.y);
                pitch = lockRotationSmoothTime <= 0f ? desiredPitch : Mathf.SmoothDampAngle(pitch, desiredPitch,
                    ref pitchVelocity, lockRotationSmoothTime, Mathf.Infinity, deltaTime);
                framingDistance += planar.magnitude * targetWeight;
            }
            else { yawVelocity = pitchVelocity = 0f; }
            UpdateFrostMoonLag(targetDelta, middleFrostMoon, deltaTime);
            destination += frostMoonLag;
            // 大幅传送时直接对齐，避免平滑轨迹从墙或地板内穿过。
            if (Vector3.SqrMagnitude(destination - pivot) > 25f || followSmoothTime <= 0f)
            {
                pivot = destination;
                pivotVelocity = Vector3.zero;
            }
            else pivot = Vector3.SmoothDamp(pivot, destination, ref pivotVelocity,
                followSmoothTime, Mathf.Infinity, deltaTime);
            PlaceCamera(deltaTime);
        }

        private SamuraiCombatant BackstabFramingTarget => followedActor != null && followedActor.IsBackstabbing
            ? followedActor.ActiveBackstabTarget : null;

        internal float FlightFieldOfViewOffset(float baseFieldOfView)
        {
            float usualOffset = Mathf.Min(11f, flightViewLift * 3f);
            var foe = targetLock != null ? targetLock.CurrentTarget : null;
            if (flightViewLift <= 0f || foe == null || foe.Motor == null) return usualOffset;

            // 贴墙或近距离锁定时，按脚下到鬼将头顶的夹角适量放宽视野。
            var motor = foe.Motor;
            Vector3 top = motor.transform.TransformPoint(motor.center + Vector3.up * (motor.height * .5f));
            Quaternion toView = Quaternion.Inverse(UnshakenRotation);
            Vector3 feet = toView * (target.position - UnshakenPosition);
            Vector3 crown = toView * (top - UnshakenPosition);
            float span = Mathf.Atan2(crown.y, crown.z) - Mathf.Atan2(feet.y, feet.z);
            float halfSpan = Mathf.Clamp(span * .5f, 0f, Mathf.PI * .45f);
            float neededFov = 2f * Mathf.Atan(Mathf.Tan(halfSpan) / (1f - 2f * FlightFootMargin)) * Mathf.Rad2Deg;
            return Mathf.Clamp(neededFov - baseFieldOfView, usualOffset, Mathf.Min(40f, 11.5f * flightViewLift));
        }

        private float HumanTargetFramingWeight(SamuraiCombatant lockedActor)
        {
            // 胶囊高度不随持刀、攻击或伏地姿势变化，避免取景在动作中抖动。
            // 没有胶囊的逻辑目标保留原取景；大型角色（如 Elite1）权重为零。
            if (lockedActor.Motor == null) return 0f;
            float height = lockedActor.Motor.height * Mathf.Abs(lockedActor.Motor.transform.lossyScale.y);
            float fullHeight = Mathf.Max(.1f, humanTargetLockHeightRange.x);
            float originalHeight = Mathf.Max(fullHeight + .01f, humanTargetLockHeightRange.y);
            float weight = 1f - Mathf.InverseLerp(fullHeight, originalHeight, height);
            return Mathf.SmoothStep(0f, 1f, weight);
        }

        private bool IsMiddleFrostMoon()
        {
            if (!middleFrostMoonLagEnabled || followedActor == null || !followedActor.IsFrostMoonAttack) return false;
            var stances = followedActor.Profile != null ? followedActor.Profile.stances : null;
            return stances != null && stances.Length > 1 && stances[1] != null
                && stances[1].frostMoon != null && followedActor.Actions.ActiveAction == stances[1].frostMoon;
        }

        private void UpdateFrostMoonLag(Vector3 delta, bool active, float deltaTime)
        {
            delta.y = 0f;
            IsMiddleFrostMoonLagActive = active;
            float seconds = active ? middleFrostMoonLagSeconds : middleFrostMoonCatchUpSeconds;
            frostMoonLag *= Mathf.Exp(-deltaTime / Mathf.Max(.01f, seconds));
            if (active)
            {
                float speed = delta.magnitude / deltaTime;
                float threshold = Mathf.Max(.01f, middleFrostMoonMinSpeed);
                float weight = Mathf.Clamp01((speed - threshold) / threshold);
                frostMoonLag -= delta * (Mathf.Clamp01(middleFrostMoonLagStrength) * weight);
                frostMoonLag = Vector3.ClampMagnitude(frostMoonLag, Mathf.Max(0f, middleFrostMoonMaxLag));
            }
            if (frostMoonLag.sqrMagnitude < .00000001f) frostMoonLag = Vector3.zero;
        }

        private void ClearFrostMoonLag()
        {
            frostMoonLag = Vector3.zero;
            IsMiddleFrostMoonLagActive = false;
        }

        private void BindFollowTarget(Transform next)
        {
            if (followedActor != null) followedActor.CombatReset -= ResetView;
            followedTarget = next;
            followedActor = next != null ? next.GetComponentInParent<SamuraiCombatant>(true) : null;
            if (followedActor != null && isActiveAndEnabled) followedActor.CombatReset += ResetView;
        }

        private void PlaceCamera(float deltaTime)
        {
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            // 抬头时镜头绕水平支点转动，让栈台和斜坡上的相机保持离地。
            Vector3 backward = pitch < 0f ? Quaternion.Euler(0f, yaw, 0f) * Vector3.back : rotation * Vector3.back;
            if (framingOffset != Vector2.zero)
            {
                Vector3 offset = rotation * new Vector3(framingOffset.x, framingOffset.y, 0f);
                backward = (backward * framingDistance + offset).normalized;
            }
            float safeDistance = framingDistance;
            int count = Physics.SphereCastNonAlloc(pivot, collisionRadius, backward, collisionHits,
                framingDistance + collisionPadding, obstacleMask, QueryTriggerInteraction.Ignore);
            RaycastHit[] hits = collisionHits;
            // 大量角色/子碰撞体填满缓冲时，仍需完整查询才能找到后方的环境障碍。
            if (count == collisionHits.Length)
            {
                hits = Physics.SphereCastAll(pivot, collisionRadius, backward,
                    framingDistance + collisionPadding, obstacleMask, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null || IsIgnoredCollider(hit.collider.transform)) continue;
                safeDistance = Mathf.Min(safeDistance, Mathf.Max(0.05f, hit.distance - collisionPadding));
            }
            // 拉近立即执行；仅向外恢复平滑，避免平滑延迟把镜头留在墙内。
            if (safeDistance < currentDistance || deltaTime <= 0f || distanceSmoothTime <= 0f)
            {
                currentDistance = safeDistance;
                distanceVelocity = 0f;
            }
            else currentDistance = Mathf.SmoothDamp(currentDistance, safeDistance, ref distanceVelocity,
                distanceSmoothTime, Mathf.Infinity, deltaTime);
            UnshakenPosition = pivot + backward * currentDistance;
            UnshakenRotation = FlightRotation(rotation);
            HasSolvedPose = true;
            transform.SetPositionAndRotation(UnshakenPosition, UnshakenRotation);
        }

        private Quaternion FlightRotation(Quaternion rotation)
        {
            if (flightViewLift <= 0f || view == null || view.orthographic) return rotation;
            // 避障只决定镜位。抬头只转动视线，并按玩家脚下到画面底边的余量限制仰角。
            Vector3 feet = Quaternion.Inverse(rotation) * (target.position - UnshakenPosition);
            float footElevation = Mathf.Atan2(feet.y, feet.z);
            float lowerViewAngle = Mathf.Atan((1f - 2f * FlightFootMargin) * Mathf.Tan(view.fieldOfView * .5f * Mathf.Deg2Rad));
            float pitchRoom = Mathf.Max(0f, footElevation + lowerViewAngle);
            float lookUp = Mathf.Atan2(flightViewLift, Mathf.Max(.2f, currentDistance));
            return rotation * Quaternion.AngleAxis(-Mathf.Min(lookUp, pitchRoom) * Mathf.Rad2Deg, Vector3.right);
        }

        internal void RefreshFlightPitch()
        {
            if (!HasSolvedPose || flightViewLift <= 0f || target == null) return;
            UnshakenRotation = FlightRotation(Quaternion.Euler(pitch, yaw, 0f));
            transform.rotation = UnshakenRotation;
        }

        private bool IsIgnoredCollider(Transform other)
        {
            if (other == target || other.IsChildOf(target) || other == transform || other.IsChildOf(transform)) return true;
            Transform locked = targetLock != null && targetLock.CurrentTarget != null ? targetLock.CurrentTarget.transform : null;
            if (locked != null && (other == locked || other.IsChildOf(locked))) return true;
            // 角色碰撞只服务于战斗与移动，任何敌人都不应成为相机的环境障碍。
            // 沿父链识别，覆盖身体、武器和附属碰撞体，禁用的角色组件也仍然适用。
            return other.GetComponentInParent<SamuraiCombatant>(true) != null;
        }

        private void OnValidate()
        {
            distanceLimits.x = Mathf.Max(0.2f, distanceLimits.x);
            distanceLimits.y = Mathf.Max(distanceLimits.x, distanceLimits.y);
            distance = Mathf.Clamp(distance, distanceLimits.x, distanceLimits.y);
            pitchLimits.x = Mathf.Clamp(pitchLimits.x, -60f, 80f);
            pitchLimits.y = Mathf.Clamp(pitchLimits.y, pitchLimits.x, 85f);
            initialPitch = Mathf.Clamp(initialPitch, pitchLimits.x, pitchLimits.y);
            collisionRadius = Mathf.Max(0.01f, collisionRadius);
            collisionPadding = Mathf.Max(0.01f, collisionPadding);
            humanTargetLockPitch = Mathf.Clamp(humanTargetLockPitch, 8f, 68f);
            humanTargetLockYawOffset = Mathf.Clamp(humanTargetLockYawOffset, -30f, 30f);
            humanTargetLockHeightRange.x = Mathf.Max(.1f, humanTargetLockHeightRange.x);
            humanTargetLockHeightRange.y = Mathf.Max(humanTargetLockHeightRange.x + .01f, humanTargetLockHeightRange.y);
            middleFrostMoonMaxLag = Mathf.Max(0f, middleFrostMoonMaxLag);
            middleFrostMoonLagSeconds = Mathf.Max(.01f, middleFrostMoonLagSeconds);
            middleFrostMoonCatchUpSeconds = Mathf.Max(.01f, middleFrostMoonCatchUpSeconds);
            middleFrostMoonMinSpeed = Mathf.Max(.01f, middleFrostMoonMinSpeed);
        }
    }
}
