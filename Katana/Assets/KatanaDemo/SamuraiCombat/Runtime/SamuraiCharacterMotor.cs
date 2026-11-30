using UnityEngine;
using UnityEngine.SceneManagement;

namespace OCDesign.Samurai
{
    /// <summary>
    /// 只负责角色胶囊的移动、重力和转向。不读取输入设备，也不决定攻击或防御状态。
    /// 生命周期由角色入口管理；所有动作位移仍经过同一个 CharacterController。
    /// </summary>
    public sealed class SamuraiCharacterMotor
    {
        readonly Transform root;
        readonly CharacterController controller;
        readonly SamuraiCombatProfile profile;
        readonly SamuraiBodyCollision bodyCollision;
        Vector3 spawnPosition;
        Quaternion spawnRotation;
        float verticalSpeed;
        float yawVelocity;
        readonly RaycastHit[] environmentHits = new RaycastHit[32];

        public CharacterController Controller => controller;
        public Vector3 Forward => root != null ? root.forward : Vector3.forward;

        public SamuraiCharacterMotor(Transform root, CharacterController controller, SamuraiCombatProfile profile)
        {
            this.root = root;
            this.controller = controller;
            this.profile = profile;
            bodyCollision = new SamuraiBodyCollision(controller);
            CaptureSpawn();
        }

        public void CaptureSpawn()
        {
            if (root == null) return;
            spawnPosition = root.position;
            spawnRotation = root.rotation;
        }

        public void ResetPose()
        {
            verticalSpeed = 0f;
            StopTurning();
            if (root == null) return;
            bool wasEnabled = controller != null && controller.enabled;
            if (wasEnabled) controller.enabled = false;
            root.SetPositionAndRotation(spawnPosition, spawnRotation);
            if (wasEnabled) controller.enabled = true;
        }

        public void StopTurning() => yawVelocity = 0f;

