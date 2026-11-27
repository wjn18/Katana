using UnityEngine;

namespace OCDesign.Samurai
{
    public enum SamuraiHitSource { Weapon, LeftFoot, RightFoot }
    /// <summary>所有窗口均为源片段归一化时间；可单独减慢首个命中窗之前的动作。</summary>
    [CreateAssetMenu(menuName = "OC Design/Samurai/Action")]
    public sealed class SamuraiActionDefinition : ScriptableObject
    {
        public AnimationClip clip;
        public string stateName = "Light01";
        [Header("招式身份")]
        [Tooltip("显示用名称；留空沿用Animator状态名，不改变状态或资源引用。")]
        public string displayName;
        [Tooltip("明确归类为武技；触发方式（蓄力、冲刺或闪避派生）与武技身份相互独立。")]
        public bool isMartialArt;
        [Header("冬月防御，仅合法冬月派生时生效")]
        [Tooltip("归一化抗打断窗口[start,end)。照常扣血；不能阻止死亡或不可防御攻击。零长度关闭。")]
        public Vector2 frostMoonSuperArmorWindow;
        [Tooltip("归一化起手防御窗口[start,end)。仅挡正面可防御攻击，照常扣精，破防会中断；不赠送F弹反回精。零长度关闭。")]
        public Vector2 frostMoonGuardWindow;
        [Tooltip("此招独有的蓄力准备状态；留空时保持架势待机。原版居合专用Charge，其他动作不借用。")]
        public string chargeStateName;
        [Min(0f)] public float damage = 20f;
        [Min(0f)] public float staminaDamage = 25f;
        [Min(0f)] public float staminaCost = 14f;
        const float MaximumWindupSpeed = 2f;
        [Header("攻击播放速率")]
        [Tooltip("整招的基础播放倍率。动作、根位移和命中窗按同一动画进度推进。")]
        [Range(.1f, 3f)] public float attackSpeed = 1f;
        [Tooltip("首个伤害窗开始前，在基础播放倍率上再乘以此值。")]
        [Range(.1f, MaximumWindupSpeed)] public float attackWindupSpeed = 1f;
        [HideInInspector] public int windupConfigurationVersion;
        [Header("韧性伤害与硬直冲击，独立于生命/精力伤害")]
        [Min(0f)] public float toughnessDamage;
        [Min(0f)] public float impactStrength;
        [Tooltip("可选逐命中窗覆盖；留空沿用本招标量。长度须等于伤害窗口数。")]
        public float[] toughnessDamageByWindow = new float[0];
        public float[] impactStrengthByWindow = new float[0];
        [Tooltip("自身执行本招时的临时硬直抗性；横轴为动作归一化时间，段间/收招回落。")]
        public AnimationCurve staggerResistanceBonus = AnimationCurve.Constant(0f, 1f, 0f);
        [HideInInspector] public int toughnessConfigurationVersion;
        public bool unblockable;
        [Tooltip("接触刀段没有明显横向运动时的防御侧回退；Automatic沿用防御者当前架势。实际横向刀轨优先。")]
        public SamuraiGuardSide guardReactionSide;

        [Header("命中后退，仅实际受伤或破防生效")]
        [Tooltip("目标沿远离攻击来源的水平方向后退；0关闭。位移经角色碰撞体，不穿墙。")]
        [Min(0f)] public float knockbackDistance;
        [Min(.01f)] public float knockbackSeconds = .18f;

        [Header("命中与连段")]
        [Tooltip("玩家实际命中时的径向模糊强度。0关闭，每次出招最多触发一次。")]
        [Range(0f, 1f)] public float hitRadialBlur;
        [Range(0f, 1f)] public float damageStart = 0.22f;
        [Range(0f, 1f)] public float damageEnd = 0.48f;
        [Tooltip("整段动画的归一化时间：X起始、Y结束，秒数=相位×Clip时长。留空沿用Damage Start/End。区域与真实武器轨迹共用此门控；收招误伤应调整本窗。按时间排序且不重叠，每窗对同一目标只命中一次。")]
        public Vector2[] damageWindows = new Vector2[0];
        public SamuraiHitSource hitSource;
        [Tooltip("0沿用角色刀刃半径；脚部攻击使用独立半径。")]
        [Min(0f)] public float hitRadius;
        [Range(0f, 1f)] public float comboInputStart = 0.12f;
        [Range(0f, 1f)] public float comboInputEnd = 0.85f;
        [Range(0f, 1f)] public float comboLink = 0.65f;
        [Tooltip("续连进入此招的混合秒数；负值沿用角色默认。单独起手及其他状态不受影响。")]
        public float comboBlendSeconds = -1f;
        [Tooltip("防御或闪避只能在命中段结束后的此处取消后摇。")]
        [Range(0f, 1f)] public float cancelStart = 0.58f;

        [Header("残心时机，默认使用角色配置")]
        public bool overrideKiPulseTiming;
        [Tooltip("只在覆盖开启时使用；实际开窗不会早于该招的 Cancel Start。")]
        [Range(0f, 1f)] public float kiPulseStart = .58f;
        [Min(.01f)] public float kiPulseGatherSeconds = .45f;
        [Min(0f)] public float kiPulsePerfectSeconds = .15f;

        [Header("近身补偿，距离为0时关闭")]
        [Tooltip("身体中心到目标碰撞体最近表面的距离；只补刀弧内侧。")]
        [Min(0f)] public float closeRangeReach;
        [Range(0f, 90f)] public float closeRangeHalfAngle = 55f;
        [Range(0f, 1f)] public float closeRangeStart = .10f;
        [Range(0f, 1f)] public float closeRangeEnd = .42f;
        [HideInInspector] public int enemyCloseRangeConfigurationVersion;

        [Header("逐命中窗攻击区域")]
        [Tooltip("启用后以独立区域配合真实武器轨迹；替代旧统一近身补偿。关闭区域项或清空数组只保留真实轨迹。")]
        public bool useAttackVolumes;
        [Tooltip("按Damage Windows下标一一对应。区域生效时间为该窗与Frames首尾Phase的交集。真实武器轨迹仍可在该窗内独立命中；要关闭收招伤害请改Damage Windows。")]
        public SamuraiAttackVolume[] attackVolumes = new SamuraiAttackVolume[0];
        [HideInInspector] public int attackVolumeConfigurationVersion;

        [Header("末击地面冲击波")]
        [Tooltip("波头材质。冲击波与末击共用基础伤害和单目标命中次数。")]
        public Material groundWaveMaterial;
        [Tooltip("锤势送出时的动画相位，可早于末击的近身命中窗。")]
        [Range(0f, 1f)] public float groundWavePhase;
        [Tooltip("起浪时相对角色正前方的水平角度（度）。")]
        [Range(-180f, 180f)] public float groundWaveYaw;
        [Tooltip("沿锁定方向传播的起始半径与终止半径（米）。")]
        public Vector2 groundWaveRadii;
        [Range(0f, 90f)] public float groundWaveHalfAngle;
        [Min(0f)] public float groundWaveSpeed;
        [Tooltip("普通格挡挡住波头时承受的生命伤害比例，0.3 表示减伤 70%。")]
        [Range(0f, 1f)] public float groundWaveGuardDamageFraction;