        public void FaceDirection(Vector3 direction, float deltaTime)
        {
            direction.y = 0f;
            if (profile == null || root == null || deltaTime <= 0f) return;
            if (direction.sqrMagnitude < .0001f || profile.turnSpeed <= 0f) { StopTurning(); return; }
            Quaternion target = Quaternion.LookRotation(direction);
            if (profile.turnSmoothTime <= 0f)
            {
                root.rotation = Quaternion.RotateTowards(root.rotation, target, profile.turnSpeed * deltaTime);
                return;
            }
            float yaw = root.eulerAngles.y;
            float targetYaw = target.eulerAngles.y;
            // Keep the damper's speed limit consistent at low frame rates. Only write the transform once.
            int steps = Mathf.Clamp(Mathf.CeilToInt(deltaTime * 120f), 1, 12);
            float step = deltaTime / steps;
            for (int i = 0; i < steps; i++)
                yaw = Mathf.SmoothDampAngle(yaw, targetYaw, ref yawVelocity, profile.turnSmoothTime, profile.turnSpeed, step);
            root.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        /// <summary>动作开始时锁定出招方向；动作途中不会自动追踪目标。</summary>
        public void TurnForAction(Vector3 direction)
        {
            StopTurning();
            direction.y = 0f;
            if (root != null && direction.sqrMagnitude > 0.001f)
                root.rotation = Quaternion.LookRotation(direction);
        }

        public void Move(Vector3 planarVelocity, float dt)
        {
            if (controller == null || !controller.enabled || profile == null || dt <= 0f) return;
            if (controller.isGrounded && verticalSpeed < 0f) verticalSpeed = -2f;
            verticalSpeed = Mathf.Max(-Mathf.Max(1f, profile.terminalFallSpeed),
                verticalSpeed - profile.gravity * dt);
            CollisionFlags flags = bodyCollision.Move((planarVelocity + Vector3.up * verticalSpeed) * dt);
            if ((flags & CollisionFlags.Above) != 0 && verticalSpeed > 0f) verticalSpeed = 0f;
            if ((flags & CollisionFlags.Below) != 0 && verticalSpeed < 0f) verticalSpeed = -2f;
        }

        /// <summary>敌人死亡后保持胶囊关闭，仅沿竖直方向落到环境；不重新阻挡玩家。</summary>
        public void MoveCorpse(float dt)
        {
            if (controller == null || controller.enabled || profile == null || !profile.disableCollisionOnDeath)
            { Move(Vector3.zero, dt); return; }
            if (root == null || dt <= 0f || float.IsNaN(dt) || float.IsInfinity(dt)) return;
            dt = Mathf.Min(dt, .1f);
            verticalSpeed = Mathf.Max(-Mathf.Max(1f, profile.terminalFallSpeed),
                Mathf.Min(0f, verticalSpeed) - Mathf.Max(0f, profile.gravity) * dt);
            float fall = -verticalSpeed * dt;
            Vector3 origin = root.position + Vector3.up * .2f;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, environmentHits, .22f + fall,
                profile.obstructionMask, QueryTriggerInteraction.Ignore);
            RaycastHit[] hits = environmentHits;
            if (count == environmentHits.Length)
            { hits = Physics.RaycastAll(origin, Vector3.down, .22f + fall, profile.obstructionMask, QueryTriggerInteraction.Ignore); count = hits.Length; }
            float ground = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].collider.GetComponentInParent<SamuraiCombatant>() != null || hits[i].normal.y < .45f) continue;
                ground = Mathf.Max(ground, hits[i].point.y);
            }
            float y = root.position.y - fall;
            if (!float.IsNegativeInfinity(ground) && y <= ground + .001f)
            { y = ground + .001f; verticalSpeed = 0f; }
            var position = root.position; position.y = y; root.position = position;
        }

        /// <summary>按动作进度差计算本次步进，避免帧率改变攻击或闪避的总位移。</summary>
        public void MoveAction(SamuraiActionDefinition action, Vector3 actionDirection,
            float previousNormalized, float currentNormalized, float dt)
        {
            if (dt <= 0f) return;
            float distance = action != null ? action.stepDistance
                * (action.StepFraction(currentNormalized) - action.StepFraction(previousNormalized)) : 0f;
            Move(actionDirection * (Mathf.Max(0f, distance) / dt), dt);
        }

        /// <summary>受击等外部水平位移；不额外推进重力，也不绕过CharacterController碰撞。</summary>
        public void DisplacePlanar(Vector3 displacement)
        {
            if (controller == null || !controller.enabled || !controller.gameObject.activeInHierarchy) return;
            displacement.y = 0f;
            if (displacement.sqrMagnitude > 0f) bodyCollision.Move(displacement);
        }

        public void ApplyRootMotionGravity(SamuraiActionDefinition action, float previous, float current, float dt)
        {
            if (action.FlightHeight(previous) > 0f || action.FlightHeight(current) > 0f)
                verticalSpeed = 0f;
            else
                Move(Vector3.zero, dt);
        }

        public bool HasFlightSpace(SamuraiActionDefinition action, Vector3 direction)
        {
            if (action.rootMotionHeight == null || action.rootMotionHeight.length == 0) return true;
            var peak = new Keyframe();
            foreach (var key in action.rootMotionHeight.keys)
                if (key.value > peak.value) peak = key;
            if (peak.value <= 0f) return true;
            direction.y = 0f;
            var rotation = direction.sqrMagnitude > .001f ? Quaternion.LookRotation(direction) : root.rotation;
            var apex = rotation * action.RootMotionPosition(peak.time / action.RootMotionCurveTimeScale);
            var landing = rotation * action.RootMotionPosition(action.GetDamageWindow(0).y);
            var scene = root.gameObject.scene.GetPhysicsScene();
            var capsule = controller.bounds;
            float radius = Mathf.Min(capsule.extents.x, capsule.extents.z);
            Vector3 top = capsule.center + Vector3.up * (capsule.extents.y - radius);
            Vector3 rise = new Vector3(apex.x, peak.value, apex.z);
            int count = scene.SphereCast(top, radius, rise.normalized, environmentHits, rise.magnitude + .12f,
                profile.obstructionMask, QueryTriggerInteraction.Ignore);
            if (HasEnvironmentHit(count, false)) return false;
            return HasLandingFloor(root.position) && HasLandingFloor(root.position + new Vector3(landing.x, 0f, landing.z));
        }

        internal bool HasLandingFloor(Vector3 position)
        {
            int count = root.gameObject.scene.GetPhysicsScene().Raycast(position + Vector3.up * .65f, Vector3.down, environmentHits, 1.75f,
                profile.obstructionMask, QueryTriggerInteraction.Ignore);
            return HasEnvironmentHit(count, true);
        }

        bool HasEnvironmentHit(int count, bool floor)
        {
            for (int i = 0; i < count; i++)
                if ((!floor || environmentHits[i].normal.y >= .55f) && !environmentHits[i].collider.GetComponentInParent<SamuraiCombatant>())
                    return true;
            return false;
        }

        /// <summary>原动画的水平与腾空位移通过同一个胶囊，包含毫米以下的步进。</summary>
        public void DisplaceRootMotion(Vector3 displacement)
        {
            if (controller == null || !controller.enabled || !controller.gameObject.activeInHierarchy) return;
            float previousMinimum = controller.minMoveDistance;
            try
            {
                if (previousMinimum > 0f) controller.minMoveDistance = 0f;
                if (displacement.sqrMagnitude > 0f) bodyCollision.Move(displacement);
            }
            finally { if (previousMinimum > 0f && controller != null) controller.minMoveDistance = previousMinimum; }
        }

        public static Vector3 MoveDirection(SamuraiInputFrame input, Transform root)
        {
            Vector3 direction = input.moveWorld;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f && root != null)
                direction = root.right * input.move.x + root.forward * input.move.y;
            return Vector3.ClampMagnitude(direction, 1f);
        }

        public static Vector3 FacingDirection(Vector3 preferred, Vector3 fallback)
        {
            preferred.y = 0f;
            return preferred.sqrMagnitude > .0001f ? preferred.normalized : fallback;
        }
    }
}