        [Header("胶囊位移")]
        [Tooltip("由原始动画根运动驱动水平位移，经CharacterController碰撞；忽略固定跨步与接近减速。")]
        public bool useRootMotion;
        [Tooltip("原始根骨相对起点的X位移，单位米。玩家横轴为归一化时间；已接入敌人使用动画秒，避免密集键求值失真。")]
        public AnimationCurve rootMotionX = new AnimationCurve();
        [Tooltip("原始根骨相对起点的Z位移，单位米；保留负向回收及完整时间曲线。")]
        public AnimationCurve rootMotionZ = new AnimationCurve();
        [Tooltip("腾空动作的胶囊离地高度（米）。空曲线使用角色重力，横轴与水平根位移一致。")]
        public AnimationCurve rootMotionHeight;
        [Tooltip("可变滞空段的起止动画相位（0～1），应在落锤提示之前结束。")]
        public Vector2 hoverWindow;
        [Tooltip("完成这段滞空姿态的最短、最长游戏秒数。每次出招取一次，零关闭。")]
        public Vector2 hoverSecondsRange;
        [Tooltip("腾空中再次取样目标位置的动画相位。落锤时沿已定轨迹完成修正。")]
        [Range(0f, 1f)] public float landingAimPhase;
        [Tooltip("相对原锤击落点最多可改落几米。零关闭二次定位。")]
        [Min(0f)] public float landingAimDistance;
        [Tooltip("对原根骨水平轨迹统一倍乘，时长不变，位移速度同比变化；不修改源曲线。")]
        [Min(0f)] public float rootMotionDistanceMultiplier = 1f;
        [HideInInspector] public int enemyRootMotionConfigurationVersion;
        [Header("敌人原刀轨采样")]
        [Tooltip("正式身体动画首窗的局部米制武器端点；供AI规划及根运动帧间补采样。实际半径、窗口和伤害仍取原配置。")]
        public SamuraiWeaponRangeFrame[] weaponRangeFrames = new SamuraiWeaponRangeFrame[0];
        [Min(0f)] public float weaponRangeRadius;
        [Min(0f)] public float stepDistance = 0.28f;
        [Range(0f, 1f)] public float stepStart = 0.08f;
        [Range(0f, 1f)] public float stepEnd = 0.40f;
        [Header("武技接近减速，默认关闭")]
        [Tooltip("仅调整胶囊跨步，不改变动画播放速度。默认靠近或接触后减速；推动敌人开启时仅在路径受阻后减速。")]
        public bool approachEnabled;
        [Tooltip("默认是两角色胶囊之间的减速距离，另保留6厘米硬间隙；推动敌人时改为玩家或被推敌人与固定阻挡之间的减速距离。")]
        [Min(0f)] public float approachStopGap = .4f;
        [Min(0f)] public float approachSlowSpeed = .25f;
        [Tooltip("仅在接近位移开启时生效：推动前方敌方胶囊，命中与目标距离不减速；墙体或无法推动的阻挡仍限速。")]
        public bool pushEnemies;
        [Header("仅用于闪避")]
        [Range(0f, 1f)] public float invulnerableStart = 0.10f;
        [Range(0f, 1f)] public float invulnerableEnd = 0.58f;

        public float Duration => clip != null ? Mathf.Max(0.02f, clip.length) : 0.02f;
        public float WindupEnd => Mathf.Clamp01(GetDamageWindow(0).x);
        float WindupSpeed => Mathf.Clamp(attackWindupSpeed, .1f, MaximumWindupSpeed);
        float BaseAttackSpeed => attackSpeed > 0f ? Mathf.Clamp(attackSpeed, .1f, 3f) : 1f;
        public float AttackPlaybackSpeed(float normalized) => BaseAttackSpeed * (normalized < WindupEnd ? WindupSpeed : 1f);
        internal float RollHoverPlaybackSpeed()
        {
            if (!(hoverSecondsRange.x > 0f && hoverSecondsRange.y >= hoverSecondsRange.x) || float.IsInfinity(hoverSecondsRange.y)
                || !(hoverWindow.x >= 0f && hoverWindow.y > hoverWindow.x && hoverWindow.y <= WindupEnd)) return 0f;
            float seconds = UnityEngine.Random.Range(hoverSecondsRange.x, hoverSecondsRange.y);
            return Duration * (hoverWindow.y - hoverWindow.x) / seconds;
        }

        internal float PlaybackSpeedForFrame(float phase, float hoverSpeed, float deltaTime)
        {
            float usualSpeed = AttackPlaybackSpeed(phase);
            if (hoverSpeed <= 0f || phase >= hoverWindow.y) return usualSpeed;
            if (deltaTime <= 0f) return phase >= hoverWindow.x ? hoverSpeed : usualSpeed;

            // 跨越滞空边界的帧，按帧内实际处于滞空段的时间混合速度。
            float clipSeconds = Duration;
            float before = Mathf.Max(0f, hoverWindow.x - phase) * clipSeconds / usualSpeed;
            float remaining = (hoverWindow.y - Mathf.Max(phase, hoverWindow.x)) * clipSeconds / hoverSpeed;
            float inHover = Mathf.Clamp(deltaTime - before, 0f, remaining);
            return Mathf.Lerp(usualSpeed, hoverSpeed, inHover / deltaTime);
        }

        public float PlaybackDuration => Duration * (1f - WindupEnd + WindupEnd / WindupSpeed) / BaseAttackSpeed;
        public int DamageWindowCount => damageWindows != null && damageWindows.Length > 0 ? damageWindows.Length : 1;
        public float ToughnessDamageAt(int index) => toughnessDamageByWindow != null && toughnessDamageByWindow.Length == DamageWindowCount
            ? Mathf.Max(0f, toughnessDamageByWindow[Mathf.Clamp(index, 0, DamageWindowCount - 1)]) : Mathf.Max(0f, toughnessDamage);
        public float ImpactStrengthAt(int index) => impactStrengthByWindow != null && impactStrengthByWindow.Length == DamageWindowCount
            ? Mathf.Max(0f, impactStrengthByWindow[Mathf.Clamp(index, 0, DamageWindowCount - 1)]) : Mathf.Max(0f, impactStrength);
        public float StaggerResistanceAt(float time) => staggerResistanceBonus != null
            ? Mathf.Max(0f, staggerResistanceBonus.Evaluate(Mathf.Clamp01(time))) : 0f;
        public Vector2 GetDamageWindow(int index) => damageWindows != null && damageWindows.Length > 0
            ? damageWindows[index] : new Vector2(damageStart, damageEnd);
        public float DamageEnd
        {
            get
            {
                if (damageWindows == null || damageWindows.Length == 0) return damageEnd;
                float end = 0f;
                foreach (var window in damageWindows) end = Mathf.Max(end, window.y);
                return Mathf.Clamp01(end);
            }
        }
        public float CancelStart => Mathf.Clamp01(Mathf.Max(DamageEnd, cancelStart));
        public float KiPulseStart => overrideKiPulseTiming ? Mathf.Max(CancelStart, Mathf.Clamp01(kiPulseStart)) : CancelStart;
        public bool IsUsable => clip != null && !string.IsNullOrWhiteSpace(stateName);
        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? stateName : displayName;
        public float RootMotionCurveTimeScale => enemyRootMotionConfigurationVersion >= 1 ? Duration : 1f;
        public float FlightHeight(float normalizedTime) => rootMotionHeight != null && rootMotionHeight.length > 0
            ? Mathf.Max(0f, rootMotionHeight.Evaluate(Mathf.Clamp01(normalizedTime) * RootMotionCurveTimeScale)) : 0f;
        public Vector3 RootMotionPosition(float normalizedTime) => new Vector3(
            rootMotionX != null ? rootMotionX.Evaluate(Mathf.Clamp01(normalizedTime) * RootMotionCurveTimeScale) : 0f, 0f,
            rootMotionZ != null ? rootMotionZ.Evaluate(Mathf.Clamp01(normalizedTime) * RootMotionCurveTimeScale) : 0f) *
            (float.IsNaN(rootMotionDistanceMultiplier) || float.IsInfinity(rootMotionDistanceMultiplier)
                ? 1f : Mathf.Max(0f, rootMotionDistanceMultiplier)) + Vector3.up * FlightHeight(normalizedTime);
        public float StepFraction(float normalizedTime)
        {
            float start = Mathf.Clamp01(stepStart);
            float end = Mathf.Clamp(stepEnd, start + 0.001f, 1.001f);
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, normalizedTime));
        }
    }
}
