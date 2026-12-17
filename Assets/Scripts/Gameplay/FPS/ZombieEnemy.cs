/**
 * ZombieEnemy.cs
 * ------------------------------------------------------
 * 僵尸 AI —— 骨骼模型 + NavMeshAgent 状态机（普通级 / 进化级 / 母体级共用一个类）
 *
 * 模型（2026-12-16 四兵种 × 三档统一外观）：
 *   感染者    Resources/Zombies/Zombie_Man（Humanoid，Idle/Walk/Strike/Damage）
 *   芭比/屠夫/术尸 Resources/Zombies/{ShadowBarbie|Butcher|Witch}（Idle/Walk/Attack/Death）
 *   档位区分：全身保留模型原贴图；普通=本体 / 进化=眼部胸口暗紫微光+少量骨刺+体型×1.10 /
 *             母体=暗金微光+更多骨刺+头顶骨冠+体型×1.22（病变配件挂在骨骼上）
 *   终结者    Resources/Zombies/NecroZomb_Mother（Generic，仅终结者模式 Boss 使用）
 *   构建流程：空根节点（CapsuleCollider + NavMeshAgent + 本类）→ 挂模型子物体。
 *   根碰撞体保证准星射线稳定命中（模型自带碰撞体一律移除，避免子碰撞体大小不一）；
 *   模型缺失时回退旧白盒胶囊，保证素材缺失仍可玩。
 *
 * 状态机：Idle（短暂驻留）→ Chase（追玩家）→ Attack（近身节奏挥击）→ Die
 *   - 移动：NavMeshAgent 寻路，会绕开集装箱/钢架；目的地带固定侧翼偏置（±6m），
 *     僵尸群从两侧合围；烘焙未就绪时降级直线移动（保底可玩）
 *   - 嘶吼集结（P3）：订阅 ZombieRoarEvent，感染爆发点会吸引远处僵尸合流
 *   - 母体技能时机（2026-12-11 下调门槛）：Rage 需 25m 内活人 ≥2；Stomp 玩家 4m 内或该点佣兵 ≥2
 *   - 技能表现：释放瞬间脚下彩色爆发 + 头顶技能名飘字；G 加速/狂暴期间持续发光与低频拖尾
 *   - 追击速度：普通 3 / 进化 3.5 / 母体 4；HP < 30% 触发"负伤暴走"×1.5
 *   - 攻击：1.8m 内每 1.2s 出手（普通 15 伤 / 进化 22 / 母体 30，均再乘兵种 damageMul）
 *
 * 表现层：
 *   - 动画：Idle / Walk(Run) / Strike(Hit) / Damage(GetHit) / Dead，代码驱动 CrossFade
 *     （母体原始控制器 Idle/Walk/Run 不循环，已在编辑器补自循环过渡）
 *   - 受击：自发光通道白闪 0.12s + 血雾粒子（MaterialPropertyBlock，不实例化材质）
 *   - 死亡：母体播倒地动画；普通僵尸 Damage 只是抽搐，程序化侧倒后下沉
 *   - 尸体保留 3 秒给击杀反馈，随后 Destroy
 */

using System.Collections;
using UnityEngine;
using System.Collections.Generic;
using UnityEngine.AI;
using Dawn.Core;   // EventBus / ZombieRoarEvent

namespace Dawn.Gameplay.FPS
{
    public class ZombieEnemy : MonoBehaviour, IDamageable
    {
        // ================================================================
        // 状态
        // ================================================================

        private enum State { Idle, Chase, Attack, Die }

        private State _state = State.Idle;
        private float _stateTimer;          // Idle 驻留计时 / 攻击节奏计时
        private bool _hpEnraged;            // 负伤暴走（HP<30% 一次性触发）
        private float _rageUntil;           // 技能狂暴（RageSkill 写）
        private float _rageFactor = 1f;
        private bool _isMother;             // 构造时从 form 写入（母体级；Terminator 另算）
        private ZombieForm _form = ZombieForm.Normal;   // 【2026-12-06】僵尸形态（普通/进化/母体/终结者）

        // ---- 查询属性 ----
        public bool IsMother => _isMother;
        /// <summary>僵尸形态（普通级 / 进化级 / 母体级 / 终结者）</summary>
        public ZombieForm Form => _form;
        /// <summary>是否可复活 —— 终结者死了不复活不补位（2026-12-03 用户设定）</summary>
        public bool CanRespawn => _form != ZombieForm.Terminator;

        // 【2026-12-09 用户需求】重生出生保护：重生落地后 1 秒内模型可见，
        // 但不能攻击也无法被攻击；1 秒后恢复正常。0 = 不在保护期。
        private float _spawnInvulnUntil;
        /// <summary>是否处于重生出生保护（模型已出现、无敌、不能出手）</summary>
        public bool IsSpawnInvulnerable => Time.time < _spawnInvulnUntil;
        /// <summary>【2026-12-14】跳跃/攀爬中：期间不能近战感染，也不能被范围技能借位群秒</summary>
        public bool IsHopping => _hopTime > 0f || _pendingLeap;
        /// <summary>开始重生出生保护（只由复活生成链调用）</summary>
        public void BeginSpawnInvulnerability(float seconds)
        {
            if (seconds <= 0f) return;
            _spawnInvulnUntil = Mathf.Max(_spawnInvulnUntil, Time.time + seconds);
        }

        /// <summary>显示名（击杀播报/观战提示）—— 兵种家族 + 等级后缀；终结者独立命名</summary>
        public string DisplayName => _form switch
        {
            ZombieForm.Terminator => "终结者",
            ZombieForm.Mother => _classDef.name + "母体",
            ZombieForm.Evolved => _classDef.name + "进化体",
            _ => _classDef.name,
        };
        public bool IsDead => _state == State.Die;
        internal bool IsHound => _isHound;
        /// <summary>击杀佣兵数 —— 进化链依据（僵尸挠佣兵攒够变母体）</summary>
        public int MercKills => _mercKills;
        /// <summary>累计承伤 —— 集火威胁分（SquadCoordinator 选"最危险的僵尸"优先集火）</summary>
        public float PlayerDamageDealt => _totalDamageTaken;
        private float _totalDamageTaken;

        // ================================================================
        // 数值（普通/母体两套，构造时按 isMother 选）
        // ================================================================

        private float _maxHp;
        private float _hp;
        private float _speed;               // 基础追速（暴走乘 1.5）
        private float _attackDamage;
        // ---- 【2026-12-03 轻重击】lightDmg>=0 时启用（终结者模式）；默认 -1 走旧单一路径 ----
        private float _lightDamage = -1f;   // 轻击伤害
        private float _heavyDamage = -1f;   // 重击伤害
        private int _heavyEveryN;           // 每 N 击第 N 击为重击（0=无轻重击概念）
        private int _attackCounter;         // 攻击计数（重击节拍）
        // ---- 【2026-12-03 静止回血】连续静止且 5s 未受伤后，按 10%/s 回最大生命 ----
        private float _idleTimer;           // 静止累计时间
        private bool _isMovingNow;          // 【2026-12-06】本帧是否在移动（再生门禁用）
        private Vector3 _regenLastPos;      // 上一帧位置（真实位移检测）
        private bool _regenPosInit;         // 位移基准是否已初始化

        // ---- 僵尸猎犬 / 粘液兽颅 ----
        private const int MaxHounds = 4;                 // 每只僵尸最多同时存活 4 只猎犬
        private const float HoundSpawnInterval = 30f;    // Lv1 召唤间隔，Lv10 降至 15s
        private const float HoundVisualScale = 0.62f;    // 地狱犬原模约 2.5m 高 → 召唤物体型
        private bool _isHound;                           // 本实体是召唤猎犬（禁止再召唤/学技能）
        private bool _houndSkillInit;
        private float _houndSpawnTimer;
        private readonly List<ZombieEnemy> _hounds = new List<ZombieEnemy>(MaxHounds);
        private Vector3 _pendingSkullAim;
        private bool _hasPendingSkullAim;
        /// <summary>玩家僵尸按 4 使用兽颅失败的原因（日志诊断）</summary>
        public string LastSkullFail { get; private set; } = "";
        // ---- 【2026-12-03 G键主动技能】终结者=减伤护盾 / 进化级与母体=加速；CD 15s ----
        private float _skillGReadyAt;       // G 技能就绪时间戳
        private float _shieldUntil;         // 减伤护盾截止（终结者）
        private float _speedBoostUntil;     // 加速截止（进化级/母体）
        private float _skillGCheckTimer;    // 【2026-12-06】BOT 自动放 G 技能的检查计时
        private const float AttackInterval = 1.2f;   // 攻击节奏（秒）
        private const float AttackRange = 1.0f;       // 【2026-12-13】一个身位：原 1.15 + 0.2 容差偏大
        private const float AttackHitTolerance = 0.05f;  // 出手容差收紧（无技能不额外加远）
        /// <summary>近战可命中的最大垂直落差（脚底高度差）—— 玩家站上 ≥1.2m 高台或悬空时够不到。
        /// 【2026-11 修"地面僵尸感染空中玩家"】旧判定只看水平距离（d.y 置 0），玩家升空照样被爪到</summary>
        private const float MaxMeleeVerticalGap = 1.2f;
        /// <summary>【2026-11】濒死闪烁阈值（已废弃 —— 2026-12-02 改为头顶血条）</summary>
        // private const float LowHpBlinkRatio = 0.15f;
        /// <summary>【2026-11】近战处决阈值（血量低于此比例时，近战命中一击必杀）—— 需把僵尸磨到残血</summary>
        private const float MeleeExecuteRatio = 0.10f;
        private const float EnrageHpRatio = 0.3f;    // HP 低于 30% 负伤暴走
        private const float EnrageMultiplier = 1.5f; // 暴走速度倍率

        private const float DestroyDelay = 3.2f;     // 尸体留存秒数

        // ---- 程序化动画（模型缺失回退白盒时使用）----
        private Color _baseColor;           // 白盒出生配色（受击白闪结束后还原）
        private float _flashUntil;          // 受击白闪截止时刻
        private float _lean;                // 追击前倾角（平滑逼近目标值）
        private float _lungeUntil;          // 出手扑击截止时刻
        private Quaternion _baseRot;        // 水平朝向基准 —— 前倾叠加在它上面算，
                                            // 防止"rotation = tilt * rotation"每帧累积自旋

        // ================================================================
        // 引用
        // ================================================================

        private Transform _player;                      // 追击目标（FPS 玩家）
        private BiochemicalMatchBase _match;      // 死亡计数/击杀事件回传
        private NavMeshAgent _agent;                    // 寻路行动层（烘焙未就绪时 enabled=false）

        private RageSkill _rageSkill;                   // 母体专属技能（非母体为 null）
        private StompSkill _stompSkill;
        private float _stompAttemptTimer;               // Stomp 尝试节流（避免每帧 OverlapSphere）

        // ---- 模型 / 动画 ----
        private const string ZombieManRes = "Zombies/Zombie_Man";
        private const string NecroMotherRes = "Zombies/NecroZomb_Mother";   // 仅终结者模式 Boss 使用
        private const string HoundRes = "Zombies/Zombie_Hound";             // 僵尸猎犬召唤物模型（地狱犬）

        // 【2026-11 卡顿优化】模型 prefab 静态缓存 —— 首次 Resources.Load 含磁盘读取/贴图上传，
        // 若发生在"第一只僵尸出生 / 母体变异"那一刻会明显掉帧。构建地图时调用 Prewarm()
        // 把开销提前到加载阶段（那时本来就在等场景），战斗中只剩 Instantiate。
        private static GameObject _cachedManPrefab;
        private static GameObject _cachedMotherPrefab;
        private static GameObject _cachedHoundPrefab;   // 僵尸猎犬召唤物（Resources 副本，引用 A3DLib 地狱犬资源）
        // 【2026-12-10】生化Z 兵种专属模型：ShadowBarbie / Butcher / Witch
        private static readonly Dictionary<ZombieClassId, GameObject> _cachedClassPrefabs =
            new Dictionary<ZombieClassId, GameObject>();

        // ================================================================
        // 【2026-12-13 修"僵尸滑步/不迈腿"】
        //   芭比/屠夫的 Walk 片段腿部曲线是静止的；其余步行片段长 5.93s，
        //   而 NavMeshAgent 以 3~4m/s 推进 —— 动画周期远比位移慢，看起来就是平移。
        //   统一用 Zombie_Man 的可重定向步行动画覆盖静态 Walk，并按实际移速同步播放倍率。
        // ================================================================
        private const string WalkMotionClipName = "Walk fwd 02";
        private static AnimationClip _walkMotionClip;
        private static readonly Dictionary<GameObject, RuntimeAnimatorController> _walkOverrideControllers =
            new Dictionary<GameObject, RuntimeAnimatorController>();

        // ================================================================
        // 【2026-12-16 用户需求】四兵种 × 三档统一外观
        //   全身保留模型贴图，不用染色洗掉皮肤/衣物细节；
        //   进化级 = 眼部与胸口暗紫微光 + 少量骨刺 + 体型 ×1.10
        //   母体级 = 暗金微光 + 更多骨刺 + 头顶骨冠 + 体型 ×1.22
        // 不再使用 NecroZomb_Mother 充当母体（该高模仅终结者模式 Boss 使用）。
        // ================================================================
        private const float TierEvolvedScale = 1.10f;
        private const float TierMotherScale = 1.22f;
        private static readonly Color EvolvedMutationGlow = new Color(0.25f, 0.06f, 0.32f);
        private static readonly Color MotherMutationGlow = new Color(0.52f, 0.22f, 0.04f);
        // 手部贴图暗面填充（只作用于 z_hands）：避免抬手攻击时像带着一团纯黑
        private static readonly Color HandEmissionLift = new Color(0.18f, 0.09f, 0.07f);
        private static readonly Color MutationWoundColor = new Color(0.30f, 0.035f, 0.045f);
        private static Material _evolvedMutationMat;
        private static Material _motherMutationMat;
        private static Material _mutationWoundMat;
        private static Material _mutationBoneMat;

        // ================================================================
        // 【2026-12-11 技能可见化】技能特效配色 + AI 叠乘上限
        //   旧版技能只改速度数值，玩家看不出僵尸"放了技能"；现在每次释放都有
        //   脚下爆发粒子 + 头顶技能名飘字，持续增益期间还有低频拖尾。
        // ================================================================
        private static readonly Color EvolvedFxColor = new Color(0.72f, 0.30f, 1f);    // 进化级紫
        private static readonly Color MotherFxColor = new Color(1f, 0.70f, 0.12f);     // 母体级金
        private static readonly Color RageFxColor = new Color(1f, 0.18f, 0.06f);       // 狂暴/践踏红
        private static readonly Color TerminatorFxColor = new Color(0.55f, 0.70f, 1f); // 终结者护盾蓝
        private const float SkillLabelRange = 20f;         // 技能名飘字只对 20m 内的玩家显示
        private const float AiMaxSkillSpeedMul = 1.8f;     // AI 僵尸 Rage×G 叠乘上限（原 2.25 过快）
        private float _skillFxTimer;                       // 持续增益拖尾的节流计时

        /// <summary>本实例实际使用的模型 prefab（猎犬=地狱犬，终结者=母体高模，其余=兵种模型）</summary>
        private GameObject SpawnPrefab
        {
            get
            {
                if (_isHound && _cachedHoundPrefab != null) return _cachedHoundPrefab;
                return _form == ZombieForm.Terminator ? _cachedMotherPrefab : ClassPrefabFor(_classId);
            }
        }

        /// <summary>兵种模型（感染者=Zombie_Man；其余兵种=专属模型；缺失时回退感染者模型）</summary>
        private static GameObject ClassPrefabFor(ZombieClassId id)
        {
            if (id != ZombieClassId.Normal
                && _cachedClassPrefabs.TryGetValue(id, out var p) && p != null)
                return p;
            return _cachedManPrefab;
        }

        /// <summary>三档统一体型：兵种体型 × 档位系数（与 Create 的碰撞体缩放共用同一口径）</summary>
        private static float BodyScaleFor(ZombieForm form, ZombieClassDef cls) => form switch
        {
            ZombieForm.Terminator => 1.15f,                       // 终结者更大一圈
            ZombieForm.Mother => cls.scale * TierMotherScale,     // 母体级：全家族更大一号
            ZombieForm.Evolved => cls.scale * TierEvolvedScale,   // 进化级：略大一圈
            _ => cls.scale,
        };

        /// <summary>普通/进化级模型（玩家第一人称僵尸双手复用，避免每次感染再 Resources.Load）</summary>
        public static GameObject ZombieManPrefab
        {
            get
            {
                Prewarm();
                return _cachedManPrefab;
            }
        }

        /// <summary>预加载僵尸模型 + 血条共享资源（构建器在玩家创建前调用一次；重复调用无副作用）</summary>
        public static void Prewarm()
        {
            if (_cachedManPrefab == null) _cachedManPrefab = Resources.Load<GameObject>(ZombieManRes);
            if (_cachedMotherPrefab == null) _cachedMotherPrefab = Resources.Load<GameObject>(NecroMotherRes);
            if (_cachedHoundPrefab == null) _cachedHoundPrefab = Resources.Load<GameObject>(HoundRes);
            foreach (var def in BioZConfig.ZombieClasses)
            {
                if (string.IsNullOrEmpty(def.modelPath)) continue;
                if (_cachedClassPrefabs.TryGetValue(def.id, out var cached) && cached != null) continue;
                var prefab = Resources.Load<GameObject>(def.modelPath);
                if (prefab != null) _cachedClassPrefabs[def.id] = prefab;
            }
            EnsureWalkClip();
            // 【2026-12-05 卡顿优化】血条共享材质/网格提前建好 ——
            // 旧版每只僵尸都 Shader.Find + new Material ×2 + CreatePrimitive ×2，
            // 感染潮时多只同帧生成就是明显尖峰，且运行时材质不会被自动回收。
            _ = HpBarBgMaterial;
            _ = HpBarFillMaterial;
            _ = HpBarQuadMesh;
            _ = CachedCamera;
        }

        /// <summary>从感染者模型取一条真正有踏步曲线的可重定向步行片段（Humanoid）。</summary>
        private static void EnsureWalkClip()
        {
            if (_walkMotionClip != null || _cachedManPrefab == null) return;
            var a = _cachedManPrefab.GetComponentInChildren<Animator>(true);
            if (a == null || a.runtimeAnimatorController == null) return;
            foreach (var c in a.runtimeAnimatorController.animationClips)
            {
                if (c != null && c.name == WalkMotionClipName) { _walkMotionClip = c; break; }
            }
        }

        /// <summary>
        /// 用踏步片段覆盖模型的静态 Walk 片段。按 prefab 缓存 OverrideController，
        /// 避免每只僵尸都克隆一份控制器；返回是否真的覆盖过。
        /// </summary>
        private static bool EnsureWalkOverride(GameObject prefab, Animator anim)
        {
            if (prefab == null || anim == null || _walkMotionClip == null) return false;
            RuntimeAnimatorController src = anim.runtimeAnimatorController;
            if (src == null) return false;
            if (_walkOverrideControllers.TryGetValue(prefab, out var cached) && cached != null)
            {
                anim.runtimeAnimatorController = cached;
                return true;
            }
            if (src is AnimatorOverrideController) return false;

            string walkClipName = null;
            foreach (var c in src.animationClips)
            {
                if (c == null) continue;
                string n = c.name.ToLowerInvariant();
                if (n.Contains("walk") && !n.Contains("crouch") && !n.Contains("bkwd")
                    && !n.Contains("left") && !n.Contains("right"))
                { walkClipName = c.name; break; }
            }
            if (string.IsNullOrEmpty(walkClipName)) return false;

            var overrideController = new AnimatorOverrideController(src);
            overrideController[walkClipName] = _walkMotionClip;
            _walkOverrideControllers[prefab] = overrideController;
            anim.runtimeAnimatorController = overrideController;
            return true;
        }

        /// <summary>
        /// 【2026-12-05 预生成】加载阶段把模型骨架预实例化进池 ——
        /// 把"第一波感染 / 新回合首批僵尸"的 Instantiate 成本提前到加载遮罩之下。
        /// </summary>
        public static void PrewarmBodyPool(int normalCount, int motherCount)
        {
            Prewarm();
            PrewarmBodies(_cachedManPrefab, normalCount);
            PrewarmBodies(_cachedMotherPrefab, motherCount);
            PrewarmBodies(_cachedHoundPrefab, MaxHounds);   // 猎犬由技能成对召唤，提前备好骨架
            // 【2026-12-11】兵种专属模型同样是常驻刷怪模板（进化/母体都直接用它），一并预热
            foreach (var kv in _cachedClassPrefabs) PrewarmBodies(kv.Value, 2);
        }

        private static void PrewarmBodies(GameObject prefab, int count)
        {
            if (prefab == null || count <= 0) return;
            if (!_bodyPools.TryGetValue(prefab, out var stack))
            {
                stack = new System.Collections.Generic.Stack<GameObject>(MaxPooledBodiesPerPrefab);
                _bodyPools[prefab] = stack;
            }
            int target = Mathf.Min(count, MaxPooledBodiesPerPrefab);
            while (stack.Count < target)
            {
                GameObject body = UnityEngine.Object.Instantiate(prefab);
                body.name = "Body";
                // 一次性初始化（与 BuildBody fresh 分支保持一致）
                foreach (var c in body.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.Destroy(c);
                int hidden = LayerMask.NameToLayer("MinimapHidden");
                if (hidden >= 0)
                    foreach (var t in body.GetComponentsInChildren<Transform>(true))
                        t.gameObject.layer = hidden;
                body.SetActive(false);
                body.transform.SetParent(BodyPoolRoot, false);
                stack.Push(body);
            }
        }

        // ---- 【2026-12-06 卡顿优化】首次渲染预热标记 ----
        // 池里的骨架只做过 Instantiate + SetActive(false)，SkinnedMesh GPU 上传 / Animator
        // 首次绑定 / 材质 Shader 变体编译 全都还压在"第一只僵尸现身"那一帧 —— 也就是
        // 第一回合感染爆发那一刻。下面把这几项提前到加载遮罩期间。
        private static bool _renderWarmed;

        /// <summary>
        /// 首次渲染预热 —— 从池里取普通/母体各一只，摆到镜头前激活并渲染 2 帧后归还池。
        /// 只能在加载遮罩 / 回合结算黑幕期间调用（玩家看不到），不影响任何玩法状态。
        /// </summary>
        public static IEnumerator PrewarmRenderRoutine(Vector3 position, Quaternion rotation)
        {
            if (_renderWarmed) yield break;
            _renderWarmed = true;

            Prewarm();
            yield return WarmOneBody(_cachedManPrefab, position, rotation);
            yield return WarmOneBody(_cachedMotherPrefab,
                position + rotation * Vector3.right * 1.4f, rotation);
            // 【2026-12-11】兵种专属模型的首次渲染同样要预热（旧版只在第一只芭比/屠夫/术尸现身时编译）
            float offsetX = 2.8f;
            foreach (var kv in _cachedClassPrefabs)
            {
                yield return WarmOneBody(kv.Value, position + rotation * Vector3.right * offsetX, rotation);
                offsetX += 1.4f;
            }
        }

        private static IEnumerator WarmOneBody(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            if (prefab == null) yield break;

            GameObject body = AcquireBody(prefab, out bool fresh);
            if (body == null) yield break;

            if (fresh)
            {
                // 与 PrewarmBodies/BuildBody 的一次性初始化保持一致（隔离物理与小地图）
                foreach (var c in body.GetComponentsInChildren<Collider>(true))
                {
                    c.enabled = false;
                    UnityEngine.Object.Destroy(c);
                }
                int hidden = LayerMask.NameToLayer("MinimapHidden");
                if (hidden >= 0)
                    foreach (var t in body.GetComponentsInChildren<Transform>(true))
                        t.gameObject.layer = hidden;
            }

            // 摆到镜头前（只是为了让渲染器真的跑一遍，位置本身对玩家不可见）
            body.transform.SetParent(null, true);
            body.transform.SetPositionAndRotation(position, rotation);
            body.SetActive(true);

            var anim = body.GetComponentInChildren<Animator>(true);
            if (anim != null)
            {
                anim.enabled = true;
                anim.Rebind();          // 首次绑定骨架/状态机（感染首帧卡顿的主因之一）
                anim.Update(0f);
            }

            // 头顶血条（Unlit/Color 共享材质）也参与一次绘制，避免首只僵尸血条首帧编译
            var hpBar = new GameObject("PrewarmHpBar");
            hpBar.transform.SetParent(body.transform, false);
            hpBar.transform.localPosition = new Vector3(0f, 2.05f, 0f);
            hpBar.transform.localScale = new Vector3(HpBarWidth, 0.1f, 1f);
            hpBar.AddComponent<MeshFilter>().sharedMesh = HpBarQuadMesh;
            var hpBarRenderer = hpBar.AddComponent<MeshRenderer>();
            hpBarRenderer.sharedMaterial = HpBarBgMaterial;
            hpBarRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            hpBarRenderer.receiveShadows = false;

            yield return null;
            yield return null;

            UnityEngine.Object.Destroy(hpBar);
            ReturnBody(body, prefab);
        }

        // ================================================================
        // 【2026-12-05 对象池】僵尸模型骨架复用
        // ================================================================
        // 只池化"模型子物体"（SkinnedMesh + 骨架 + Animator），不池化 ZombieEnemy 逻辑对象 ——
        // 逻辑对象带技能/事件/AI 状态，复用容易污染；而整场最贵的恰恰是 Instantiate 骨架。
        // 池根挂 DontDestroyOnLoad：尸体销毁时归还，下一波感染/下一回合直接复用。
        private const int MaxPooledBodiesPerPrefab = 12;
        private static readonly System.Collections.Generic.Dictionary<
            GameObject, System.Collections.Generic.Stack<GameObject>> _bodyPools =
            new System.Collections.Generic.Dictionary<
                GameObject, System.Collections.Generic.Stack<GameObject>>();
        private static Transform _bodyPoolRoot;

        private static Transform BodyPoolRoot
        {
            get
            {
                if (_bodyPoolRoot == null)
                {
                    var go = new GameObject("[ZombieBodyPool]");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    _bodyPoolRoot = go.transform;
                }
                return _bodyPoolRoot;
            }
        }

        /// <summary>取一个僵尸模型（优先池，其次 Instantiate）。fresh=true 表示首次实例化，需做一次性初始化。</summary>
        private static GameObject AcquireBody(GameObject prefab, out bool fresh)
        {
            if (_bodyPools.TryGetValue(prefab, out var stack))
            {
                while (stack.Count > 0)
                {
                    GameObject cached = stack.Pop();
                    if (cached == null) continue;
                    cached.SetActive(true);
                    // 清掉上一次受击白闪/狂暴/死亡灰的材质属性块，避免复用首帧残色
                    Renderer[] rs = cached.GetComponentsInChildren<Renderer>(true);
                    for (int i = 0; i < rs.Length; i++)
                        if (rs[i] != null) rs[i].SetPropertyBlock(null);
                    Animator anim = cached.GetComponentInChildren<Animator>(true);
                    if (anim != null)
                    {
                        anim.enabled = true;
                        anim.Rebind();      // 清空残留的死亡/爬行姿态
                        anim.Update(0f);
                    }
                    fresh = false;
                    return cached;
                }
            }
            fresh = true;
            return UnityEngine.Object.Instantiate(prefab);
        }

        /// <summary>归还模型到池（超出上限直接销毁，避免跨回合无限占用内存）</summary>
        private static void ReturnBody(GameObject body, GameObject prefab)
        {
            if (body == null) return;
            body.SetActive(false);
            if (prefab == null)
            {
                UnityEngine.Object.Destroy(body);
                return;
            }
            body.transform.SetParent(BodyPoolRoot, false);
            if (!_bodyPools.TryGetValue(prefab, out var stack))
            {
                stack = new System.Collections.Generic.Stack<GameObject>(MaxPooledBodiesPerPrefab);
                _bodyPools[prefab] = stack;
            }
            if (stack.Count >= MaxPooledBodiesPerPrefab)
            {
                UnityEngine.Object.Destroy(body);
                return;
            }
            stack.Push(body);
        }

        /// <summary>退出 FPS 模式时清空模型池 —— 避免回到主菜单后仍常驻一批骨架内存</summary>
        public static void ClearBodyPool()
        {
            _renderWarmed = false;   // 下次进场重新预热首次渲染
            foreach (var kv in _bodyPools)
            {
                while (kv.Value.Count > 0)
                {
                    GameObject b = kv.Value.Pop();
                    if (b != null) UnityEngine.Object.Destroy(b);
                }
            }
            _bodyPools.Clear();
            if (_bodyPoolRoot != null)
            {
                UnityEngine.Object.Destroy(_bodyPoolRoot.gameObject);
                _bodyPoolRoot = null;
            }
            if (_wallProbeGo != null)
            {
                UnityEngine.Object.Destroy(_wallProbeGo);
                _wallProbeGo = null;
                _wallProbeCol = null;
            }
        }

        /// <summary>尸体演出结束 → 模型归还池（ZombieEnemy 根对象照常销毁）</summary>
        private void ReturnBodyToPool()
        {
            if (_body == null) return;
            GameObject body = _body;
            _body = null;
            _animator = null;
            _headBone = null;
            _hipsBone = null;
            _motionRoot = null;
            RemoveMutationKit();
            _bodyScale = 1f;
            _renderers = null;
            _handTintMul = null;
            GameObject prefab = SpawnPrefab;
            ReturnBody(body, prefab);
        }

        private GameObject _body;                       // 模型子物体（或回退胶囊）
        private bool _hasModel;
        private Animator _animator;
        private Transform _headBone;                    // 【2026-12-06 爆头】头部骨骼缓存
        private float _bodyScale = 1f;                  // 【2026-12-06 爆头】逻辑体型缩放（不读模型导入缩放）
        private Renderer[] _renderers;
        // 【2026-12-16】z_hands 贴图有死黑伤口块，抬手攻击时像一团黑；只对手部做轻微提亮
        private float[] _handTintMul;
        private Renderer _fallbackRenderer;             // 白盒回退的胶囊渲染器
        private MaterialPropertyBlock _mpb;
        private string _currentAnimState;

        private string _idleState;
        private string _walkState;
        private string _attackState;
        private string _hitState;
        private string _dieState;
        /// <summary>【2026-12-11】死亡剪辑不可用（Zombie_Man 的 Damage 是倒地→起身长片段），
        /// 需程序化侧倒伪装尸体。兵种专属模型的 Death 是真实倒地动画，不需要。</summary>
        private bool _fakeDeathFall;

        // 【2026-12-11 修"屠夫模型飘离血条"】动画会平移的模型根（Animator 所在节点，且不是 _body 本身）
        // 只夹水平 XZ、绝不动 Y —— 避免影响动画正常的起伏/下蹲
        private Transform _motionRoot;
        private Vector3 _motionRootBindPos;
        private Transform _hipsBone;            // 髋骨兜底（动画把位移写在 Hips 时的一道保险）
        private Vector3 _hipsBindLocalPos;
        private const float HipsDriftDeadband = 0.35f;   // 只夹"明显跑偏"，保留正常摆胯
        // 【2026-12-16】病变配件挂在骨骼上，随动画一起动；池复用前统一清掉，避免跨档残留
        private readonly List<Transform> _mutationRoots = new List<Transform>();
        // 【2026-12-16】已建立 IgnoreCollision 的玩家胶囊（玩家重生换 CC 时自动补建）
        private readonly HashSet<Collider> _ignoredPlayerColliders = new HashSet<Collider>();
        private static readonly Dictionary<GameObject, Vector3> _motionRootBindByPrefab =
            new Dictionary<GameObject, Vector3>();
        private const float MotionRootDeadband = 0.05f;
        /// <summary>【2026-12-13】寻路目的地吸附半径 —— 目标站在非网面处（围栏/箱顶/屋顶）时用最近可走点</summary>
        private const float DestinationSnapRadius = 4f;
        private float _noPathTimer;   // 【2026-12-13】无可用路径累计时长（超时降级直线推进）

        // ================================================================
        // 【2026-12-13 修"走路手臂乱摆"】
        //   2026-12-13 用 Zombie_Man 的 "Walk fwd 02" 覆盖静态 Walk（修滑步）——
        //   那是正常人类步态，手臂前后大摆，和僵尸形象不符。
        //   这里在 LateUpdate（Animator 求值后）对左右上臂做旋转低通：只保留 10% 摆幅。
        // ================================================================
        private Transform _upperArmL;
        private Transform _upperArmR;
        private Quaternion _upperArmLSmoothed;
        private Quaternion _upperArmRSmoothed;
        private bool _upperArmSmoothReady;
        private const float WalkArmSwingKeep = 0.10f;     // 保留的摆幅比例（0=完全不动）
        private const float WalkArmSmoothRate = 6f;       // 低通速率（1/s）：越大越贴近静止均值

        private float _attackAnimUntil;                 // 攻击动画播放窗口截止（= 一次完整挥击）
        private float _attackClipLength = 0.5f;         // 攻击片段的真实时长（秒）
        private float _attackAnimSpeed = 1f;            // 攻击期间动画播放速度（按节奏加速）
        private float _walkClipLength;                  // 步行片段时长（用于按移速同步播放倍率）
        private bool _walkOverrideApplied;              // 是否把静态 Walk 覆盖成有踏步的片段
        private float _hitAnimUntil;                    // 受击动画展示截止
        private float _staggerUntil;                    // 【2026-11】受击硬直截止（按武器决定停顿时长，期间停步）
        private float _weaponSlowUntil;                 // 【2026-12-06】武器减速截止
        private float _weaponSlowFactor = 1f;           // 减速倍率（1=不减速；越小越慢）
        private int _baseAvoidancePriority = 50;        // 【2026-12-06】NavMesh 避让优先级（错开防同优先级死锁）
        private string _lastAttackerName;               // 【2026-11】最后一击来源显示名（击杀播报用）
        private float _windupUntil;                     // 【生化Z】攻击前摇截止（0=不在前摇）
        private float _lastDamagedTime = -999f;         // 【生化Z】再生"脱战 5s"判定锚

        private Color _lastEmission = new Color(-1f, -1f, -1f);
        private Color _lastTint = new Color(-1f, -1f, -1f);
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int MainColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");   // URP Lit 主色

        // ---- 高智商 BOT 改造状态（P1/P3）----
        private float _flankOffset;                     // 侧翼包抄偏置（米，Init 里 Random.Range 初始化）
        private Vector3 _rallyPos;                      // 最近嘶吼集结点
        private float _rallyTime = -999f;
        private float _destTimer;
        private float _skillCheckTimer;                 // 技能时机检查节流（0.5s）
        private int _nearbyMercs;                       // 25m 内佣兵数（Rage 时机）
        private System.Action<ZombieRoarEvent> _onRoar;
        private System.Action _unsubRoar;

        // ================================================================
        // 工厂 —— MatchController 刷怪入口
        // ================================================================

        // ================================================================
        // 【生化Z】兵种 / 成长 / 英雄狂暴 / 击退 / 堆叠豁免 状态
        // ================================================================
        private ZombieClassId _classId = ZombieClassId.Normal;
        private ZombieClassDef _classDef;
        private BioZProgression _prog;
        private float _heroBerserkUntil = -999f;     // 英雄决战阶段僵尸狂暴截止
        private float _knockUntil;                    // 重击击退生效截止
        private Vector3 _knockDir;
        private float _knockSpeed;
        private float _stackExemptUntil = -999f;      // 人梯堆叠时分离豁免（仅跳跃点触发）
        private float _ghostHandTimer;                // 屠夫鬼手冷却（8s）
        private float _healPulseTimer;                // 术尸咒疗冷却（6s）
        private float _stealthPulseUntil = -999f;     // 芭比隐身脉冲截止
        private float _stealthPulseNext;              // 芭比下次脉冲时刻
        private Vector3 _climbTarget;                 // 当前奔走的跳跃点（zero=无）
        private float _navRetryTimer;                 // 降级直线自愈计时（2026-11 修穿模）

        // ---- 【2026-12-09 用户需求】垂直追击（玩家站屋顶/高台，僵尸主动找路上）----
        // 【2026-12-09 根因修复】NavMeshPath 构造函数会调 native InitializeNavMeshPath，
        // Unity 禁止在 MonoBehaviour 构造函数/字段初始化器里调用 —— 旧写法
        // `= new NavMeshPath()` 会让 ZombieEnemy..ctor 从本行抛 UnityException，
        // 且 C# 字段初始化器按声明顺序执行 → 本行之后的 _preyBuf/_allyBuf 等全部保持 null
        //（日志实证：15,701 次 CollectZombieTransforms 空引用）。必须改为运行时懒创建。
        private NavMeshPath _verticalPath;            // 可达性检测复用（首次使用时创建）
        private float _verticalProbeTimer;            // 可达性重算计时
        private bool _targetUnreachable;              // 目标在垂直方向不可达（NavMesh 无法直连）
        private Vector3 _verticalApproach;            // 当前改道的攀爬点/包围点（zero=无）
        private float _verticalHopTimer;              // 攀爬尝试冷却截止时刻
        private float _siegeOrbitAngle;               // 包围游走方位角（每只实例不同，避免扎堆）
        private float _verticalProgressTimer;         // 走向接近点的无进展计时
        private Vector3 _verticalLastPos;             // 上一次无进展检查的位置
        private float _justClimbedUntil;              // 刚跳上中间落脚点：优先原地续跳，别走回地面
        // ---- 【2026-12-09 人梯堆叠】----
        private float _stackBaseUntil;                // 被同伴选为垫脚：此时间内站定不动
        private float _stackTryTimer;                 // 人梯尝试冷却
        private bool _pendingLeap;                    // 两段跳：第一段到同伴头顶后执行第二段 Warp
        private Vector3 _pendingLeapFrom;             // 第二段视觉起点（同伴头顶）
        private Vector3 _pendingLeapLanding;          // 第二段落点
        private float _pendingLeapRise;               // 第二段落差
        private float _wallWaitUntil;                 // 攀爬失败后原地等待同伴聚集的截止时刻
        private int _wallFailCount;                   // 同一接近点连续失败次数（3 次后换面）
        // 共享"最近外墙点" —— 所有追击同一目标的僵尸朝同一点聚拢，才能搭人梯
        private static Vector3 _sharedSiegePoint;
        private static Vector3 _sharedSiegeTarget;
        private static float _sharedSiegeUntil;

        // ===== [ZVertical][TEMP] 运行时取证（2026-12-09 验证垂直追击用，验证后删除）=====
        private float _vLogUntil;
        private void VLog(string msg)
        {
            if (Time.time < _vLogUntil) return;   // 每只僵尸最多 2s 一条，避免刷爆日志
            _vLogUntil = Time.time + 2f;
            Debug.Log($"[ZVertical] {name} {msg}");
        }

        // ---- 全技能池文档 v2.0 扩充状态 ----
        private float _baseMaxHp;                     // 兵种/DDA 定装后的基准上限（生命补液按它重算）
        private float _rootUntil;                     // 蜘蛛网定身截止

        /// <summary>【蜘蛛网】强减速 —— 不再完全定身（2026-12-13 用户规则：技能只减速，不停止）</summary>
        public void ApplyRoot(float seconds)
        {
            if (_state == State.Die || IsPlayerProxy) return;
            ApplyWeaponSlow(0.12f, seconds);   // 蜘蛛网：降到 12% 移速，仍可缓慢挪动
        }

        public ZombieClassId ClassId => _classId;
        public BioZProgression Progression => _prog;
        /// <summary>【2026-11】当前生命上限（兵种×DDA×技能）—— 玩家僵尸用它决定自己的血量</summary>
        public float MaxHpValue => _maxHp;
        /// <summary>当前生命值</summary>
        public float HpValue => _hp;
        /// <summary>隐身强度（芭比脉冲 + 隐身技能）—— 佣兵命中率打折数据源</summary>
        public float StealthFactor =>
            (Time.time < _stealthPulseUntil ? 0.45f : 0f)
            + (_prog != null ? _prog.GetStealthFactor() : 0f);

        /// <param name="form">僵尸形态：Normal=普通 / Mother=母体（NecroZomb 高模，HP 6000 / 伤 30 / 速 4，带技能）/ Terminator=终结者（终结者模式 Boss，20000 血金红高模）</param>
        /// <param name="classId">【生化Z】兵种（PRD v1.0 §3.2）—— 母体/终结者忽略此参数；
        /// 感染链新僵尸由 MatchController 按权重 Roll 传入</param>
        /// <param name="lightDmg">轻击伤害（&lt;0 走旧版单一 _attackDamage 路径 —— 生化Z 零波及）</param>
        /// <param name="heavyDmg">重击伤害（&lt;0 = 无重击概念，每次攻击都走轻击值）</param>
        /// <param name="buildVisual">【2026-12-05 优化】false = 只建逻辑/碰撞/成长数据，不实例化模型、
        /// 血条与 NavMeshAgent（玩家感染后的"僵尸替身"用 —— 替身不可见，旧版完整生成属于纯浪费）</param>
        public static ZombieEnemy Create(Transform parent, Vector3 position,
            ZombieForm form, FpsPlayerController player, BiochemicalMatchBase match,
            ZombieClassId classId = ZombieClassId.Normal, float lightDmg = -1f, float heavyDmg = -1f,
            bool buildVisual = true, bool asHound = false)
        {
            // 空根节点 —— 碰撞/寻路/逻辑都挂根上，模型只做视觉子物体
            var go = new GameObject(form switch
            {
                ZombieForm.Mother => "Zombie_Mother",
                ZombieForm.Terminator => "Zombie_Terminator",
                ZombieForm.Evolved => "Zombie_Evolved",
                _ => "Zombie",
            });
            go.transform.SetParent(parent, false);
            go.transform.position = position;

            // 小地图隐藏层 —— 俯视相机 cullingMask 排除该层，僵尸不出现在小地图上
            int hidden = LayerMask.NameToLayer("MinimapHidden");
            if (hidden >= 0) go.layer = hidden;

            // 【生化Z】兵种缩放系数（芭比小体型更难被点中 / 屠夫大块头）——
            // 【2026-12-11】三档统一体型：普通=兵种体型 / 进化×1.10 / 母体×1.22（终结者维持原口径）
            var cls = form == ZombieForm.Terminator ? default : BioZConfig.GetClass(classId);
            float bodyScale = BodyScaleFor(form, cls);
            float hitScale = form == ZombieForm.Terminator ? 1f : bodyScale;

            // 根胶囊碰撞体 —— 准星射线命中判定靠它（模型子碰撞体创建时全部移除）
            // 【2026-11 修穿模】半径与体型对齐：旧值偏小（0.34）→ 模型肩宽超出胶囊，
            // 贴身时视觉互相插进对方身体。
            var col = go.AddComponent<CapsuleCollider>();
            float colHeight = form switch
            {
                ZombieForm.Terminator => 2.2f,
                ZombieForm.Mother => 2.02f,
                ZombieForm.Evolved => 1.95f,
                _ => 1.85f,
            };
            float colRadius = form switch
            {
                ZombieForm.Terminator => 0.62f,
                ZombieForm.Mother => 0.52f,
                ZombieForm.Evolved => 0.46f,
                _ => 0.44f,
            };
            col.radius = colRadius * hitScale;
            col.height = colHeight * hitScale;
            col.center = new Vector3(0f, col.height * 0.5f, 0f);

            // 寻路移动 —— NavMeshAgent 接管位移；agent 与 collider 可共存
            // 轻量替身（buildVisual=false）不需要寻路 —— 跳过组件与吸附开销
            NavMeshAgent agent = null;
            if (buildVisual)
            {
                agent = go.AddComponent<NavMeshAgent>();
                agent.acceleration = 7f;
                agent.stoppingDistance = 1.0f;   // 允许贴到 1.8m 攻击距离内
                agent.baseOffset = 0f;           // pivot 在脚底 —— 默认 1.0 会浮空并触发网面拽回闪回
                agent.updateUpAxis = true;       // 【2026-11 修"浮空行走"】false 会冻结 Y ——
                                                 // 从高处网面走到低处时飘在空中（baseOffset 修正后不再需要）
                agent.updateRotation = false;    // 姿态由本类程序化动画接管（前倾叠加基准朝向）
                agent.enabled = MapNavMeshBaker.IsReady;
                if (agent.enabled)
                {
                    if (BotPerception.SampleNavPoint(position, out var navPos)) agent.Warp(navPos);
                    else agent.enabled = false;   // 吸附失败 —— 降级直线，不在网面外抽风
                }
            }

            var zombie = go.AddComponent<ZombieEnemy>();
            zombie._isHound = asHound;   // 必须在 BuildBody 前写入，才能选到地狱犬模型与对应动画状态
            zombie.Init(form, player, match, agent, classId, lightDmg, heavyDmg, buildVisual);
            return zombie;
        }

        private void Init(ZombieForm form, FpsPlayerController player,
            BiochemicalMatchBase match, NavMeshAgent agent, ZombieClassId classId,
            float lightDmg = -1f, float heavyDmg = -1f, bool buildVisual = true)
        {
            _form = form;
            _isMother = form == ZombieForm.Mother;
            _match = match;
            _agent = agent;
            _rootCol = GetComponent<CapsuleCollider>();   // 【2026-12-11】视觉去穿插用（根胶囊）
            if (_rootCol != null) _baseColliderCenter = _rootCol.center;
            // 【2026-12-16】僵尸与玩家物理互不推动：忽略碰撞只影响物理推挤，
            // 准星射线仍命中；贴体不重叠由下方 ClampToPlayer 只挪僵尸保证。
            var pcRef = player != null ? player : FpsPlayerController.Instance;
            if (pcRef != null) IgnorePlayerPush(pcRef.BodyCollider);
            _flankOffset = Random.Range(-6f, 6f);   // 【Unity 铁律】Random.Range 禁止在字段初始化器
            _siegeOrbitAngle = Random.Range(0f, 360f);   // 垂直追击包围方位错开
            // 【2026-12-06 修群体僵死】NavMesh 避让优先级错开（0=最高，99=最低）——
            // 全员默认 50 时，一个停下的僵尸会和后方同级代理互相卡住。
            if (_agent != null)
            {
                _baseAvoidancePriority = Random.Range(30, 70);
                _agent.avoidancePriority = _baseAvoidancePriority;
            }

            // 等级数值 —— 【2026-12-06 三级形态】普通 / 进化 / 母体，血量、速度、伤害逐级提升。
            // 实际血量还要乘兵种 hpMul（感染者1.0 / 芭比0.6 / 屠夫2.0 / 术尸1.3）
            _maxHp = form switch
            {
                ZombieForm.Terminator => BioZConfig.TerminatorHp,
                ZombieForm.Mother => BioZConfig.MotherZombieHp,
                ZombieForm.Evolved => BioZConfig.EvolvedZombieHp,
                _ => BioZConfig.NormalZombieHp,
            };
            _hp = _maxHp;
            _speed = form switch
            {
                ZombieForm.Terminator => BioZConfig.TerminatorSpeed,
                ZombieForm.Mother => BioZConfig.ZombieSpeedMother,
                ZombieForm.Evolved => BioZConfig.ZombieSpeedEvolved,
                _ => BioZConfig.ZombieSpeedNormal,
            };
            _attackDamage = form switch
            {
                ZombieForm.Terminator => BioZConfig.TerminatorLight,
                ZombieForm.Mother => 30f,
                ZombieForm.Evolved => 22f,
                _ => 15f,
            };

            // 【2026-12-03 轻重击】lightDmg>=0 时启用轻重击口径（终结者模式）；
            // <0 走旧版单一 _attackDamage（生化Z 零波及）
            if (lightDmg >= 0f)
            {
                _lightDamage = lightDmg;
                _heavyDamage = Mathf.Max(lightDmg, heavyDmg);
                _heavyEveryN = Mathf.Max(1, BioZConfig.TermZombieHeavyEveryN);
            }

            // 【生化Z】兵种家族（v1.0 §3.2）× 等级 × DDA 系数（v1.1 §5.2）—— 出生一次性结算。
            // 终结者是独立 Boss，不套四兵种；普通/进化/母体三阶都要乘家族倍率与家族体型/染色。
            if (form != ZombieForm.Terminator)
            {
                _classId = classId;
                _classDef = BioZConfig.GetClass(classId);
                _maxHp *= _classDef.hpMul;
                _hp = _maxHp;
                _speed *= _classDef.speedMul;
                _attackDamage *= _classDef.damageMul;
                if (match != null && match.Dda != null)
                {
                    _maxHp *= match.Dda.ZombieHpMul;
                    _hp = _maxHp;
                    _speed *= match.Dda.ZombieSpeedMul;
                }
                if (_classId == ZombieClassId.ShadowBarbie)
                    _stealthPulseNext = Time.time + Random.Range(4f, 8f);   // 出生错峰，防全场同步闪烁
            }

            // 【2026-12-03 技能开关】终结者模式无技能成长 —— BioZProgression 保留（被动聚合器
            // 30+ GetXxx 空字典天然中性），只关技能获取通道
            _prog = gameObject.AddComponent<BioZProgression>();
            if (match != null) _prog.SkillsEnabled = match.SupportsSkillProgression;
            _prog.Faction = SkillFaction.Zombie;
            _prog.IsPlayerControlled = false;
            _prog.HostTransform = transform;
            _prog.LevelCap = match != null ? match.CurrentLevelCap : BioZConfig.LevelCapBase;
            if (match != null && match.Dda != null) _prog.AiXpRateMul = match.Dda.AiXpRateMul;
            _baseMaxHp = _maxHp;   // 兵种×DDA 定装完成 —— 生命补液重算的基准
            _prog.HealHook = v => _hp = Mathf.Min(_maxHp, _hp + v);
            _prog.GetMaxHpHook = () => _maxHp;
            _prog.OnMaxHpGrew = RecomputeMaxHpFromSkills;   // 僵尸版生命补液：上限×层数并补等量当前血
            _prog.InCombatHook = () => Time.time - _lastDamagedTime < 5f;   // 再生"脱战 5s"口径
            // 【2026-12-06 用户规则】再生额外门禁：移动中 / 受伤后 5s 内 / 静止不足 5s 一律不回血。
            // 覆盖 ZombieEnemy 本体与玩家僵尸替身（替身 Update 不跑，_idleTimer 恒 0 → 不回血）。
            _prog.RegenAllowedHook = () =>
                !_isMovingNow
                && _idleTimer >= BioZConfig.ZombieRegenDelay
                && Time.time - _lastDamagedTime >= BioZConfig.ZombieRegenDelay;
            _prog.OnActiveActivated += OnZombieActiveFired;   // 粘液兽颅

            // 模型 / 动画（失败回退白盒胶囊，保证可玩）
            if (buildVisual)
            {
                BuildBody();
            }
            else
            {
                // 轻量替身 —— 无模型/血条/动画，仅有逻辑数值与成长数据
                _hasModel = false;
                _body = null;
                _animator = null;
                _renderers = null;
            }

            // _player 字段保留 —— 追击目标由 MatchController.GetNearestAliveMerc 动态返回，
            // 这里保存引用给 StompSkill 使用
            _player = player != null ? player.transform : null;

            // 母体技能 —— 按引用组合（效果写回本类的增益字段）
            if (_isMother)
            {
                _rageSkill = new RageSkill(this);
                _stompSkill = new StompSkill(this);
            }

            // 出生朝向玩家（视觉上"一看就是冲你来的"）
            if (_player != null)
            {
                Vector3 dir = _player.position - transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(dir);
            }
            _baseRot = transform.rotation;   // 水平朝向基准初始化
        }

        // ================================================================
        // 模型构建
        // ================================================================

        private void BuildBody()
        {
            Prewarm();   // 确保静态缓存已填充（正常由构建器提前预热）
            // 【2026-12-11 用户需求】四兵种各自模型 + 三档统一外观：
            //   感染者=Zombie_Man / 芭比·屠夫·术尸=兵种专属模型；
            //   普通/进化/母体共用同一模型，靠"体型 + 骨骼附着的局部病变"区分档位。
            //   NecroZomb_Mother 高模只保留给终结者模式 Boss。
            GameObject prefab = SpawnPrefab;
            if (prefab == null)
            {
                BuildFallbackCapsule();
                return;
            }

            // 【2026-12-05 对象池】优先复用池中骨架；池内模型已完成一次性初始化
            _body = AcquireBody(prefab, out bool fresh);
            _body.name = "Body";
            _body.transform.SetParent(transform, false);
            _body.transform.localPosition = Vector3.zero;
            _body.transform.localRotation = Quaternion.identity;
            _body.transform.localScale = Vector3.one;

            if (fresh)
            {
                // 模型自带碰撞体全部移除 —— 统一走根胶囊，避免头部/武器等子碰撞体导致命中面忽大忽小
                foreach (var c in _body.GetComponentsInChildren<Collider>(true)) Destroy(c);

                // 小地图隐藏层要递归下发 —— Layer 是逐 GameObject 的，只设根节点模型照样出现在小地图
                int hidden = LayerMask.NameToLayer("MinimapHidden");
                if (hidden >= 0)
                    foreach (var t in _body.GetComponentsInChildren<Transform>(true))
                        t.gameObject.layer = hidden;
            }

            _renderers = _body.GetComponentsInChildren<Renderer>(true);
            _handTintMul = new float[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                _handTintMul[i] = 1f;
                if (_renderers[i].gameObject.name == "z_hands")
                {
                    _handTintMul[i] = 1.35f;
                    // Autodesk Interactive 转 Standard 后关键字在运行时未随资源生效，这里补开一次
                    if (_renderers[i].sharedMaterial != null)
                        _renderers[i].sharedMaterial.EnableKeyword("_EMISSION");
                }
            }
            _animator = _body.GetComponentInChildren<Animator>(true);
            if (_animator != null)
            {
                // 位移由 NavMeshAgent 负责，根运动会让模型自己走出根节点（同佣兵口径）
                _animator.applyRootMotion = false;
                _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;   // 复位 LOD（UpdateLod 再按距离调整）
            }
            _walkOverrideApplied = EnsureWalkOverride(prefab, _animator);

            // 【2026-12-11 修"屠夫模型飘离血条/滑步"】记录"会被动画平移的模型根"绑定姿态：
            // 兵种专属模型的 Animator 挂在嵌套模型根上（ZombieButcher_OneHanded 等），
            // 其动画会把整体位移写进该节点的 localPosition（不走 Root Motion，applyRootMotion 拦不住）
            // → 模型整体漂离模型根，血条/配件仍挂在根上 → 看起来"分离"，切换片段又跳回（"瞬移"）。
            // LateUpdate 用 ClampMotionRootDrift 只把水平 XZ 夹回绑定位置（Y 不动，避免入土/悬浮）。
            _motionRoot = null;
            if (_animator != null && _animator.transform != _body.transform)
            {
                Transform at = _animator.transform;
                if (fresh || !_motionRootBindByPrefab.TryGetValue(prefab, out _motionRootBindPos))
                {
                    _motionRootBindPos = at.localPosition;
                    _motionRootBindByPrefab[prefab] = _motionRootBindPos;
                }
                _motionRoot = at;
            }

            // 人形优先使用 Avatar 映射；Generic 骨架只接受明确的头骨，不用头顶末端骨兜底。
            _headBone = null;
            if (_animator != null && _animator.avatar != null && _animator.avatar.isHuman)
                _headBone = _animator.GetBoneTransform(HumanBodyBones.Head);
            if (_headBone == null)
                _headBone = FindHeadBone(_body.transform);
            if (_headBone != null)
                _headAxesInBone = Quaternion.Inverse(_headBone.rotation) * _body.transform.rotation;

            // 【2026-12-13】髋骨兜底：若动画把位移写在 Hips 上（而非模型根），
            // 用它的大漂移阈值做二次夹正（小幅摆胯保留）
            _hipsBone = null;
            if (_animator != null && _animator.avatar != null && _animator.avatar.isHuman)
                _hipsBone = _animator.GetBoneTransform(HumanBodyBones.Hips);
            if (_hipsBone != null) _hipsBindLocalPos = _hipsBone.localPosition;

            // 【2026-12-13 修"走路手臂乱摆"】缓存左右上臂骨（Humanoid 优先，Generic 按名字模糊找）
            CacheArmBones();

            // 【2026-12-16】三档统一外观 —— 体型 + 局部病变配件；全身不再染色/常驻发光
            float cs = BodyScaleFor(_form, _classDef);
            if (cs != 1f) _body.transform.localScale = Vector3.one * cs;
            _bodyScale = cs;   // 逻辑体型（等级/兵种）—— 爆头半径与高度带按它缩放
            // 普通/进化/母体保持模型原贴图色；终结者是独立 Boss，沿用金红识别色
            _baseColor = _form == ZombieForm.Terminator
                ? new Color(0.95f, 0.55f, 0.08f)
                : Color.white;
            ApplyClassTint();
            BuildMutationKit(cs);

            SetupAnimStates();
            CacheAttackClipLength();
            _hasModel = true;
            BuildHpBar();
            // 两个模型都是标准角色资产：pivot 在脚底（绑定姿势 minY=0），
            // 无需运行时缩放/贴地 —— 动画中的 Renderer.bounds 会随姿势变化，按它校正反而会缩放错
        }

        // ================================================================
        // 【2026-12-02 用户需求】头顶血条（替代已删除的濒死全身闪烁）
        // ================================================================
        private Transform _hpBarRoot;
        private Vector3 _hpBarBaseLocalPos;     // 血条静止局部坐标（视觉去穿插时跟随模型偏移）
        private Transform _hpBarFill;
        private Renderer _hpBarFillRenderer;
        private float _hpBarLastRatio = -1f;
        private const float HpBarWidth = 0.85f;
        private const float HpBarInnerWidth = 0.81f;

        // ---- 【2026-12-05 卡顿/内存优化】血条共享资源 ----
        // 血条是每只僵尸都有的基础表现，旧实现每只 new Material ×2 + CreatePrimitive ×2，
        // 运行时创建的材质在 GameObject 销毁后不会自动回收 → 尸潮期内存与 GC 双涨。
        // 改为全局共享材质 + 共享四边面网格，颜色走 MaterialPropertyBlock（零材质克隆）。
        private static Shader _hpBarShader;
        private static Material _hpBarBgMaterial;
        private static Material _hpBarFillMaterial;
        private static Mesh _hpBarQuadMesh;
        private static Camera _cachedCamera;
        private MaterialPropertyBlock _hpBarMpb;

        private static Shader HpBarShader
        {
            get
            {
                if (_hpBarShader == null)
                {
                    _hpBarShader = Shader.Find("Unlit/Color");
                    if (_hpBarShader == null) _hpBarShader = Shader.Find("Sprites/Default");
                    if (_hpBarShader == null) _hpBarShader = Shader.Find("Standard");
                }
                return _hpBarShader;
            }
        }

        private static Material HpBarBgMaterial
        {
            get
            {
                if (_hpBarBgMaterial == null)
                    _hpBarBgMaterial = new Material(HpBarShader) { color = new Color(0.05f, 0.05f, 0.06f) };
                return _hpBarBgMaterial;
            }
        }

        private static Material HpBarFillMaterial
        {
            get
            {
                if (_hpBarFillMaterial == null)
                    _hpBarFillMaterial = new Material(HpBarShader) { color = new Color(0.9f, 0.2f, 0.16f) };
                return _hpBarFillMaterial;
            }
        }

        /// <summary>共享四边面网格（朝向 -Z，与 Unity 内置 Quad 一致）—— 替代每只 CreatePrimitive</summary>
        private static Mesh HpBarQuadMesh
        {
            get
            {
                if (_hpBarQuadMesh != null) return _hpBarQuadMesh;
                var mesh = new Mesh { name = "HpBarQuad" };
                mesh.vertices = new[]
                {
                    new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                    new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
                };
                mesh.uv = new[]
                {
                    new Vector2(0f, 0f), new Vector2(1f, 0f),
                    new Vector2(0f, 1f), new Vector2(1f, 1f)
                };
                mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
                mesh.RecalculateNormals();
                _hpBarQuadMesh = mesh;
                return _hpBarQuadMesh;
            }
        }

        /// <summary>缓存主相机（场景重建后自动重查）—— 避免每帧 Camera.main 的查找开销</summary>
        private static Camera CachedCamera
        {
            get
            {
                if (_cachedCamera == null) _cachedCamera = Camera.main;
                return _cachedCamera;
            }
        }

        private void BuildHpBar()
        {
            if (_hpBarRoot != null) return;
            var root = new GameObject("HpBar");
            root.transform.SetParent(transform, false);
            // 【2026-12-11】血条高度随档位体型走（芭比矮 / 屠夫高 / 母体更高），不再固定 2.05
            _hpBarBaseLocalPos = new Vector3(0f, Mathf.Max(1.3f, 2.05f * _bodyScale), 0f);
            root.transform.localPosition = _hpBarBaseLocalPos;

            CreateBarQuad("Bg", root.transform, HpBarBgMaterial,
                Vector3.zero, new Vector3(HpBarWidth, 0.1f, 1f), out _);
            _hpBarFill = CreateBarQuad("Fill", root.transform, HpBarFillMaterial,
                new Vector3(0f, 0f, -0.01f), new Vector3(HpBarInnerWidth, 0.07f, 1f), out _hpBarFillRenderer);

            _hpBarRoot = root.transform;
            _hpBarLastRatio = -1f;
            UpdateHpBar();
        }

        /// <summary>创建血条四边面 —— 共享网格 + 共享材质，不再 CreatePrimitive / new Material</summary>
        private Transform CreateBarQuad(string name, Transform parent, Material sharedMaterial,
            Vector3 localPos, Vector3 localScale, out Renderer renderer)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = HpBarQuadMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = sharedMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            renderer = mr;
            return go.transform;
        }

        /// <summary>血条比例刷新（血量变化时调用；比例未变则跳过）</summary>
        private void UpdateHpBar()
        {
            if (_hpBarFill == null) return;
            float ratio = Mathf.Clamp01(_hp / Mathf.Max(1f, _maxHp));
            if (Mathf.Abs(ratio - _hpBarLastRatio) < 0.002f) return;
            _hpBarLastRatio = ratio;
            Vector3 s = _hpBarFill.localScale;
            s.x = HpBarInnerWidth * ratio;
            _hpBarFill.localScale = s;
            // 左对齐收缩（填充块向左贴边）
            Vector3 p = _hpBarFill.localPosition;
            p.x = -(HpBarInnerWidth * (1f - ratio)) * 0.5f;
            _hpBarFill.localPosition = p;
            if (_hpBarFillRenderer != null)
            {
                // 满血偏绿 → 低血偏红（MaterialPropertyBlock，不克隆材质）
                if (_hpBarMpb == null) _hpBarMpb = new MaterialPropertyBlock();
                _hpBarFillRenderer.GetPropertyBlock(_hpBarMpb);
                Color c = Color.Lerp(new Color(0.92f, 0.16f, 0.12f),
                    new Color(0.35f, 0.9f, 0.3f), Mathf.Clamp01(ratio * 1.4f));
                _hpBarMpb.SetColor(MainColorId, c);
                _hpBarMpb.SetColor(BaseColorId, c);
                _hpBarFillRenderer.SetPropertyBlock(_hpBarMpb);
            }
        }

        /// <summary>血条朝向摄像机（世界空间 billboard）</summary>
        private void FaceHpBarToCamera()
        {
            if (_hpBarRoot == null) return;
            Camera cam = CachedCamera;
            if (cam == null) return;
            _hpBarRoot.rotation = Quaternion.LookRotation(_hpBarRoot.position - cam.transform.position, Vector3.up);
        }

        /// <summary>【2026-12-16】模型原色优先 —— 普通/进化/母体统一白色不染色，
        /// 全身不再常驻自发光；终结者仍是独立 Boss，保留金红识别色。
        /// 走 MaterialPropertyBlock，不克隆运行时材质，尸潮期数量不线性上涨。</summary>
        private void ApplyClassTint()
        {
            if (_renderers == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                float mul = _handTintMul != null && i < _handTintMul.Length ? _handTintMul[i] : 1f;
                Color tint = _baseColor * mul;
                _mpb.SetColor(MainColorId, tint);
                _mpb.SetColor(BaseColorId, tint);
                _mpb.SetColor(EmissionColorId, mul > 1f ? HandEmissionLift : Color.black);
                r.SetPropertyBlock(_mpb);
            }
        }

        // ================================================================
        // 【2026-12-16】档位病变外观 —— 进化/母体不染色，靠骨骼附着的局部病变识别：
        //   进化=眼部/胸口暗紫微光 + 双肩少量骨刺；母体=暗金微光 + 更多骨刺 + 头顶骨冠。
        // 配件挂在头骨/脊柱骨上，随走/攻击动画一起动；共享材质，尸潮期不克隆材质。
        // ================================================================
        private void RemoveMutationKit()
        {
            if (_mutationRoots.Count == 0) return;
            for (int i = 0; i < _mutationRoots.Count; i++)
            {
                Transform root = _mutationRoots[i];
                if (root == null) continue;
                root.gameObject.SetActive(false);   // 池复用同帧不出现双份配件
                Destroy(root.gameObject);
            }
            _mutationRoots.Clear();
        }

        private void BuildMutationKit(float bodyScale)
        {
            RemoveMutationKit();
            if (_form != ZombieForm.Evolved && _form != ZombieForm.Mother) return;
            bool mother = _form == ZombieForm.Mother;
            Material glowMat = mother ? MotherMutationMaterial : EvolvedMutationMaterial;
            Material woundMat = MutationWoundMaterial;
            Material boneMat = MutationBoneMaterial;
            if (glowMat == null || woundMat == null || boneMat == null || _body == null) return;

            // 模型自身尺寸/兵种缩放差异较大：用实际渲染高度折算成身体局部坐标（未缩放口径）
            float top = 1.85f;
            if (_renderers != null && _renderers.Length > 0)
            {
                bool has = false;
                Bounds b = default;
                for (int i = 0; i < _renderers.Length; i++)
                {
                    var r = _renderers[i];
                    if (r == null) continue;
                    if (!has) { b = r.bounds; has = true; }
                    else b.Encapsulate(r.bounds);
                }
                if (has && b.size.y > 0.5f)
                    top = Mathf.Clamp((b.max.y - _body.transform.position.y) / Mathf.Max(0.01f, bodyScale), 1.0f, 3.2f);
            }

            Transform head = _headBone;
            Transform torso = FindMutationAnchor();
            if (head == null && torso == null) return;

            if (head != null)
            {
                Transform eyeRoot = CreateMutationRoot("MutationEyes", head);
                float eyeY = top * 0.925f;
                float eyeSize = mother ? 0.046f : 0.038f;
                CreateMutationPiece(eyeRoot, "EyeGlowL", head, PrimitiveType.Sphere,
                    new Vector3(-0.064f, eyeY, 0.125f), Quaternion.identity,
                    new Vector3(eyeSize, eyeSize * 0.45f, eyeSize * 0.18f), glowMat);
                CreateMutationPiece(eyeRoot, "EyeGlowR", head, PrimitiveType.Sphere,
                    new Vector3(0.064f, eyeY, 0.125f), Quaternion.identity,
                    new Vector3(eyeSize, eyeSize * 0.45f, eyeSize * 0.18f), glowMat);

                if (mother)
                {
                    // 头顶骨冠代替原来的发光光环，脏骨色小而贴头
                    CreateMutationPiece(eyeRoot, "CrownMid", head, PrimitiveType.Capsule,
                        new Vector3(0f, top * 0.985f, 0.01f), Quaternion.identity,
                        new Vector3(0.026f, 0.072f, 0.026f), boneMat);
                    CreateMutationPiece(eyeRoot, "CrownL", head, PrimitiveType.Capsule,
                        new Vector3(-0.070f, top * 0.97f, 0f), Quaternion.Euler(0f, 0f, 16f),
                        new Vector3(0.023f, 0.058f, 0.023f), boneMat);
                    CreateMutationPiece(eyeRoot, "CrownR", head, PrimitiveType.Capsule,
                        new Vector3(0.070f, top * 0.97f, 0f), Quaternion.Euler(0f, 0f, -16f),
                        new Vector3(0.023f, 0.058f, 0.023f), boneMat);
                }
            }

            if (torso != null)
            {
                Transform torsoRoot = CreateMutationRoot("MutationSpikes", torso);
                float chestY = top * 0.66f;
                // 胸口裂口做成细小暗红裂痕，不再是一整块发光贴片
                CreateMutationPiece(torsoRoot, "WoundL", torso, PrimitiveType.Sphere,
                    new Vector3(-0.035f, chestY, 0.142f), Quaternion.Euler(0f, 0f, 22f),
                    new Vector3(0.05f, 0.012f, 0.008f), woundMat);
                CreateMutationPiece(torsoRoot, "WoundR", torso, PrimitiveType.Sphere,
                    new Vector3(0.035f, chestY - 0.02f, 0.142f), Quaternion.Euler(0f, 0f, -22f),
                    new Vector3(0.05f, 0.012f, 0.008f), woundMat);
                if (mother)
                {
                    CreateMutationPiece(torsoRoot, "WoundMid", torso, PrimitiveType.Sphere,
                        new Vector3(0f, chestY - 0.055f, 0.142f), Quaternion.identity,
                        new Vector3(0.045f, 0.011f, 0.008f), woundMat);
                }

                float spikeY = top * 0.74f;
                float spikeLen = mother ? 0.12f : 0.085f;
                float spikeRad = mother ? 0.033f : 0.028f;
                CreateMutationPiece(torsoRoot, "SpineL", torso, PrimitiveType.Capsule,
                    new Vector3(-0.19f, spikeY, -0.06f), Quaternion.Euler(-18f, 0f, 18f),
                    new Vector3(spikeRad, spikeLen, spikeRad), boneMat);
                CreateMutationPiece(torsoRoot, "SpineR", torso, PrimitiveType.Capsule,
                    new Vector3(0.19f, spikeY, -0.06f), Quaternion.Euler(-18f, 0f, -18f),
                    new Vector3(spikeRad, spikeLen, spikeRad), boneMat);
                if (mother)
                {
                    CreateMutationPiece(torsoRoot, "SpineBackL", torso, PrimitiveType.Capsule,
                        new Vector3(-0.10f, spikeY + 0.08f, -0.09f), Quaternion.Euler(-26f, 0f, 12f),
                        new Vector3(0.030f, 0.11f, 0.030f), boneMat);
                    CreateMutationPiece(torsoRoot, "SpineBackR", torso, PrimitiveType.Capsule,
                        new Vector3(0.10f, spikeY + 0.08f, -0.09f), Quaternion.Euler(-26f, 0f, -12f),
                        new Vector3(0.030f, 0.11f, 0.030f), boneMat);
                }
            }
        }

        /// <summary>病变骨刺挂点：Humanoid 用胸/脊柱骨，Generic 按骨名兜底，最后退回模型根。</summary>
        private Transform FindMutationAnchor()
        {
            if (_animator != null && _animator.avatar != null && _animator.avatar.isHuman)
            {
                Transform chest = _animator.GetBoneTransform(HumanBodyBones.Chest);
                if (chest != null) return chest;
                Transform spine = _animator.GetBoneTransform(HumanBodyBones.Spine);
                if (spine != null) return spine;
            }
            if (_body != null)
            {
                var all = _body.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < all.Length; i++)
                    if (all[i].name.IndexOf("chest", System.StringComparison.OrdinalIgnoreCase) >= 0) return all[i];
                for (int i = 0; i < all.Length; i++)
                    if (all[i].name.IndexOf("spine", System.StringComparison.OrdinalIgnoreCase) >= 0) return all[i];
            }
            return _body != null ? _body.transform : null;
        }

        private Transform CreateMutationRoot(string name, Transform bone)
        {
            var go = new GameObject(name);
            go.layer = gameObject.layer;
            go.transform.SetParent(bone, false);
            _mutationRoots.Add(go.transform);
            return go.transform;
        }

        /// <summary>把"身体局部坐标"换算到骨骼局部坐标；头骨/胸骨轴向各模型不同，不能直接写死。</summary>
        private void CreateMutationPiece(Transform parent, string name, Transform bone,
            PrimitiveType primitive, Vector3 bodyLocalPos, Quaternion bodyLocalRot,
            Vector3 bodyLocalScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(primitive);
            go.name = name;
            var c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = bone.InverseTransformPoint(_body.transform.TransformPoint(bodyLocalPos));
            go.transform.localRotation = Quaternion.Inverse(bone.rotation) * _body.transform.rotation * bodyLocalRot;
            go.transform.localScale = bodyLocalScale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private static Material EvolvedMutationMaterial
        {
            get
            {
                if (_evolvedMutationMat == null)
                    _evolvedMutationMat = CreateAccessoryMaterial(EvolvedMutationGlow);
                return _evolvedMutationMat;
            }
        }

        private static Material MotherMutationMaterial
        {
            get
            {
                if (_motherMutationMat == null)
                    _motherMutationMat = CreateAccessoryMaterial(MotherMutationGlow);
                return _motherMutationMat;
            }
        }

        private static Material MutationWoundMaterial
        {
            get
            {
                if (_mutationWoundMat == null)
                    _mutationWoundMat = CreateAccessoryMaterial(MutationWoundColor);
                return _mutationWoundMat;
            }
        }

        private static Material MutationBoneMaterial
        {
            get
            {
                if (_mutationBoneMat == null)
                {
                    Shader sh = Shader.Find("Standard");
                    if (sh == null) sh = Shader.Find("Unlit/Color");
                    _mutationBoneMat = new Material(sh);
                    if (_mutationBoneMat.HasProperty(MainColorId))
                        _mutationBoneMat.SetColor(MainColorId, new Color(0.34f, 0.30f, 0.26f));
                }
                return _mutationBoneMat;
            }
        }

        private static Material CreateAccessoryMaterial(Color c)
        {
            Shader sh = Shader.Find("Unlit/Color");
            if (sh == null) sh = Shader.Find("Standard");
            var m = new Material(sh);
            if (m.HasProperty(MainColorId)) m.SetColor(MainColorId, c);
            return m;
        }

        // ================================================================
        // 【2026-12-06 爆头判定】头骨锚点 + 射线近距
        // ================================================================

        /// <summary>【2026-12-09】优先取"真正的头骨"（不再用宽泛的包含匹配，避免先命中 HeadTop/HeadNub）</summary>
        private static Transform FindHeadBone(Transform root)
        {
            var all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t == null) continue;
                string n = t.name;
                int ns = n.LastIndexOf(':');
                if (ns >= 0) n = n.Substring(ns + 1);
                if (n.Equals("head", System.StringComparison.OrdinalIgnoreCase)
                    || n.Equals("mixamorigHead", System.StringComparison.OrdinalIgnoreCase)
                    || n.EndsWith(" head", System.StringComparison.OrdinalIgnoreCase)
                    || n.EndsWith("_head", System.StringComparison.OrdinalIgnoreCase))
                    return t;
            }
            return null;
        }

        // 保存模型朝向相对于头骨的旋转；不同 Avatar 的头骨局部轴不一定一致。
        private Quaternion _headAxesInBone;

        /// <summary>计算独立于身体胶囊的头部椭球命中距离，射线方向须为单位向量。</summary>
        internal bool TryRaycastHead(Vector3 origin, Vector3 direction, float limit, out float distance)
        {
            distance = 0f;
            if (_headBone == null || IsDead || IsPlayerProxy || !isActiveAndEnabled) return false;

            // 【2026-12-16 修"瞄头不暴击/头顶上方误判"】头骨骨点本身已接近颅腔中心：
            // 旧版再沿头轴 +0.10m 把判定球抬高约一个头部半径，实测可见头部下半段
            // (mesh 1.35~1.75m) 只有 1.50m 以上算爆头，而头顶上方 1.80m 空处反而算。
            // 现在直接以骨点为球心，仅保留少量前向偏移；高度半径略放大覆盖完整可见头部。
            Quaternion axes = _headBone.rotation * _headAxesInBone;
            float scale = Mathf.Max(0.01f, _bodyScale);
            Vector3 center = _headBone.position + axes * (new Vector3(0f, 0f, 0.025f) * scale);
            Quaternion inverse = Quaternion.Inverse(axes);
            Vector3 radii = new Vector3(0.135f, 0.20f, 0.155f) * scale;
            Vector3 p = inverse * (origin - center);
            Vector3 d = inverse * direction;
            // 归一到单位球求交；参数仍是原射线的世界距离，可直接和墙体距离比较。
            p = new Vector3(p.x / radii.x, p.y / radii.y, p.z / radii.z);
            d = new Vector3(d.x / radii.x, d.y / radii.y, d.z / radii.z);
            float a = Vector3.Dot(d, d);
            float b = Vector3.Dot(p, d);
            float c = Vector3.Dot(p, p) - 1f;
            if (c <= 0f) return limit > 0f;
            float discriminant = b * b - a * c;
            if (discriminant < 0f || b >= 0f) return false;
            distance = (-b - Mathf.Sqrt(discriminant)) / a;
            return distance >= 0f && distance < limit;
        }

        /// <summary>素材缺失时的旧白盒胶囊（保留原配色与受击白闪手感）</summary>
        private void BuildFallbackCapsule()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "Body";
            _bodyScale = 1f;   // 白盒回退不套用模型导入缩放
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, _isMother ? 1.1f : 0.95f, 0f);
            go.transform.localScale = _isMother
                ? new Vector3(1.0f, 2.2f, 1.0f)
                : new Vector3(0.8f, 1.9f, 0.8f);
            var fallbackCol = go.GetComponent<Collider>();
            if (fallbackCol != null) Destroy(fallbackCol);

            var color = _isMother ? new Color(0.6f, 0.08f, 0.06f) : new Color(0.15f, 0.35f, 0.12f);
            bool urpActive = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            var shader = Shader.Find(urpActive ? "Universal Render Pipeline/Lit" : "Standard");
            var mat = new Material(shader) { color = color };
            _fallbackRenderer = go.GetComponent<Renderer>();
            _fallbackRenderer.material = mat;
            _baseColor = color;

            _renderers = new[] { _fallbackRenderer };
            _handTintMul = new float[_renderers.Length];
            _body = go;
            _hasModel = false;
            BuildHpBar();
        }

        /// <summary>【2026-12-11】是否使用兵种专属控制器（标准状态名 Idle/Walk/Attack/Death）。
        /// 感染者家族走 Zombie_Man（Humanoid 状态名），终结者走 NecroZomb。</summary>
        private bool UsesClassController =>
            _form != ZombieForm.Terminator &&
            _classId != ZombieClassId.Normal &&
            _cachedClassPrefabs.ContainsKey(_classId);

        private void SetupAnimStates()
        {
            if (_isHound)
            {
                // 地狱犬（Generic 骨架，动画状态名与 clip 同名）
                _idleState = "Idle_1";
                _walkState = "Run";
                _attackState = "Attack_1";
                _hitState = null;   // 撕咬不被受击打断；受击仍走白闪/血雾
                _dieState = "death_1";
                _fakeDeathFall = false;
            }
            else if (_form == ZombieForm.Terminator)
            {
                // NecroZomb（Generic 骨架）—— 仅终结者模式 Boss
                _idleState = "NecroZomb_Idle1_";
                _walkState = "NecroZomb_Run1";
                _attackState = "NecroZomb_Hit1";
                _hitState = "NecroZomb_GetHit1";
                _dieState = "NecroZomb_Dead1";
                _fakeDeathFall = false;
            }
            else if (UsesClassController)
            {
                // 兵种专属控制器统一使用标准状态名（Idle/Walk/Attack/Hit/Death）
                _idleState = "Idle";
                _walkState = "Walk";
                _attackState = "Attack";
                _hitState = null;   // 命中只走白闪/血雾，避免长受击片段打断挥击
                _dieState = "Death";
                _fakeDeathFall = false;
            }
            else
            {
                // Zombie_Man（Humanoid）—— Strike 是挥击、Damage 是受击，无独立死亡动作
                _idleState = "Idle 01";
                _walkState = "Walk fwd 01";
                _attackState = "Strike 01";
                // 【2026-12-05 修"僵尸躺着移动/打一下站起来"】Zombie_Man 的 Damage
                // 是 149 帧（约 5 秒）的倒地→起身长片段，不是 0.28s 受击抽搐。
                // 旧逻辑每次中弹都播 Damage：AI 仍在移动 → 模型躺着平移；
                // 再次中弹又从第 0 帧（站立）重播 → 表现为"打一下立刻站起来"。
                // 存活受击不再播这个长片段，只保留白闪/血雾/击退；死亡才用 Damage 倒地。
                _hitState = null;
                _dieState = "Damage";
                _fakeDeathFall = true;   // Zombie_Man 无真实倒地剪辑 → 程序化侧倒
            }
        }

        /// <summary>
        /// 【2026-12-06 攻击动画修复】缓存攻击片段真实时长 —— 旧代码固定只给 0.35/0.5s，
        /// 而 Strike 01 有 68 帧（约 2.3s），挥击只播了抬手就被切回 Walk。
        /// </summary>
        private void CacheAttackClipLength()
        {
            _attackClipLength = 0f;
            if (_animator == null || _animator.runtimeAnimatorController == null) return;
            AnimationClip[] clips = _animator.runtimeAnimatorController.animationClips;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null && clips[i].name == _attackState)
                {
                    _attackClipLength = clips[i].length;
                    break;
                }
            }
            if (_attackClipLength <= 0.01f) _attackClipLength = 0f;   // 找不到 → 用节奏兜底

            // 步行片段时长 —— 覆盖过就用踏步片段的真实时长（5.93s 的旧片段会让步频严重滞后）
            _walkClipLength = 0f;
            if (_walkOverrideApplied && _walkMotionClip != null)
            {
                _walkClipLength = _walkMotionClip.length;
            }
            else if (_animator != null && _animator.runtimeAnimatorController != null)
            {
                clips = _animator.runtimeAnimatorController.animationClips;
                for (int i = 0; i < clips.Length; i++)
                {
                    if (clips[i] != null && clips[i].name == _walkState)
                    {
                        _walkClipLength = clips[i].length;
                        break;
                    }
                }
            }
            // 【TEMP 验证】兵种专属模型的步行片段状态（确认"踏步覆盖"是否生效，验证后可删）
            if (_classId != ZombieClassId.Normal)
                Debug.Log($"[ZWalk] {name}({DisplayName}) 覆盖={_walkOverrideApplied} " +
                    $"踏步片段={(_walkMotionClip != null ? _walkMotionClip.name : "null")} " +
                    $"步长={_walkClipLength:F2}s 状态名={_walkState} " +
                    $"控制器={(_animator != null && _animator.runtimeAnimatorController != null ? _animator.runtimeAnimatorController.name : "null")}");
        }

        /// <summary>
        /// 【2026-12-06 攻击动画修复】每次出手主动从头播放攻击状态，并按攻击节奏压缩时长，
        /// 保证"一次出手 = 一次完整挥击"，且连续出手也能重新起播（CrossFadeTo 对同状态会 early-return）。
        /// </summary>
        private void PlayAttackAnimation(float interval)
        {
            if (_animator == null || _animator.runtimeAnimatorController == null) return;
            if (string.IsNullOrEmpty(_attackState)) return;

            interval = Mathf.Max(0.2f, interval);
            float clipLen = _attackClipLength > 0.05f ? _attackClipLength : interval;

            _attackAnimSpeed = Mathf.Clamp(clipLen / interval, 0.8f, 4f);
            _animator.speed = _attackAnimSpeed;
            _animator.Play(_attackState, 0, 0f);   // 强制从头播（连续出手不会卡在末帧）
            _currentAnimState = _attackState;
            _attackAnimUntil = Time.time + interval;
        }

        // ================================================================
        // 主循环
        // ================================================================

        private void OnEnable()
        {
            // 嘶吼集结 —— 感染爆发点吸引远处僵尸合流（P3 感染链协同）
            _onRoar = e =>
            {
                if (Vector3.Distance(transform.position, e.position) <= e.radius)
                {
                    _rallyPos = e.position;
                    _rallyTime = Time.time;
                }
            };
            _unsubRoar = EventBus.Subscribe(_onRoar);
        }

        private void OnDisable()
        {
            _unsubRoar?.Invoke();
            _unsubRoar = null;
        }

        private void Update()
        {
            if (_state == State.Die) return;   // 尸体不思考

            // 【2026-11 暂停门禁】与玩家/BOT 同款 —— 暂停中不追不挠不决策
            if (GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Paused) return;

            // 【2026-12-09 用户需求】重生出生保护 1 秒 —— 模型已出现但站定不行动：
            // 不追击、不攻击、不释放主动技能（受击免疫由 TakeDamage/AddKnockback 拦截）；
            // 只保留动画/脚步/血条等视觉刷新，避免"无敌期间还站着挠人"。
            if (IsSpawnInvulnerable)
            {
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh) _agent.isStopped = true;
                _state = State.Idle;
                _stateTimer = 0.2f;
                ApplyHitFeedback();
                UpdateAnimator();
                UpdateFootsteps();
                UpdateLod();
                _lean = Mathf.MoveTowards(_lean, 0f, 120f * Time.deltaTime);
                transform.rotation = _baseRot;
                return;
            }

            UpdateHop();    // 翻越跳跃视觉（进行中才工作）
            UpdateBracePose();   // 【2026-12-09 人梯】垫脚蹲姿（仅被选为底座时）
            CheckStuck();   // 卡死检测 → Warp 翻越障碍（僵尸同样会被 Z 箱/路障卡住）
            // 【2026-11 修"堆叠走路"】位置级分离 —— 10Hz + 随机错帧。
            // WithSeparation 只调目的地且攻击 isStopped 时失效；这里全状态推开重叠个体
            // 【2026-12-14】跳跃期间位移完全由 UpdateHop 控制，分离/让位不能抢 root
            if (_hopTime <= 0f && !_pendingLeap)
            {
                _sepTimer -= Time.deltaTime;
                if (_sepTimer <= 0f)
                {
                    _sepTimer = 0.1f + Random.Range(0f, 0.05f);
                    SeparateNow();
                }
            }

            // 【生化Z】兵种固有技能 + 重击击退推进
            UpdateClassInnate();
            UpdateKnockback();
            UpdateStaticRegen();   // 【2026-12-03】静止回血（两套生化模式共用）
            TickPassiveSkills(Time.deltaTime);   // 猎犬召唤计时
            UpdateSkillVisuals();                // 【2026-12-11】技能增益期间的脚下拖尾

            // 【2026-12-06】硬直结束 → 还原 NavMesh 避让优先级（硬直期间为 99，让其他人先走）
            if (_staggerUntil > 0f && Time.time >= _staggerUntil)
            {
                _staggerUntil = 0f;
                if (_agent != null && _agent.enabled) _agent.avoidancePriority = _baseAvoidancePriority;
            }

            // 【2026-12-06 三级形态】进化级 / 母体级的 G 键主动技能 —— BOT 按概率自动释放
            // （玩家控制的僵尸替身走 FpsPlayerController 的按键入口，这里只服务 AI）
            _skillGCheckTimer -= Time.deltaTime;
            if (_skillGCheckTimer <= 0f && _form != ZombieForm.Normal)
            {
                _skillGCheckTimer = 2f;
                if (!IsPlayerProxy && SkillGReady && Random.value < BioZConfig.AiZombieGSkillChance)
                    ActivateSkillG();
            }

            // ---- 母体技能时机（P3）：0.5s 节流统计"身边有几个佣兵"，不再 CD 好就无脑放 ----
            _skillCheckTimer -= Time.deltaTime;
            if (_skillCheckTimer <= 0f && _rageSkill != null)
            {
                _skillCheckTimer = 0.5f;
                _nearbyMercs = CountMercsNear(transform.position, 25f);
            }

            if (_rageSkill != null)
            {
                _rageSkill.Tick(Time.deltaTime);
                // Rage 时机 —— 25m 内活人 ≥2 就开（2026-12-11 由 ≥3 下调：
                // 中后期活人少时旧门槛永远不成立，母体狂暴形同不存在）
                if (_rageSkill.IsReady && _nearbyMercs >= 2) _rageSkill.TryActivate();
            }
            if (_stompSkill != null)
            {
                _stompSkill.Tick(Time.deltaTime);
                _stompAttemptTimer -= Time.deltaTime;
                if (_stompSkill.IsReady && _stompAttemptTimer <= 0f && _player != null)
                {
                    _stompAttemptTimer = 0.5f;   // 半秒试一次，打空不进冷却
                    // Stomp 时机 —— 【2026-12-11】旧条件"玩家 3.5m 内且身边还有 ≥2 佣兵"
                    // 在单人局/佣兵分散时永远不成立 → 改为双向 OR：
                    // 玩家进 4m 就踩（贴身压制），或玩家周围聚了 ≥2 人（范围技收益足够）
                    bool playerClose = HorizontalDistanceTo(_player.position) <= 4f;
                    bool crowdClose = CountMercsNear(_player.position, 3.5f) >= 2;
                    if (playerClose || crowdClose) _stompSkill.TryActivate();
                }
            }

            // 【2026-12-14】跳跃期间不跑寻路/攻击 —— agent.updatePosition 已关闭，
            // 让 Chase 继续 SetDestination/Move 会在落地时把 root 拉回旧路径，出现"瞬移回去"
            if (_hopTime <= 0f && !_pendingLeap)
            {
                switch (_state)
                {
                    case State.Idle:
                        _stateTimer -= Time.deltaTime;
                        if (_stateTimer <= 0f) _state = State.Chase;
                        _lean = Mathf.MoveTowards(_lean, 0f, 60f * Time.deltaTime);
                        break;

                    case State.Chase:
                        HandleChase();
                        break;

                    case State.Attack:
                        HandleAttack();
                        break;
                }
            }

            ApplyHitFeedback();
            UpdateAnimator();
            UpdateFootsteps();   // 【2026-12-06】僵尸脚步声（与玩家/佣兵共用真实脚步素材）
            UpdateLod();   // 【2026-12-05】远处关闭蒙皮更新（尸潮期的主要 CPU 开销之一）

            // 【2026-12-05】存活僵尸的身体根节点不应带侧倒旋转（侧倒只属于死亡演出）。
            // 旧版若某次受击触发了 Damage 倒地片段并被中断，_body 可能残留侧倒角，
            // 后续就会"躺着移动"。这里做兜底纠正：非死亡状态回到站立根姿态。
            if (_hasModel && _body != null
                && Quaternion.Angle(_body.transform.localRotation, Quaternion.identity) > 5f)
            {
                _body.transform.localRotation = Quaternion.identity;
            }

            // 姿态 = 水平基准朝向 × 前倾（每帧重算，不累积自旋）
            // 有模型时前倾角收小 —— 骨骼动画已经有前倾，根节点再压 28° 会像鞠躬
            float leanTarget = _state == State.Attack ? (_hasModel ? 8f : 28f)
                             : _state == State.Chase ? (_hasModel ? 4f : 12f)
                             : 0f;
            _lean = Mathf.MoveTowards(_lean, leanTarget, 120f * Time.deltaTime);
            transform.rotation = _baseRot * Quaternion.Euler(_lean, 0f, 0f);
            if (_hopTime <= 0f && Time.time < _lungeUntil)
                LungeMove(_baseRot * Vector3.forward * 3.5f * Time.deltaTime);

            // 【2026-12-04 修"碰撞推人"】贴体让位 —— 本帧移动结束后检查与玩家胶囊
            // 是否重叠，重叠则挪僵尸自己（玩家 CC 的 depenetration 不再被触发推人）。
            // 必须在移动之后执行，保证玩家下一帧 MoveSplit 前已让位。
            // 【2026-12-05 性能】从每帧降为 10Hz —— 该方法内部是 OverlapCapsuleNonAlloc
            // + 每个结果 3 次 GetComponentInParent，尸潮期每帧 N 只僵尸全量查询开销可观；
            // 玩家侧另有 FpsPlayerController 每帧调用 EjectFromPlayer 保证确定性让位。
            if (_hopTime <= 0f)
            {
                _clampTimer -= Time.deltaTime;
                if (_clampTimer <= 0f)
                {
                    _clampTimer = 0.1f;
                    // 【2026-12-16】用真实根胶囊（含视觉去穿插中心偏移）而非固定 SeparationRadius，
                    // 避免半径口径偏小导致玩家 CC 仍被挤开；只挪僵尸，不推玩家。
                    BotPerception.ClampToPlayer(_agent, transform, _rootCol);
                }
            }

            // 【2026-12-16】接触感染技能（机制型）：无需攻击，碰到人类即感染。
            TickTouchInfection();

            LogMoveDiagnostics();   // 【TEMP 取证】确认"模型/根节点/碰撞体不重合"的具体环节
        }

        // ===== [ZMove][TEMP] 运行时取证（排查屠夫"原地踏步/远距离感染/打模型打空"，验证后删除）=====
        private float _diagTimer;
        private Vector3 _diagLastPos;
        private int _diagCount;
        private int _dbgWarpCount;   // 【TEMP 取证】窗口内 Warp 次数

        private void LogMoveDiagnostics()
        {
            if (_isHound) return;
            if (_diagCount >= 8) return;
            _diagTimer -= Time.deltaTime;
            if (_diagTimer > 0f) return;
            _diagTimer = 2f;
            if (_diagCount == 0) { _diagLastPos = transform.position; }
            _diagCount++;

            Vector3 p = transform.position;
            Vector3 d = p - _diagLastPos; d.y = 0f;
            _diagLastPos = p;

            Vector3 bodyOff = _body != null ? _body.transform.position - p : Vector3.zero;
            Vector3 mrOff = _motionRoot != null ? _motionRoot.localPosition - _motionRootBindPos : Vector3.zero;
            Vector3 hipOff = _hipsBone != null ? _hipsBone.localPosition - _hipsBindLocalPos : Vector3.zero;
            // 【TEMP 诊断】未放到 NavMesh 上的 agent 读 velocity/speed/isStopped/path 会抛错，
            // 无网面场景（编辑器验证/烘焙失败降级）统一用 -1 占位，不再污染 Console
            bool agentReady = _agent != null && _agent.enabled && _agent.isOnNavMesh;
            float agentVel = agentReady ? _agent.velocity.magnitude : -1f;
            float agentSpeedSet = agentReady ? _agent.speed : -1f;
            bool stopped = agentReady && _agent.isStopped;
            float remain = agentReady ? _agent.remainingDistance : -1f;
            float stagger = Mathf.Max(0f, _staggerUntil - Time.time);
            Vector3 tp = GetChaseTargetPos();
            float distToTarget = tp == Vector3.zero ? -1f : HorizontalDistanceTo(tp);
            float vGap = tp == Vector3.zero ? 0f : (tp.y - p.y);
            string pathInfo = "无agent";
            if (agentReady)
                pathInfo = $"hasPath={_agent.hasPath} pending={_agent.pathPending} status={_agent.pathStatus} " +
                    $"dest=({_agent.destination.x:F1},{_agent.destination.y:F1},{_agent.destination.z:F1}) " +
                    $"cdest=({_chaseDest.x:F1},{_chaseDest.z:F1}) updPos={_agent.updatePosition}";

            Debug.Log($"[ZMove]{_diagCount} {name} cls={_classId} form={_form} 2s位移={d.magnitude:F2} " +
                $"agentVel={agentVel:F2} speed={agentSpeedSet:F2} stopped={stopped} 剩余={remain:F1} " +
                $"目标距={distToTarget:F2} vGap={vGap:F2} 状态={_state} 硬直={stagger:F2} 垂直={_targetUnreachable} " +
                $"警戒={_physicsBlockedTime:F2} warpN={_dbgWarpCount} " +
                $"pos=({p.x:F1},{p.y:F1},{p.z:F1}) tgt=({tp.x:F1},{tp.y:F1},{tp.z:F1}) {pathInfo} " +
                $"bodyOff=({bodyOff.x:F2},{bodyOff.z:F2}) motionRoot=({mrOff.x:F2},{mrOff.z:F2}) hips=({hipOff.x:F2},{hipOff.z:F2})");
            _dbgWarpCount = 0;
        }

        private float _clampTimer;
        private float _touchInfectTimer;   // 【2026-12-16】接触感染技能触碰判定节流（10Hz）
        private float _lodTimer;

        /// <summary>
        /// 【2026-12-13 修"远处模型停在原地 / 打模型打空 / 远距离感染"】
        /// 旧版 >40m 用 CullUpdateTransforms：它**只停止骨骼变换刷新，仍然用上一帧的骨骼矩阵渲染**，
        /// 模型会冻结在旧的世界位置，而根节点/碰撞体已经走远 →
        /// 玩家看到远处一个"假模型"，射线打它必然打空，真身却已经在身边挠人。
        /// 这里改为：60m 内完整动画；更远直接 CullCompletely（整只不画），
        /// 绝不保留"冻结的假模型"。性能收益与原方案基本一致（远处本来也不需要骨骼）。
        /// </summary>
        private void UpdateLod()
        {
            if (!_hasModel || _animator == null) return;
            _lodTimer -= Time.deltaTime;
            if (_lodTimer > 0f) return;
            _lodTimer = 0.5f;

            Camera cam = CachedCamera;
            if (cam == null) return;
            Vector3 d = cam.transform.position - transform.position;
            AnimatorCullingMode want = d.sqrMagnitude > 3600f   // 60m²
                ? AnimatorCullingMode.CullCompletely
                : AnimatorCullingMode.AlwaysAnimate;
            if (_animator.cullingMode != want) _animator.cullingMode = want;
        }

        /// <summary>出手前扑 —— agent 有碰撞滑移，降级模式直接推 transform</summary>
        private void LungeMove(Vector3 delta)
        {
            if (_agent != null && _agent.enabled) _agent.Move(delta);
            else
            {
                // 【2026-12-05】降级模式前扑也要防穿墙（含 MinimapHidden 边界墙）
                Vector3 next = transform.position + delta;
                if (!BotPerception.WorldCapsuleBlocked(transform.position + Vector3.up,
                        next + Vector3.up, 0.4f))
                    transform.position = next;
            }
        }

        // ================================================================
        // 【2026-11】卡死翻越 —— 与 MercAIController 同口径：
        // 1.2s 位移 < 0.35m 且追击未完成 = 被障碍挡住 → 侧前找网面点 Warp + 跳跃视觉
        // ================================================================

        private Vector3 _chaseDest;          // HandleChase 记录的当前追击目的地
        private float _stuckTimer;
        private Vector3 _stuckPos;
        private float _hopTime;
        private float _hopDur = 0.6f;        // 【2026-12-14】跳跃时长（按落差+水平距离自适应）
        private Vector3 _hopFrom;            // 跳跃起点（世界位置，根节点脚底）
        private Vector3 _hopTo;              // 跳跃终点（世界位置，根节点脚底）
        private float _hopArc = 0.9f;        // 抛物线抬升高度
        private bool _hopAgentUpdatePos = true;   // 跳跃前 agent.updatePosition，落地还原
        private bool _hopAgentSuspended;          // 人梯两段跳时避免第二段重复保存已暂停的状态
        private float _hopVisualSuppressUntil;    // 【2026-12-14】跳跃前后屏蔽脚下技能拖尾
        private Vector3 _bodyRestLocalPos;
        // ---- 【2026-12-11 修"感官穿墙/穿物体"】视觉去穿插 ----
        private CapsuleCollider _rootCol;      // 根胶囊（判定真实身体宽度）
        private Vector3 _baseColliderCenter;   // 命中胶囊的基准中心（视觉偏移叠加在它之上）
        private Vector3 _visualWallOffset;     // 贴墙时的视觉推离量；同步给胶囊，保证"看到哪打到哪"
        private float _depenTimer;             // 视觉去穿插节流
        private static readonly Collider[] _depenBuf = new Collider[16];
        private static GameObject _wallProbeGo;            // 隐藏的扩宽胶囊，用来算"含双臂"的推离量
        private static CapsuleCollider _wallProbeCol;
        private float _ledgeProbeTimer;      // 【2026-12-06】行进中主动探矮台
        private Vector3 _guardPos;           // 【2026-12-09】物理兜底扫掠：上一帧世界位置
        private bool _guardInit;             // 【2026-12-09】物理兜底是否已初始化
        private float _physicsBlockedTime;   // 【2026-12-09】物理兜底被挡累计时长（喂给 CheckStuck）

        private void CheckStuck()
        {
            // 【2026-12-09 修"僵尸穿过障碍且从不跳跃"】除了"寻路卡住"（remainingDistance 一直很大），
            // 物理兜底被挡（agent 认为在正常走、实际被世界几何挡住）也必须进入跳跃/翻越流程。
            bool chaseMoving = _state == State.Chase
                               && !_targetUnreachable   // 垂直追击有自己的攀爬/绕行决策，避免双重 Warp 冲突
                               && _agent != null && _agent.enabled && _agent.isOnNavMesh
                               && _agent.remainingDistance > 1.5f;
            bool vaultable = _hopTime <= 0f && (chaseMoving || _physicsBlockedTime > 0.05f);
            if (!vaultable)
            {
                _stuckTimer = 0f;
                _stuckPos = transform.position;
                return;
            }

            // 【2026-12-06 用户需求】行进中也主动探矮台并跳跃 ——
            // NavMesh 可能直接穿过障碍（地图竖直面无碰撞），不能只等"卡死 0.45s"。
            _ledgeProbeTimer -= Time.deltaTime;
            if (_ledgeProbeTimer <= 0f)
            {
                _ledgeProbeTimer = 0.3f;
                if (TryHopLowObstacle())
                {
                    _stuckTimer = 0f;
                    _stuckPos = transform.position;
                    return;
                }
            }

            if (_stuckTimer <= 0f) _stuckPos = transform.position;
            _stuckTimer += Time.deltaTime;

            // 【2026-12-02 用户需求】障碍可跳过时直接跳跃 —— 卡住 0.45s 就先试"低障碍起跳"：
            // 前方障碍顶部 ≤1.1m 且上方净空 → 跳到对面继续追击佣兵，不用等 1.2s 的整套翻越
            if (_stuckTimer >= 0.45f && _stuckTimer < 1.2f && TryHopLowObstacle())
            {
                _stuckTimer = 0f;
                _stuckPos = transform.position;
                return;
            }

            if (_stuckTimer >= 1.2f)
            {
                if (Vector3.Distance(transform.position, _stuckPos) < 0.35f)
                {
                    // 【生化Z 跳跃点 + 人梯】（PRD v1.1 §3.2）—— 卡死时优先走"跳跃点"：
                    //   1. 6m 内有跳跃点且尚未抵达 → 改道奔向跳跃点（比盲翻当前位置更可靠）
                    //   2. 已在跳跃点 → 若 1.2m 内有同伴，双方进入 2s 分离豁免（"踩人梯"观感），
                    //      再执行翻越 Warp —— CSOL 叠罗汉上墙的受控单机版
                    //   3. 无跳跃点 → 退回原盲翻逻辑（FindVaultPoint）
                    Vector3? climb = BioZClimbPoints.Nearest(transform.position, BioZConfig.ClimbPointRadius);
                    if (climb != null)
                    {
                        float dClimb = Vector3.Distance(transform.position, climb.Value);
                        if (dClimb > 2f)
                        {
                            _climbTarget = climb.Value;
                            _agent.SetDestination(_climbTarget);
                            _chaseDest = _climbTarget;
                        }
                        else
                        {
                            _climbTarget = Vector3.zero;   // 已到跳跃点 —— 奔走目标清空
                            TryStackAtClimbPoint();
                            if (BotPerception.FindVaultPoint(transform.position, _chaseDest, out var vaultC))
                            {
                                if (HopArcClear(transform.position, vaultC, HopArcFor(1.2f))) WarpHop(vaultC, 1.2f);
                            }
                        }
                    }
                    else if (BotPerception.FindVaultPoint(transform.position, _chaseDest, out var vault))
                    {
                        if (HopArcClear(transform.position, vault, HopArcFor(1.2f))) WarpHop(vault, 1.2f);
                    }
                }
                _stuckTimer = 0f;
                _stuckPos = transform.position;
            }
        }

        /// <summary>
        /// 【2026-12-09 修"僵尸穿过障碍且从不跳跃"】NavMeshAgent 的运动学位移不经过物理，
        /// 只要障碍不在烘焙网面上（运行时补给箱、被删碰撞的薄网格、烘焙后新增物体），
        /// agent 会直接踩过去，而 CheckStuck 认为"移动正常" → 永远不跳。
        /// 这里在 LateUpdate（agent 本帧位移已落地）做一次"上帧位置→本帧位置"的胶囊扫掠：
        ///   · 被挡且前方是矮障碍 → Warp 到对面 + 播放跳跃视觉（≤1.1m 跳过）
        ///   · 被挡但不是矮障碍 → 回退到上帧位置，交给寻路绕行（绝不穿墙）
        ///   · 被挡时长写入 _physicsBlockedTime，喂给 CheckStuck 的 0.45s/1.2s 跳跃/翻越链
        /// 只校验每帧 ≤0.6m 的连续位移 —— 主动 Warp（翻越/击退/分离）不会被误判回退。
        /// </summary>
        private void EnforcePhysicsMoveGuard()
        {
            // 【2026-12-14】跳跃期间 root 正沿已做净空校验的弧线移动，扫掠兜底必须让路
            if (_hopTime > 0f || _pendingLeap)
            {
                _guardPos = transform.position;
                return;
            }
            if (IsPlayerProxy || _agent == null || !_agent.enabled) return;
            if (_state == State.Die) { _guardPos = transform.position; return; }   // 尸体不做位移校验

            Vector3 pos = transform.position;
            if (!_guardInit)
            {
                _guardInit = true;
                _guardPos = pos;
                return;
            }

            Vector3 delta = pos - _guardPos;
            delta.y = 0f;
            float dist = delta.magnitude;
            if (dist < 0.02f)   // 静止/微动 → 被挡计时缓慢衰减
            {
                _physicsBlockedTime = Mathf.Max(0f, _physicsBlockedTime - Time.deltaTime * 2f);
                _guardPos = pos;
                return;
            }
            if (dist > 0.6f)    // 主动 Warp（翻越/击退/分离）—— 不做连续位移校验
            {
                _guardPos = pos;
                return;
            }

            // 注意：校验半径取 0.38（核心体），不用 SeparationRadius —— 母体/屠夫的推挤半径
            // 大于 NavMesh 烘焙半径(0.5)，沿墙走会稳定重叠，用大半径会把合法贴墙移动误判成被挡。
            if (BotPerception.WorldCapsuleBlocked(_guardPos + Vector3.up * 1.0f, pos + Vector3.up * 1.0f,
                    0.38f))
            {
                // 矮障碍：跳过（Warp 到对面 + 0.45s 抛物线抬升），视觉上不再是"平穿过去"
                if (TryHopLowObstacle())
                {
                    _physicsBlockedTime = 0f;
                    _stuckTimer = 0f;
                    _stuckPos = transform.position;
                    _guardPos = transform.position;
                    return;
                }

                // 高墙/不可跳：回退到上帧位置，让寻路重新绕行；被挡时长交给 CheckStuck
                _physicsBlockedTime = Mathf.Min(_physicsBlockedTime + Time.deltaTime, 2f);
                // 【2026-12-13 修"往回退一步就丢路径"】回退不能用 Warp（会清空当前寻路路径、
                // 把 destination 重置到脚下 → 每帧重新起步，僵尸原地蠕动）。用 Move 做相对回退，
                // 路径保留，下一帧继续沿原路径尝试绕行。
                if (_agent.isOnNavMesh) _agent.Move(_guardPos - pos);
                else transform.position = _guardPos;
                _guardPos = transform.position;
                return;
            }

            _physicsBlockedTime = Mathf.Max(0f, _physicsBlockedTime - Time.deltaTime * 2f);
            _guardPos = transform.position;
        }

        /// <summary>
        /// 【2026-12-06 用户需求】低障碍起跳 —— 追击时前方有可跨矮台（箱子/矮墙/台阶）直接跳过：
        /// 探测改为俯视找台面（不依赖竖直碰撞），成功后 Warp 到对面 + 播跳跃动画，
        /// 解决旧版"水平射线打不中无侧壁地图 → 僵尸一直不跳、平走过去"的问题。
        /// </summary>
        private bool TryHopLowObstacle()
        {
            if (Time.time < _nextHopTry) return false;
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh) return false;

            Vector3 dir = _chaseDest - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.04f) return false;

            // 【2026-12-13】僵尸跳跃高度作为基础属性（1.8m > 人类跳跃约 1.27m）——
            // 追击时能直接跨上更高的箱子/矮墙，不必等人梯。
            if (!BotPerception.TryFindLedgeCrossing(transform.position, dir, BioZConfig.ZombieJumpHeight,
                    out var on, out var rise)) return false;

            _nextHopTry = Time.time + 1.0f;   // 冷却，防止连跳抖动
            float hopRise = Mathf.Max(0.5f, rise);
            if (!HopArcClear(transform.position, on, HopArcFor(hopRise)))
                return false;
            WarpHop(on, hopRise);
            return true;
        }

        /// <summary>下一次尝试低障碍起跳的时间（冷却）</summary>
        private float _nextHopTry;

        /// <summary>
        /// 【生化Z 人梯】跳跃点 1.2m 内有同伴 → 双方短暂豁免位置分离，
        /// 攀爬者从同伴"头顶"翻越（Warp 由调用方执行）。只影响爬墙瞬间，
        /// 常规行走分离不受干扰（这是与"僵尸堆叠走路"修复的共存设计）。
        /// </summary>
        private void TryStackAtClimbPoint()
        {
            if (_match == null) return;
            var zs = _match.Zombies;
            for (int i = 0; i < zs.Count; i++)
            {
                var ally = zs[i];
                if (ally == null || ally == this || ally.IsDead) continue;
                if (Vector3.Distance(transform.position, ally.transform.position) <= BioZConfig.StackAllyRadius)
                {
                    _stackExemptUntil = Time.time + BioZConfig.StackExemptSeconds;
                    ally._stackExemptUntil = Time.time + BioZConfig.StackExemptSeconds;
                    ally.StartHop();   // 被踩者小幅起跳 —— "垫脚"观感
                    return;
                }
            }
        }

        /// <summary>【2026-12-09 人梯】被同伴选为垫脚：短暂站定 + 分离豁免，让同伴踩上头顶。</summary>
        public void BraceAsStackBase()
        {
            if (IsDead || IsPlayerProxy) return;
            if (Time.time < _stackBaseUntil) return;   // 已被别的同伴占用
            _stackBaseUntil = Time.time + BioZConfig.StackBraceSeconds;
            _stackExemptUntil = Time.time + BioZConfig.StackBraceSeconds;
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh) _agent.isStopped = true;
        }

        /// <summary>【2026-12-14 跳跃观感】按落差算抛物线抬升 —— 收敛旧版最高 2.4m 的"起飞"感。</summary>
        private static float HopArcFor(float rise) => Mathf.Clamp(0.65f + Mathf.Max(0f, rise) * 0.30f, 0.65f, 1.60f);

        /// <summary>
        /// 【2026-12-14 程序化跳跃】root 沿抛物线逐帧移动，落地才 Warp 同步 NavMesh ——
        /// 旧版先 Warp 再让模型追视觉，命中体与落点瞬间到位，看起来像"飞过去/突然到达"。
        /// 现在碰撞体、血条、模型一起走弧线；跳跃期间暂停 agent 位移，落地一次性归位。
        /// </summary>
        private void StartHop(Vector3 fromWorld, Vector3 toWorld, float rise)
        {
            if (_body == null) return;
            _hopFrom = fromWorld;
            _hopTo = toWorld;
            _hopArc = HopArcFor(rise);
            float flat = Vector3.Distance(new Vector3(fromWorld.x, 0f, fromWorld.z),
                new Vector3(toWorld.x, 0f, toWorld.z));
            _hopDur = Mathf.Clamp(0.40f + Mathf.Max(0f, rise) * 0.07f + flat * 0.055f, 0.40f, 0.90f);
            if (_hopTime <= 0f) _bodyRestLocalPos = _body.transform.localPosition;
            if (_hopTime <= 0f && !_hopAgentSuspended && _agent != null && _agent.enabled)
            {
                _hopAgentUpdatePos = _agent.updatePosition;
                _agent.updatePosition = false;
                _agent.isStopped = true;
                _hopAgentSuspended = true;
            }
            _hopTime = _hopDur;
        }

        /// <summary>原地小跳（被踩垫脚等无位移场景）</summary>
        private void StartHop()
        {
            if (_body == null) return;
            StartHop(transform.position, transform.position, 0.4f);
        }

        /// <summary>Warp 翻越 + 跳跃视觉 —— 起点取当前 root，Warp 延到落地执行</summary>
        private void WarpHop(Vector3 landing, float rise)
        {
            WarpHopFrom(transform.position, landing, rise);
        }

        /// <summary>指定起点的跳跃 —— 人梯第二段从同伴头顶（第一段落点）起跳</summary>
        private void WarpHopFrom(Vector3 fromWorld, Vector3 landing, float rise)
        {
            _dbgWarpCount++;   // 【TEMP 取证】
            if (_body == null)
            {
                // 无模型（白盒/玩家替身）无需视觉弧线，直接落位
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh) _agent.Warp(landing);
                return;
            }
            StartHop(fromWorld, landing, rise);
        }

        private void UpdateHop()
        {
            if (_hopTime <= 0f) return;
            _hopTime -= Time.deltaTime;
            float p = Mathf.Clamp01(1f - _hopTime / Mathf.Max(0.01f, _hopDur));
            transform.position = BotPerception.JumpPoint(_hopFrom, _hopTo, _hopArc, p);
            if (_hopTime > 0f) return;

            if (_pendingLeap)
            {
                _pendingLeap = false;
                WarpHopFrom(_hopTo, _pendingLeapLanding, _pendingLeapRise);
            }
            else
            {
                FinishHop();
            }
        }

        /// <summary>落地：root 精确落到目标点，同步 NavMesh 并恢复 agent 更新</summary>
        private void FinishHop()
        {
            Vector3 landing = _hopTo;
            transform.position = landing;
            if (_agent != null && _agent.enabled)
            {
                if (_hopAgentSuspended) _agent.updatePosition = _hopAgentUpdatePos;
                if (_agent.isOnNavMesh) _agent.Warp(landing);
                _agent.isStopped = false;
            }
            _hopAgentSuspended = false;
            _hopVisualSuppressUntil = Time.time + 0.6f;   // 落地后短暂不喷黄色/金色脚下拖尾
        }

        private bool HopArcClear(Vector3 from, Vector3 to, float arc)
        {
            float radius = _rootCol != null ? _rootCol.bounds.extents.x : 0.36f;
            float height = _rootCol != null ? _rootCol.bounds.size.y : 1.8f;
            return BotPerception.JumpPathClear(from, to, arc, radius, height);
        }

        /// <summary>垫脚蹲姿 + 视觉去穿插偏移（只动模型，不动 root/命中体）。
        /// 【2026-12-13】血条/档位配件跟随同一偏移 —— 否则贴墙时模型被推开、
        /// 血条仍留在根上，屠夫（体型大、推出量大）会明显"模型与血条分离"。</summary>
        private void UpdateBracePose()
        {
            if (_body == null || _hopTime > 0f) return;
            Vector3 want = _bodyRestLocalPos;
            if (Time.time < _stackBaseUntil) want += Vector3.down * 0.28f;
            // 世界空间推出量 → root 局部空间，叠加到模型
            Vector3 localOffset = Vector3.zero;
            if (_visualWallOffset.sqrMagnitude > 1e-6f)
            {
                localOffset = transform.InverseTransformDirection(_visualWallOffset);
                want += localOffset;
            }
            if ((_body.transform.localPosition - want).sqrMagnitude > 1e-8f)
                _body.transform.localPosition = want;
            if (_hpBarRoot != null)
                _hpBarRoot.localPosition = _hpBarBaseLocalPos + localOffset;
            // 病变配件挂在骨骼上，随 _body 位移一起走，不再单独补偏移
        }

        /// <summary>
        /// 【2026-12-11 修"大体型僵尸嵌墙"】NavMesh 按 agentRadius=0.5 烘焙，而屠夫/母体
        /// 胶囊半径可达 0.83 —— agent 让中心离墙 0.5m 时身体仍会嵌进墙/箱子约 0.3m。
        /// 这里用 ComputePenetration 算水平推出量，模型与命中胶囊一起偏移（root/NavMesh 不动）——
        /// 【2026-12-14 修"看到模型打不中/头两侧误判暴击"】旧版只推模型，玩家瞄可见模型会打空，
        /// 而胶囊侧边又可能被误判成爆头；现在可见身体、命中体、头骨判定保持一致。
        /// </summary>
        private void UpdateVisualDepenetration()
        {
            if (_body == null || _rootCol == null || !_rootCol.enabled) return;
            if (_hopTime > 0f || _state == State.Die) return;
            _depenTimer -= Time.deltaTime;
            if (_depenTimer > 0f) return;
            _depenTimer = 0.1f;

            Vector3 center = transform.position + _baseColliderCenter;   // 探测始终用基准位置，避免推出量自激振荡
            Vector3 up = Vector3.up * Mathf.Max(0f, _rootCol.height * 0.5f - _rootCol.radius);
            int mask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
            // 探测半径要把双臂前伸算进去：根胶囊贴着墙不算穿模，但手会穿到墙另一侧
            // （截图里只剩两只手露在墙外）。多留 0.35m 把整个视觉身体一起推离墙面。
            float probeRadius = _rootCol.radius + 0.35f;
            int n = Physics.OverlapCapsuleNonAlloc(center - up, center + up,
                probeRadius, _depenBuf, mask, QueryTriggerInteraction.Ignore);

            // 用一个隐藏的扩宽胶囊做 ComputePenetration —— 直接拿根胶囊算只会推出
            // "身体"的穿透量，手臂仍然留在墙里。
            if (_wallProbeGo == null)
            {
                _wallProbeGo = new GameObject("[ZombieWallProbe]");
                int hidden = LayerMask.NameToLayer("MinimapHidden");
                if (hidden >= 0) _wallProbeGo.layer = hidden;
                _wallProbeCol = _wallProbeGo.AddComponent<CapsuleCollider>();
            }
            _wallProbeGo.transform.SetPositionAndRotation(transform.position, transform.rotation);
            _wallProbeCol.direction = _rootCol.direction;
            _wallProbeCol.center = _baseColliderCenter;
            _wallProbeCol.height = _rootCol.height;
            _wallProbeCol.radius = probeRadius;

            Vector3 push = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                var c = _depenBuf[i];
                if (c == null || c == _rootCol || c == _wallProbeCol) continue;
                if (BotPerception.IsCharacterCollider(c)) continue;
                if (Physics.ComputePenetration(_wallProbeCol, transform.position, transform.rotation,
                        c, c.transform.position, c.transform.rotation, out var dir, out var depth))
                {
                    dir.y = 0f;
                    if (dir.sqrMagnitude > 1e-4f) push += dir.normalized * depth;
                }
            }
            if (push.magnitude > 0.65f) push = push.normalized * 0.65f;
            _visualWallOffset = Vector3.Lerp(_visualWallOffset, push, 0.35f);
            if (_visualWallOffset.sqrMagnitude < 1e-6f) _visualWallOffset = Vector3.zero;
            // 命中胶囊跟随可见模型：射线打到的位置就是玩家看到的位置
            _rootCol.center = _baseColliderCenter + transform.InverseTransformDirection(_visualWallOffset);
        }

        // ================================================================
        // 【生化Z】兵种固有技能 / 击退 / 英雄狂暴（PRD v1.0 §3.2）
        // ================================================================

        /// <summary>
        /// 每帧推进兵种固有技能：
        ///   暗影芭比 —— 周期性隐身脉冲（3s 半透明 + 佣兵命中率打折）
        ///   憎恶屠夫 —— "鬼手"：8m 内最近人类拉拽到身前（远程抓取，高威胁核心）
        ///   巫蛊术尸 —— "咒疗"：6s 一次给 6m 内僵尸群回 8% 最大血（辅助续航）
        /// </summary>
        private void UpdateClassInnate()
        {
            // 【2026-12-06 三级形态】兵种固有技能只有进化级 / 母体级拥有；普通级与终结者不走这里
            // （终结者是独立 Boss，能力走 G 键护盾；感染者系无固有技能，靠 G 加速）
            if (_form != ZombieForm.Evolved && _form != ZombieForm.Mother) return;
            float dt = Time.deltaTime;

            switch (_classId)
            {
                case ZombieClassId.ShadowBarbie:
                    if (Time.time >= _stealthPulseNext)
                    {
                        _stealthPulseUntil = Time.time + 3f;
                        _stealthPulseNext = Time.time + Random.Range(8f, 14f);
                    }
                    break;

                case ZombieClassId.Butcher:
                    _ghostHandTimer -= dt;
                    if (_ghostHandTimer <= 0f)
                    {
                        _ghostHandTimer = 8f;
                        TryGhostHand();
                    }
                    break;

                case ZombieClassId.Witch:
                    _healPulseTimer -= dt;
                    if (_healPulseTimer <= 0f)
                    {
                        _healPulseTimer = 6f;
                        TryCurseHeal();
                    }
                    break;
            }
        }

        /// <summary>屠夫鬼手 —— 拉 8m 内最近人类到身前 2m（玩家=平滑拉拽，佣兵=安全 Warp）</summary>
        private void TryGhostHand()
        {
            Vector3 chest = transform.position + Vector3.up * 1.3f;

            // 玩家优先（贴脸压迫感），否则最近佣兵
            var pc = FpsPlayerController.Instance;
            if (pc != null && !pc.IsDead && !pc.IsZombieForm)
            {
                Vector3 to = pc.transform.position - transform.position;
                to.y = 0f;
                // 【2026-12-05 修"隔墙吸人"】必须在 8m 内、同层高差 ≤1.5m、且视线无遮挡
                if (to.magnitude <= 8f
                    && Mathf.Abs(pc.transform.position.y - transform.position.y) <= 1.5f
                    && !BotPerception.WorldCapsuleBlocked(chest,
                        pc.transform.position + Vector3.up * 1.0f, 0.25f))
                {
                    // 不再直接瞬移：Player 侧改为 0.2s 平滑拉拽（内部仍会做整段路径校验）
                    if (pc.PullTowardsInstant(transform.position, 2f))
                    {
                        ZombieFx.Blood(pc.transform.position, Vector3.up, 6, 1f);   // 抓拽特效
                        Debug.Log("[BioZ] 屠夫【鬼手】发动 —— 把 8m 内玩家拽向自己（职业固有技能，非 bug）");
                        return;
                    }
                }
            }
            if (_match == null) return;
            var merc = _match.GetNearestAliveMerc(transform.position);
            if (merc != null
                && Vector3.Distance(transform.position, merc.transform.position) <= 8f
                && Mathf.Abs(merc.transform.position.y - transform.position.y) <= 1.5f
                && !BotPerception.WorldCapsuleBlocked(chest,
                    merc.transform.position + Vector3.up * 1.0f, 0.25f))
            {
                merc.PullTowards(transform.position, 2.5f);
            }
        }

        /// <summary>术尸咒疗 —— 6m 范围僵尸群回 3% 最大血（含自己；6s 一次，2026-12-06 由 8% 下调）</summary>
        private void TryCurseHeal()
        {
            if (_match == null) return;
            var zs = _match.Zombies;
            bool any = false;
            for (int i = 0; i < zs.Count; i++)
            {
                var z = zs[i];
                if (z == null || z.IsDead) continue;
                if (Vector3.Distance(transform.position, z.transform.position) > 6f) continue;
                z.HealFromAlly(z._maxHp * 0.03f);
                any = true;
            }
            if (any) ZombieFx.Blood(transform.position + Vector3.up, Vector3.up, 10, 0.9f);   // 治疗脉冲占位特效
        }

        /// <summary>术尸治疗入口（友军调用）</summary>
        public void HealFromAlly(float v)
        {
            if (_state == State.Die) return;
            _hp = Mathf.Min(_maxHp, _hp + v);
        }

        /// <summary>【生化Z 英雄决战】僵尸全体狂暴增益（MatchController 触发时调用）</summary>
        public void ApplyHeroBerserk() => _heroBerserkUntil = Time.time + 9999f;   // 持续到回合结束（重建自然清零）

        /// <summary>
        /// 【2026-12-04 用户需求】武器击退全局系数 —— 实战击退仍然过强，再次大幅削弱（0.35 → 0.10）。
        /// 只作用于"武器命中"两处（玩家开火 ShootOneRay / 受击 ApplyWeaponStagger），
        /// 技能击退（重击/滑翔落地/鬼手等）不在此列，保持原设计强度。
        /// </summary>
        public const float WeaponKnockbackScale = 0.10f;

        /// <summary>【生化Z 重击】近战命中击退（玩家重击技能调用）—— 0.25s 反向位移</summary>
        public void AddKnockback(Vector3 dir, float force)
        {
            if (IsSpawnInvulnerable) return;   // 【2026-12-09】重生保护期内不吃击退
            if (_prog != null) force *= 1f - _prog.GetKnockbackResist();   // 坚持不懈：抗击退
            dir.y = 0f;
            if (force <= 0.01f || dir.sqrMagnitude < 0.01f) return;
            _knockDir = dir.normalized;
            _knockSpeed = force;
            _knockUntil = Time.time + 0.25f;
        }

        // ================================================================
        // 【2026-12-03】静止回血 / G键主动技能（终结者护盾 / 母体加速）
        // ================================================================

        /// <summary>
        /// 静止回血 —— 不移动时快速回血至基础血量（两套生化模式共用）：
        /// 连续静止且 5s 未受伤 → 每秒回最大生命 10%；移动 / 受击立即中断并清零计时。
        ///
        /// 【2026-12-04 修"移动中回血"】旧实现只看 NavMeshAgent.velocity：
        /// agent 被禁用（NavMesh 未就绪降级直线）、被击退/分离 Warp、或走 transform.position
        /// 位移时 velocity 恒为 0 → 僵尸明明在跑却判定静止，边跑边回血。
        /// 现在同时用"每帧水平位移 / 帧时长"兜底，任何位移途径都能中断回血。
        /// 【2026-12-06 用户规则】必须"静止 + 未受伤"连续 5s 才起回血；起回后 10%/s。
        /// </summary>
        private void UpdateStaticRegen()
        {
            Vector3 pos = transform.position;
            float movedSpeed = 0f;
            if (_regenPosInit && Time.deltaTime > 0.0001f)
            {
                float dx = pos.x - _regenLastPos.x;
                float dz = pos.z - _regenLastPos.z;
                movedSpeed = Mathf.Sqrt(dx * dx + dz * dz) / Time.deltaTime;
            }
            _regenLastPos = pos;
            _regenPosInit = true;

            bool agentMoving = _agent != null && _agent.enabled
                               && _agent.velocity.magnitude > BioZConfig.ZombieRegenMoveThreshold;
            bool transformMoving = movedSpeed > 0.35f;   // 位移兜底（降级直线/击退/分离推挤）
            _isMovingNow = agentMoving || transformMoving;

            // 移动中 / 受伤后 5s 内：立即中断，并清零"静止累计"
            if (_isMovingNow
                || Time.time - _lastDamagedTime < BioZConfig.ZombieRegenDelay)
            {
                _idleTimer = 0f;
                return;
            }

            // 必须"静止 + 未受伤"连续满 5s 才起回血
            _idleTimer += Time.deltaTime;
            if (_idleTimer < BioZConfig.ZombieRegenDelay) return;

            if (_hp < _maxHp && _state != State.Die)
                _hp = Mathf.Min(_maxHp, _hp + _maxHp * BioZConfig.ZombieRegenRate * Time.deltaTime);
        }

        /// <summary>
        /// G 键主动技能入口（玩家按键 / BOT 概率触发）：
        ///   终结者 = 减伤护盾 50% 持续 5s；进化级/母体 = 移速 ×1.5 持续 5s；共用 CD 15s。
        ///   普通级无此技能（三级形态：技能从进化级开始）。
        /// </summary>
        public void ActivateSkillG()
        {
            if (_state == State.Die) return;
            if (Time.time < _skillGReadyAt) return;
            if (_form == ZombieForm.Normal) return;   // 【三级形态】普通级无主动技能，进化级起才有 G 键

            _skillGReadyAt = Time.time + BioZConfig.SkillGCooldown;
            if (_form == ZombieForm.Terminator)
            {
                _shieldUntil = Time.time + BioZConfig.SkillGDuration;
                Debug.Log("[BioMatch] 🛡️ 终结者发动【钢铁壁垒】—— 5s 内受到伤害减半");
                ZombieFx.SkillBurst(transform.position, TerminatorFxColor, 26, 1.1f);
            }
            else
            {
                _speedBoostUntil = Time.time + BioZConfig.SkillGDuration;
                Debug.Log($"[BioMatch] 💨 {(_isMother ? "母体" : "进化体")}发动【狂暴疾行】—— 5s 内移速 ×1.5");
                ZombieFx.SkillBurst(transform.position, TierFxColor(_form), 26, 1.1f);
            }
            // 【2026-12-11 技能可见化】头顶飘出技能名 —— 玩家一眼知道"这只僵尸放技能了"
            ShowSkillLabel(SkillGName, _form == ZombieForm.Terminator ? TerminatorFxColor : TierFxColor(_form));
        }

        // ================================================================
        // 【2026-12-11 技能可见化】档位配色 + 技能名飘字 + 持续增益拖尾
        // ================================================================

        /// <summary>档位识别色（与发光配件/染色同一套色号）</summary>
        private static Color TierFxColor(ZombieForm form) => form switch
        {
            ZombieForm.Mother => MotherFxColor,
            ZombieForm.Evolved => EvolvedFxColor,
            ZombieForm.Terminator => TerminatorFxColor,
            _ => Color.white,
        };

        /// <summary>技能名飘字 —— 只在玩家 20m 内显示，避免尸潮期满屏文字。
        /// 玩家自己的僵尸替身不飘（第一人称会糊在镜头前，HUD 已有技能图标）。</summary>
        private void ShowSkillLabel(string text, Color color)
        {
            if (string.IsNullOrEmpty(text) || IsPlayerProxy) return;
            var pc = FpsPlayerController.Instance;
            if (pc == null) return;
            Vector3 pos = transform.position + Vector3.up * (2.05f * Mathf.Max(1f, _bodyScale));
            if ((pc.transform.position - pos).sqrMagnitude > SkillLabelRange * SkillLabelRange) return;
            FpsDamagePopup.SpawnLabel(pos, text, color);
        }

        /// <summary>
        /// 持续增益（G 加速 / 狂暴）期间的低频脚下拖尾 —— 0.2s 一次，
        /// 且只服务玩家 30m 内的僵尸（远处僵尸不刷粒子，尸潮期不增加 GPU 负担）。
        /// 这是"技能一直在放但看不出来"的直接修复：数值不变，画面持续有颜色提示。
        /// </summary>
        private void UpdateSkillVisuals()
        {
            // 【2026-12-14】用户反馈"跳跃后脚下还有黄色特效"——那是 G 加速/母体的金色
            // 技能拖尾，不是跳跃扬尘。跳跃中与落地 0.6s 内一律不喷，避免误认成跳跃特效
            if (IsHopping || Time.time < _hopVisualSuppressUntil) return;

            bool g = Time.time < _speedBoostUntil;
            bool rage = Time.time < _rageUntil;
            if (!g && !rage) return;

            var pc = FpsPlayerController.Instance;
            if (pc == null) return;
            if ((pc.transform.position - transform.position).sqrMagnitude > 30f * 30f) return;

            _skillFxTimer -= Time.deltaTime;
            if (_skillFxTimer > 0f) return;
            _skillFxTimer = 0.2f;

            ZombieFx.SkillBurst(transform.position, rage ? RageFxColor : TierFxColor(_form), 3, 0.7f);
        }

        /// <summary>G 技能可用（BOT 概率释放判定用）</summary>
        public bool SkillGReady => Time.time >= _skillGReadyAt && _form != ZombieForm.Normal;

        // ---- 【2026-12-09 用户需求】HUD 展示用 G 技能数据 ----
        /// <summary>是否有 G 主动技能（普通级没有；进化级/母体=狂暴疾行；终结者=钢铁壁垒）</summary>
        public bool HasSkillG => _form != ZombieForm.Normal;
        /// <summary>G 技能名称（HUD 图标下方文字）</summary>
        public string SkillGName
        {
            get
            {
                if (_form == ZombieForm.Terminator) return "钢铁壁垒";
                if (_form == ZombieForm.Evolved || _form == ZombieForm.Mother) return "狂暴疾行";
                return "";
            }
        }
        /// <summary>G 技能剩余冷却（秒，0=已就绪）</summary>
        public float SkillGCooldownRemaining => Mathf.Max(0f, _skillGReadyAt - Time.time);
        /// <summary>G 技能冷却总时长（HUD 显示比例/口径用）</summary>
        public float SkillGCooldownTotal => BioZConfig.SkillGCooldown;
        /// <summary>G 技能增益是否生效中（护盾/加速）</summary>
        public bool SkillGActive => Time.time < _shieldUntil || Time.time < _speedBoostUntil;
        /// <summary>G 技能增益剩余时间（秒）</summary>
        public float SkillGBuffRemaining => Mathf.Max(0f, Mathf.Max(_shieldUntil, _speedBoostUntil) - Time.time);


        /// <summary>实际移动速度 —— 基础×暴走×技能加速（母体 G 技）</summary>
        private float CurrentSpeed
        {
            get
            {
                float s = _speed;
                if (_hpEnraged) s *= EnrageMultiplier;
                if (_rageUntil > Time.time) s *= _rageFactor;
                if (Time.time < _speedBoostUntil) s *= BioZConfig.SkillGSpeedMul;
                return s;
            }
        }

        /// <summary>受伤入口叠加终结者护盾 —— 在 TakeDamage 链的最前面由本类调用（供伤害折减查询）</summary>
        public float ApplyShieldReduce(float dmg)
        {
            return Time.time < _shieldUntil ? dmg * BioZConfig.SkillGShieldReduce : dmg;
        }

        /// <summary>伤害是否被终结者护盾减伤（TakeDamage 内部使用）</summary>
        private bool ShieldActive => Time.time < _shieldUntil;

        /// <summary>
        /// 【2026-11 用户需求】按武器决定"受击停顿 + 击退"强度：
        ///   霰弹=重击退大停顿 / 狙击=最长停顿中等击退 / 步枪=中等 / 冲锋枪=轻微高频 /
        ///   手枪=中 / 机枪=轻 / 近战=停顿（击退由技能系统负责，避免叠加）
        /// 停顿 = 硬直期间停步（HandleChase 门禁）+ 受击动画延长，让打击感可读。
        /// </summary>
        private void ApplyWeaponStagger(WeaponKind kind, Vector3 hitPoint)
        {
            float kb, slowFactor, slowDuration, stop;
            switch (kind)
            {
                // 霰弹：强击退 + 50% 减速；无「坚持不懈」时每发硬直 0.4s
                case WeaponKind.Shotgun: kb = 5.0f; slowFactor = 0.50f; slowDuration = 0.60f; stop = 0.40f; break;
                // 狙击/手枪：中等减速，不硬直
                case WeaponKind.Sniper:  kb = 2.0f; slowFactor = 0.60f; slowDuration = 0.70f; stop = 0f; break;
                case WeaponKind.Pistol:  kb = 2.0f; slowFactor = 0.70f; slowDuration = 0.45f; stop = 0f; break;
                // 自动武器：轻减速，不硬直（避免高射速把僵尸永久钉住）
                case WeaponKind.Rifle:   kb = 0.9f; slowFactor = 0.80f; slowDuration = 0.35f; stop = 0f; break;
                case WeaponKind.Smg:     kb = 0.5f; slowFactor = 0.85f; slowDuration = 0.30f; stop = 0f; break;
                case WeaponKind.Lmg:     kb = 0.7f; slowFactor = 0.75f; slowDuration = 0.40f; stop = 0f; break;
                // 近战：轻减速；硬直由「重击」技能单独结算
                case WeaponKind.Melee:   kb = 0.0f; slowFactor = 0.70f; slowDuration = 0.30f; stop = 0f; break;
                default:                 kb = 0.0f; slowFactor = 1f; slowDuration = 0f; stop = 0f; break;
            }

            kb *= WeaponKnockbackScale;
            ApplyWeaponSlow(slowFactor, slowDuration);

            // 【2026-12-13 用户规则】任何命中都不再完全停步 —— 霰弹改成 55% 移速（约半速）
            if (kind == WeaponKind.Shotgun && stop > 0f)
                ApplyWeaponSlow(0.55f, stop + 0.2f);

            // 枪械击退（近战击退由技能系统单独结算，这里不重复推）
            if (kind != WeaponKind.Melee && kb > 0f)
            {
                Vector3 dir = transform.position - hitPoint;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.001f) AddKnockback(dir.normalized, kb);
            }
        }

        /// <summary>【2026-12-06】武器减速 —— 只降低移速，不停止移动；多次命中取更强/更久的减速</summary>
        private void ApplyWeaponSlow(float factor, float duration)
        {
            if (duration <= 0f || factor >= 1f) return;
            if (Time.time >= _weaponSlowUntil) _weaponSlowFactor = 1f;
            _weaponSlowFactor = Mathf.Min(_weaponSlowFactor, factor);
            _weaponSlowUntil = Mathf.Max(_weaponSlowUntil, Time.time + duration);
        }

        /// <summary>完全停步（当前无调用，保留给真正的定身效果；击退/重击一律走减速）</summary>
        private void ApplyStagger(float duration)
        {
            if (duration <= 0f) return;
            _staggerUntil = Mathf.Max(_staggerUntil, Time.time + duration);
            _hitAnimUntil = Mathf.Max(_hitAnimUntil, Time.time + duration);
            if (_agent != null) _agent.avoidancePriority = 99;
        }

        /// <summary>【2026-12-06】玩家「重击」技能命中 —— 对没有「坚持不懈」的僵尸造成短暂硬直</summary>
        public void ApplySkillStagger(float duration = 0.4f)
        {
            float resist = _prog != null ? _prog.GetKnockbackResist() : 0f;
            // 【2026-12-13】技能只在武器减速基础上再降一档移速，不再施加完全停滞
            float factor = Mathf.Lerp(0.35f, 0.6f, Mathf.Clamp01(resist));
            ApplyWeaponSlow(factor, duration + 0.15f);
        }

        private void UpdateKnockback()
        {
            if (Time.time >= _knockUntil) return;
            Vector3 move = _knockDir * (_knockSpeed * Time.deltaTime);
            // 被墙挡住就贴墙停住 —— 击退不允许穿墙（与分离系统同一套安全校验）
            Vector3 target = transform.position + move;
            float r = _isMother ? 0.48f : 0.34f;
            // 【2026-12-05】击退同样统一世界几何校验（含 MinimapHidden 边界墙，过滤角色实体）
            if (!BotPerception.WorldCapsuleBlocked(transform.position + Vector3.up,
                    target + Vector3.up, r))
            {
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh) _agent.Warp(target);
                else transform.position = target;
            }
            else _knockUntil = 0f;
        }

        // ================================================================
        // 粘液兽颅 / 猎犬召唤
        // ================================================================

        /// <summary>主动技能激活回调 —— 2026-12-06 只剩「粘液兽颅」一个僵尸主动技能</summary>
        private void OnZombieActiveFired(MutationSkillDef def)
        {
            if (def.effect == MutationEffect.SlimeZone) UseSkull();
        }

        /// <summary>被动技能计时（猎犬召唤）—— NPC 由 Update 调用；玩家僵尸替身由 FpsPlayerController 调用</summary>
        public void TickPassiveSkills(float dt)
        {
            if (_prog == null || _isHound || !_prog.HasPassive(MutationEffect.HoundCall)) return;
            if (!_houndSkillInit)
            {
                _houndSkillInit = true;
                _houndSpawnTimer = 0f;   // 首次立即召唤
                Debug.Log("[BioZ] 🐕 僵尸猎犬（被动）已生效：首次立即召唤 2 只");
            }
            _houndSpawnTimer -= dt;
            if (_houndSpawnTimer > 0f) return;
            _houndSpawnTimer = Mathf.Lerp(HoundSpawnInterval, 15f, _prog.SkillLevelScale() - 1f);
            SummonHounds(2);
        }

        /// <summary>玩家僵尸按 4 使用兽颅：把瞄准点交给主动技能回调。</summary>
        public bool TryUseSkull(Vector3 aimPoint)
        {
            LastSkullFail = "";
            if (_prog == null) { LastSkullFail = "僵尸成长组件为空"; Debug.Log("[BioZ] 兽颅失败：" + LastSkullFail); return false; }
            if (_state == State.Die) { LastSkullFail = "僵尸已死亡"; Debug.Log("[BioZ] 兽颅失败：" + LastSkullFail); return false; }
            if (!_prog.HasSkill(MutationEffect.SlimeZone))
            {
                LastSkullFail = "未学会粘液兽颅";
                Debug.Log("[BioZ] 兽颅失败：" + LastSkullFail);
                return false;
            }
            _pendingSkullAim = aimPoint;
            _hasPendingSkullAim = true;
            bool ok = _prog.ActivateByEffect(MutationEffect.SlimeZone);
            if (!ok)
            {
                _hasPendingSkullAim = false;
                LastSkullFail = "兽颅冷却中或激活失败";
                Debug.Log("[BioZ] 兽颅失败：" + LastSkullFail);
            }
            else Debug.Log("[BioZ] 💀 兽颅已使用");
            return ok;
        }

        private void UseSkull()
        {
            Vector3 center;
            if (_hasPendingSkullAim)
            {
                center = _pendingSkullAim;
                _hasPendingSkullAim = false;
            }
            else
            {
                center = transform.position + transform.forward * 3f + Vector3.up * 0.5f;
                var pc = FpsPlayerController.Instance;
                if (pc != null && !pc.IsDead && !pc.IsZombieForm) center = pc.transform.position;
                else if (_match != null)
                {
                    var m = _match.GetNearestAliveMerc(transform.position);
                    if (m != null) center = m.transform.position;
                }
            }
            ExplodeSkull(center);
        }

        /// <summary>兽颅爆炸 —— 不造成伤害，把 6m 内所有人类和僵尸向四周炸飞</summary>
        private void ExplodeSkull(Vector3 center)
        {
            const float radius = 6f;
            float force = 12f * _prog.SkillLevelScale();
            ZombieFx.Explosion(center, 1.1f);
            Debug.Log($"[BioZ] 💀 粘液兽颅爆炸 center={center:0.0} radius={radius}");

            var pc = FpsPlayerController.Instance;
            if (pc != null && !pc.IsDead && !pc.IsZombieForm)
            {
                Vector3 d = pc.transform.position - center; d.y = 0f;
                if (d.magnitude <= radius) pc.ApplyKnockback(d.normalized * force);
            }
            if (_match == null) return;
            var mercs = _match.Mercs;
            for (int i = 0; i < mercs.Count; i++)
            {
                var m = mercs[i];
                if (m == null || m.IsDead) continue;
                if (Vector3.Distance(m.transform.position, center) <= radius) m.PushAway(center, 6f);
            }
            var zs = _match.Zombies;
            for (int i = 0; i < zs.Count; i++)
            {
                var z = zs[i];
                if (z == null || z == this || z.IsDead || z.IsPlayerProxy) continue;
                Vector3 d = z.transform.position - center; d.y = 0f;
                if (d.magnitude <= radius) z.AddKnockback(d.normalized, force);
            }
        }

        /// <summary>僵尸猎犬（被动）—— 每次召唤 2 只，最多 4 只存活</summary>
        private void SummonHounds(int count)
        {
            if (_match == null) return;
            for (int i = _hounds.Count - 1; i >= 0; i--)
                if (_hounds[i] == null || _hounds[i].IsDead) _hounds.RemoveAt(i);
            int spawn = Mathf.Min(count, MaxHounds - _hounds.Count);
            if (spawn <= 0) return;
            for (int i = 0; i < spawn; i++)
            {
                float angle = (i * 180f) + UnityEngine.Random.Range(-25f, 25f);
                Vector3 pos = transform.position + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * 1.5f;
                var hound = ZombieEnemy.Create(transform.parent, pos, ZombieForm.Normal,
                    FpsPlayerController.Instance, _match, asHound: true);
                hound.ApplyHoundForm();
                _match.RegisterZombie(hound);
                _hounds.Add(hound);
            }
            EventBus.Publish(new ZombieRoarEvent { position = transform.position, radius = 20f });
            Debug.Log($"[BioZ] 🐕 僵尸猎犬（被动）召唤 {spawn} 只（当前 {_hounds.Count}/{MaxHounds}）");
        }

        /// <summary>猎犬形态 —— 地狱犬模型 / 800 血 / 高速 / 低伤（文档：弱化召唤单位）</summary>
        public void ApplyHoundForm()
        {
            _isHound = true;
            name = "Zombie_Hound";
            _maxHp = _baseMaxHp = BioZConfig.HoundHp;
            _hp = BioZConfig.HoundHp;
            _speed = Mathf.Max(_speed, 3f) * 1.35f;
            _attackDamage = Mathf.Max(12f, _attackDamage * 0.8f);   // 撕咬：对人类造成持续扣血
            // 猎犬不参与技能成长/召唤，避免出现“狗再召唤狗”
            if (_prog != null) _prog.SkillsEnabled = false;
            var col = GetComponent<CapsuleCollider>();
            if (col != null)
            {
                col.radius = 0.38f;
                col.height = 1.2f;
                col.center = new Vector3(0f, col.height * 0.5f, 0f);
            }
            // 原模型约 2.5m 高，缩到猎犬体型；_bodyScale 同步给爆头/命中判定使用
            if (_body != null) _body.transform.localScale = Vector3.one * HoundVisualScale;
            _bodyScale = HoundVisualScale;
        }

        // ================================================================
        // 动画 / 受击表现
        // ================================================================

        private void UpdateAnimator()
        {
            if (!_hasModel || _animator == null) return;
            if (_animator.runtimeAnimatorController == null) return;

            // 【2026-12-06 攻击动画修复】攻击窗口内保持攻击状态与攻击速度，
            // 不再 0.5s 后被 Walk 覆盖；窗口长度 = 一次完整挥击（已按节奏加速）。
            if (Time.time < _attackAnimUntil)
            {
                _animator.speed = _attackAnimSpeed;
                return;
            }

            // 暴走/狂暴时动作加快 —— 数值增益要"看得见"，不然玩家只感觉血条掉得快
            float mult = (_hpEnraged ? EnrageMultiplier : 1f) * (Time.time < _rageUntil ? _rageFactor : 1f);
            _animator.speed = Mathf.Clamp(0.9f + (mult - 1f) * 0.5f, 0.9f, 1.6f);

            // 攻击优先于受击 —— 僵尸在枪林弹雨里被打得一直抽搐的话，
            // 挥击动作会被完全盖掉，玩家读不到"它正在打我"的威胁信号
            string target;
            if (Time.time < _hitAnimUntil && !string.IsNullOrEmpty(_hitState)) target = _hitState;
            else if (_state == State.Chase || _state == State.Attack) target = _walkState;
            else target = _idleState;

            CrossFadeTo(target);

            // 【2026-12-13 修"双脚频率过快"】旧公式用"步幅 0.52m / 片段 3.23s"硬换算，
            // 移速 3~5 m/s 时播放倍率会顶到 9~14 倍（腿像抽筋）。改为按实际移速线性映射，
            // 限制在自然区间：站立≈1x、冲刺≈2x。
            if (target == _walkState)
            {
                float worldSpeed = 0f;
                if (_agent != null && _agent.enabled) worldSpeed = _agent.velocity.magnitude;
                if (worldSpeed < 0.1f) worldSpeed = _speed;
                _animator.speed = Mathf.Clamp(worldSpeed / 2.6f, 0.9f, 2.0f);
            }
        }

        // ---- 【2026-12-06 用户需求】僵尸脚步声（与玩家/佣兵共用真实脚步素材） ----
        private float _footstepMeter;

        private void UpdateFootsteps()
        {
            if (_state != State.Chase) { _footstepMeter = 0f; return; }   // 只有追击移动才迈步
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh) return;

            Vector3 v = _agent.velocity; v.y = 0f;
            float speed = v.magnitude;
            if (speed < 0.6f) { _footstepMeter = 0f; return; }

            _footstepMeter += speed * Time.deltaTime;
            if (_footstepMeter < 1.8f) return;   // 与玩家僵尸形态同一步幅

            _footstepMeter = 0f;
            FpsSfx.PlayFootstepAt(transform.position, true,
                _isMother ? 1.25f : 1f);
        }

        private void CrossFadeTo(string stateName, float fade = 0.18f)
        {
            if (string.IsNullOrEmpty(stateName)) return;
            if (_animator == null || _animator.runtimeAnimatorController == null) return;

            // 【2026-12-05 修"僵尸趴着/爬行移动"】不能只信 _currentAnimState 缓存：
            // Zombie_Man 控制器里的状态都带 Exit Time 自动过渡（Walk→Hunting/Crouch 等），
            // Animator 会自己切走，而缓存仍记着 Walk → 旧逻辑认为"已经在 Walk"而不纠正，
            // 于是僵尸一直用 Hunting（爬行）/Crouch 姿态被 AI 拖着走；
            // 以前中弹会强制切 Damage，所以看起来"打一下站起来"，现在不播 Damage 就暴露了。
            // 改为以 Animator 的**实际当前状态**为准：一旦被自动过渡带走，下一帧强制拉回目标状态。
            AnimatorStateInfo st = _animator.GetCurrentAnimatorStateInfo(0);
            if (_animator.IsInTransition(0))
            {
                // 过渡中：如果目标就是我们要去的状态，让它自然完成；
                // 如果控制器正自动过渡去 Hunting/Crouch 等错误状态，立即改道拉回目标，
                // 防止"爬行/趴地"姿态真正播出来。
                AnimatorStateInfo next = _animator.GetNextAnimatorStateInfo(0);
                if (next.IsName(stateName)) return;
                _animator.CrossFadeInFixedTime(stateName, 0.05f, 0);
                _currentAnimState = stateName;
                return;
            }
            if (st.IsName(stateName))
            {
                _currentAnimState = stateName;
                return;
            }
            _animator.CrossFadeInFixedTime(stateName, fade, 0);
            _currentAnimState = stateName;
        }

        /// <summary>受击白闪 / 母体狂暴红光 —— 只改属性块，不动共享材质。
        /// 【2026-12-02 用户需求】删除"低血全身闪烁"设定（改为头顶血条 + 伤害飘字）</summary>
        private void ApplyHitFeedback()
        {
            // 【2026-11】发光(Emission)在某些模型材质上未必开启 _EMISSION 关键字，只靠它可能"看不到"；
            // 因此所有状态同时改基础色(_Color) —— 对模型/白盒都可见
            if (Time.time < _flashUntil)
            {
                SetEmission(Color.white * 2.5f);
                SetTint(Color.white);
            }
            else if (Time.time < _rageUntil)
            {
                SetEmission(new Color(0.55f, 0.04f, 0.02f));
                SetTint(_baseColor);
            }
            else if (Time.time < _speedBoostUntil)
            {
                // 【2026-12-11 技能可见化】G 加速期间身体发光（进化紫 / 母体金）——
                // 旧版只有速度变化，玩家完全看不出它"开了技能"
                SetEmission(TierFxColor(_form) * 0.55f);
                SetTint(_baseColor);
            }
            else if (StealthFactor > 0f)
            {
                // 【生化Z 隐身】压暗融进阴影
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 6f);
                SetEmission(Color.black * (0.25f + 0.2f * pulse));
                SetTint(Color.Lerp(_baseColor, Color.black, 0.65f));
            }
            else
            {
                // 【2026-12-16】常态不发光：档位识别交给骨骼上的局部病变配件
                SetEmission(Color.black);
                SetTint(_baseColor);
            }
        }

        private void SetEmission(Color color)
        {
            if (_renderers == null || _renderers.Length == 0) return;
            if (_lastEmission == color) return;
            _lastEmission = color;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                float mul = _handTintMul != null && i < _handTintMul.Length ? _handTintMul[i] : 1f;
                _mpb.SetColor(EmissionColorId, mul > 1f ? color + HandEmissionLift : color);
                r.SetPropertyBlock(_mpb);
            }
        }

        private void SetTint(Color color)
        {
            if (_renderers == null || _renderers.Length == 0) return;
            if (_lastTint == color) return;
            _lastTint = color;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                float mul = _handTintMul != null && i < _handTintMul.Length ? _handTintMul[i] : 1f;
                _mpb.SetColor(MainColorId, color * mul);
                r.SetPropertyBlock(_mpb);
            }
        }

        /// <summary>
        /// 首帧 LateUpdate 一次性把模型贴地/居中 —— Instantiate 同帧的 Renderer.bounds
        /// 是占位值，用它算偏移会把模型甩出几米（同佣兵 FitBody 的教训）
        /// </summary>
        private void LateUpdate()
        {
            // 母体 Z 箱强化到期还原
            if (_motherBoostExpireTime > 0f && Time.time >= _motherBoostExpireTime)
            {
                _speed = _baseSpeed;
                _motherBoostExpireTime = 0f;
            }
            // 【2026-12-11】Animator 求值之后，把被动画平移的模型根水平夹回（修屠夫"飘离血条/滑步"）
            ClampMotionRootDrift();
            // 【2026-12-13】走路时抑制手臂摆动（Animator 求值之后才能覆盖骨骼姿态）
            DampenWalkArmSwing();
            // 【2026-12-02】头顶血条：朝向摄像机 + 比例刷新
            FaceHpBarToCamera();
            UpdateHpBar();
            // 【2026-12-11 修"感官穿墙"】大体型僵尸视觉去穿插（只动模型，不动 root/命中体）
            UpdateVisualDepenetration();
            // 【2026-12-09】物理兜底：agent 位移穿过未烘焙障碍时回退/跳跃（必须放在 agent 位移之后）
            EnforcePhysicsMoveGuard();
        }

        /// <summary>
        /// 【2026-12-13 修"走路手臂乱摆"】缓存左右上臂骨：
        /// Humanoid 走 Avatar 映射；Generic（CAT/A3DLib 骨架）按名字模糊匹配。
        /// 找不到就留空 —— 阻尼逻辑自动跳过，不影响任何模型。
        /// </summary>
        private void CacheArmBones()
        {
            _upperArmL = null;
            _upperArmR = null;
            _upperArmSmoothReady = false;
            if (_animator != null && _animator.avatar != null && _animator.avatar.isHuman)
            {
                _upperArmL = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                _upperArmR = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            }
            if ((_upperArmL == null || _upperArmR == null) && _body != null)
            {
                _upperArmL = FindUpperArmBone(_body.transform, true);
                _upperArmR = FindUpperArmBone(_body.transform, false);
            }
        }

        /// <summary>Generic 骨架按名字找上臂（"L UpperArm" / "upperarm_l" / "LeftUpperArm" 等写法）</summary>
        private static Transform FindUpperArmBone(Transform root, bool left)
        {
            var all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t == null) continue;
                string n = t.name.ToLowerInvariant();
                if (!n.Contains("upperarm") && !n.Contains("upper_arm")) continue;
                bool isLeft = n.Contains("left") || n.Contains("_l") || n.Contains("l_")
                              || n.Contains(" l ") || n.Contains("l upperarm") || n.Contains("l_upperarm");
                bool isRight = n.Contains("right") || n.Contains("_r") || n.Contains("r_")
                               || n.Contains(" r ") || n.Contains("r upperarm") || n.Contains("r_upperarm");
                if (left && isLeft && !isRight) return t;
                if (!left && isRight && !isLeft) return t;
            }
            return null;
        }

        /// <summary>
        /// 走路/待机时抑制上臂摆动 —— "Walk fwd 02" 的人类步态会大摆双臂，僵尸应近乎垂手。
        /// 做法：先对动画姿态做低通得到"均值姿态"，再把当前姿态朝均值混合，
        /// 摆幅按 WalkArmSwingKeep（0.10）衰减，均值姿态保留 → 不会变成 T-pose。
        /// 攻击/受击/跳跃/死亡期间完全不干预，保留原动画幅度。
        /// </summary>
        private void DampenWalkArmSwing()
        {
            if (_upperArmL == null && _upperArmR == null) return;
            if (_state != State.Chase && _state != State.Idle) return;   // 攻击/死亡保留完整动画
            if (_hopTime > 0f || _pendingLeap) return;                    // 跳跃/攀爬瞬间
            if (Time.time < _hitAnimUntil) return;                        // 受击抽搐

            float k = 1f - Mathf.Exp(-WalkArmSmoothRate * Time.deltaTime);
            if (!_upperArmSmoothReady)
            {
                if (_upperArmL != null) _upperArmLSmoothed = _upperArmL.localRotation;
                if (_upperArmR != null) _upperArmRSmoothed = _upperArmR.localRotation;
                _upperArmSmoothReady = true;
            }
            float keepBack = 1f - WalkArmSwingKeep;
            if (_upperArmL != null)
            {
                _upperArmLSmoothed = Quaternion.Slerp(_upperArmLSmoothed, _upperArmL.localRotation, k);
                _upperArmL.localRotation = Quaternion.Slerp(_upperArmL.localRotation, _upperArmLSmoothed, keepBack);
            }
            if (_upperArmR != null)
            {
                _upperArmRSmoothed = Quaternion.Slerp(_upperArmRSmoothed, _upperArmR.localRotation, k);
                _upperArmR.localRotation = Quaternion.Slerp(_upperArmR.localRotation, _upperArmRSmoothed, keepBack);
            }
        }

        /// <summary>
        /// 【2026-12-11 修"屠夫模型飘离血条/滑步"】
        /// 兵种专属模型（A3DLib 3ds Max CAT 骨架）的动画会把整体位移写进嵌套模型根
        /// （ZombieButcher_OneHanded 等）的 localPosition，而不是走 Root Motion ——
        /// `Animator.applyRootMotion=false` 只拦 Avatar 根运动，拦不住这类普通曲线 →
        /// 模型整体漂出模型根（血条/配件仍挂在根上 → 视觉"分离"），切换片段时又跳回（"瞬移"）。
        /// 这里在 LateUpdate（Animator 求值之后）只把水平 XZ 夹回绑定位置：
        /// Y 一律不动 —— 否则会破坏动画的起伏/下蹲，出现"半身入土 / 悬浮"。
        /// </summary>
        private void ClampMotionRootDrift()
        {
            if (_state == State.Die) return;
            if (_motionRoot != null)
            {
                Vector3 lp = _motionRoot.localPosition;
                Vector3 bind = _motionRootBindPos;
                float x = lp.x, z = lp.z;
                bool changed = false;
                if (Mathf.Abs(lp.x - bind.x) > MotionRootDeadband) { x = bind.x; changed = true; }
                if (Mathf.Abs(lp.z - bind.z) > MotionRootDeadband) { z = bind.z; changed = true; }
                if (changed) _motionRoot.localPosition = new Vector3(x, lp.y, z);   // 只改 XZ，Y 原样保留
            }
            // 兜底：位移被烘在 Hips 上时（模型根不动），大漂移同样夹回水平位置；Y 不动
            if (_hipsBone != null)
            {
                Vector3 hp = _hipsBone.localPosition;
                float x = hp.x, z = hp.z;
                bool changed = false;
                if (Mathf.Abs(hp.x - _hipsBindLocalPos.x) > HipsDriftDeadband) { x = _hipsBindLocalPos.x; changed = true; }
                if (Mathf.Abs(hp.z - _hipsBindLocalPos.z) > HipsDriftDeadband) { z = _hipsBindLocalPos.z; changed = true; }
                if (changed) _hipsBone.localPosition = new Vector3(x, hp.y, z);
            }
        }

        /// <summary>
        /// 寻路推进 —— NavMesh 就绪走 agent（自动绕掩体 + 友军分离），
        /// 未就绪降级直线（旧行为，保底可玩）。返回是否走了 agent 路径。
        /// </summary>
        private bool MoveAlongNav(Vector3 dest, float speed)
        {
            if (_agent != null && _agent.enabled)
            {
                // off-mesh 自愈 —— 漂出网面（Z箱挖洞/烘焙缝隙）时 Unity 会反复拽回最近网面点，
                // 观感"走几步闪回"。主动吸附，吸附失败直接降级直线（同佣兵口径）
                if (!_agent.isOnNavMesh)
                {
                    // 【2026-12-05】吸附回网面也要防隔墙：目标点与当前点之间有墙就不 Warp
                    bool healed = BotPerception.SampleNavPoint(transform.position, out var back)
                        && !BotPerception.WorldCapsuleBlocked(transform.position + Vector3.up,
                            back + Vector3.up, 0.4f);
                    if (healed) _agent.Warp(back);
                    else
                    {
                        _agent.enabled = false;
                        return false;
                    }
                }

                _agent.isStopped = false;
                _agent.speed = speed;
                _destTimer -= Time.deltaTime;
                // 【2026-12-13 修"僵尸几乎不移动"】旧版每 0.25s 无条件重设目的地：
                // 每次 SetDestination 都会作废当前路径并重新计算，尸潮期大量代理同时重算
                // → 路径长期处于 pending，agent 每秒只挪几厘米。现在改为：
                //   · 路径计算中（pathPending）绝不重设；
                //   · 目标相对 agent 当前目的地的位移 >1.5m 才重设（追击移动目标仍然及时）；
                //   · 没有路径时才按 0.5s 间隔重试。
                if (!_agent.pathPending)
                {
                    // 【2026-12-13 修"僵尸站桩"】必须与 agent **当前实际目的地**比较：
                    // 旧版比的是自己缓存的上次值，一旦别的系统（卡死翻越/垂直追击/回退 Warp）
                    // 把 destination 改成脚下，这里就永远认为"没变"、不再纠正 → 僵尸永久站桩。
                    float destMoved = Vector3.Distance(_agent.destination, dest);
                    if (destMoved > 1.5f || (!_agent.hasPath && _destTimer <= 0f))
                    {
                        _destTimer = 0.5f;
                        // 【2026-12-06 修"打一个、周围僵住"】不再把邻伴分离向量叠加到目的地。
                        // 【2026-12-13】目标站在非网面处（围栏/箱顶/屋顶）时，先吸附到最近可走点，
                        // 否则 SetDestination 会得到 0 长度/无效路径（remainingDistance=0/Infinity）。
                        Vector3 navDest = dest;
                        if (MapNavMeshBaker.IsReady
                            && NavMesh.SamplePosition(dest, out var navHit, DestinationSnapRadius, NavMesh.AllAreas))
                            navDest = navHit.position;
                        _agent.SetDestination(navDest);
                    }
                }

                // 【2026-12-13 修"僵尸站桩不动"】路径看门狗：目标站在箱顶/围栏/断开的网面岛上时，
                // SetDestination 拿不到有效路径（hasPath=false、remainingDistance=0），僵尸会永远站着，
                // 而距离缩短全靠目标自己走过来。连续 1.5s 无可用路径 → 关掉 agent，
                // 退回下面带胶囊体检的直线推进（保证能接近目标）；navRetry 会定时吸附回网面重开 agent。
                if (!_agent.hasPath && !_agent.pathPending
                    && Vector3.Distance(transform.position, dest) > 2f)
                {
                    _noPathTimer += Time.deltaTime;
                    if (_noPathTimer < 1.5f) return true;
                    _noPathTimer = 0f;
                    _agent.enabled = false;   // 落到直线兜底
                    _navRetryTimer = 6f;      // 给直线推进留出足够窗口，避免"开→关"每 1.5s 抖动
                }
                else
                {
                    _noPathTimer = 0f;
                    return true;
                }
            }
            // 降级直线 —— 【2026-11 修穿模】旧版纯直线无任何体检：agent 在烘焙完成前出生/
            // 掉出网面时僵尸会永久贴着这条路径直穿墙体与人类。与佣兵同款两件套：
            //   1. 烘焙就绪每 2s 重试吸附网面、重开 agent（回到有碰撞的主路径）
            //   2. 每步胶囊扫掠体检，撞世界几何就停
            if (_agent != null && MapNavMeshBaker.IsReady)
            {
                _navRetryTimer -= Time.deltaTime;
                if (_navRetryTimer <= 0f)
                {
                    _navRetryTimer = 2f;
                    if (BotPerception.SampleNavPoint(transform.position, out var on)
                        && !BotPerception.WorldCapsuleBlocked(transform.position + Vector3.up,
                            on + Vector3.up, 0.4f))
                    {
                        _agent.enabled = true;
                        _agent.Warp(on);
                        return true;
                    }
                }
            }

            Vector3 dir = dest - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.0001f)
            {
                dir.Normalize();
                Vector3 next = transform.position + dir * (speed * Time.deltaTime);

                var selfCol = GetComponent<CapsuleCollider>();
                bool colOn = selfCol != null && selfCol.enabled;
                if (selfCol != null) selfCol.enabled = false;
                int wallMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
                // 【2026-12-05】统一世界几何校验：包含 MinimapHidden 边界墙，过滤角色实体
                bool blocked = BotPerception.WorldCapsuleBlocked(transform.position + Vector3.up * 1f,
                    next + Vector3.up * 1f, 0.4f);
                if (selfCol != null) selfCol.enabled = colOn;

                if (!blocked)
                {
                    // 【2026-11 修"浮空行走"】降级路径无 agent 贴网面 —— 悬空出生/被击退后
                    // 直线位移保持原 Y 永远飘着；每步向下短射线贴地
                    if (Physics.Raycast(next + Vector3.up * 0.6f, Vector3.down, out var gHit, 2.5f,
                            wallMask, QueryTriggerInteraction.Ignore)
                        && gHit.normal.y > 0.6f)
                        next.y = gHit.point.y + 0.05f;

                    transform.position = next;
                    _baseRot = Quaternion.LookRotation(dir);
                }
            }
            return false;
        }

        // ================================================================
        // 【2026-11 修"堆叠走路"】位置级分离 —— 僵尸互推 + 推离佣兵/玩家
        // ================================================================

        private float _sepTimer;
        private readonly System.Collections.Generic.List<Transform> _preyBuf = new System.Collections.Generic.List<Transform>(20);

        /// <summary>分离半径 —— 母体体型大一档（推开距离更远，观感"大个子占地方"）；
        /// 2026-11 修穿模：0.34→0.44 / 母体 0.55→0.62，与胶囊半径对齐</summary>
        public float SeparationRadius => _isMother ? 0.62f : 0.44f;

        /// <summary>
        /// 【2026-12-04 玩家侧确定性让位】玩家 MoveSplit 前调用 —— 本帧移动产生的
        /// 与玩家的胶囊重叠立即让位。BOT 侧 Update 尾部的钳制受提前 return 分支与
        /// 脚本执行顺序影响存在漏帧，玩家侧调用与 CC.Move 同帧同脚本，时序确定。
        /// 返回是否实际弹开（供玩家侧 SyncTransforms 降频）。
        /// </summary>
        /// <summary>【2026-12-16】僵尸根胶囊与玩家 CC 建立一次性 IgnoreCollision 配对。
        /// 只屏蔽物理碰撞/挤压，射线命中不受影响；玩家重生换了 CC 会自动补建。</summary>
        public void IgnorePlayerPush(Collider playerCollider)
        {
            if (_rootCol == null || playerCollider == null) return;
            if (!_ignoredPlayerColliders.Add(playerCollider)) return;
            Physics.IgnoreCollision(_rootCol, playerCollider, true);
        }

        /// <summary>玩家 CC.Move 前调用：先确保互不推动，再按真实胶囊半径只挪僵尸，避免视觉重叠。</summary>
        public bool EjectFromPlayer(Collider playerCollider)
        {
            IgnorePlayerPush(playerCollider);
            return BotPerception.ClampToPlayer(_agent, transform, _rootCol);
        }

        /// <summary>【2026-12-16】机制型「接触感染」：无需攻击，僵尸胶囊触到人类胶囊即感染。
        /// 不按攻击距离/目标血量/伤害来源判断；猎犬不携带该技能，仍走伤害致死感染。
        /// 玩家僵尸替身的 Update 被禁用，由 FpsPlayerController 手动调用本方法。</summary>
        public void TickTouchInfection()
        {
            if (_prog == null || !_prog.HasPassive(MutationEffect.ContactInfect)) return;
            if (IsDead || IsHopping) return;
            if (_match != null && !_match.DamageAllowed) return;

            _touchInfectTimer -= Time.deltaTime;
            if (_touchInfectTimer > 0f) return;
            _touchInfectTimer = 0.1f;

            float myRadius = _rootCol != null
                ? Mathf.Max(0.01f, _rootCol.bounds.extents.x)
                : SeparationRadius;
            Vector3 self = transform.position;

            var pc = FpsPlayerController.Instance;
            if (pc != null && !pc.IsDead && !pc.IsZombieForm)
            {
                Vector3 d = self - pc.transform.position;
                d.y = 0f;
                if (d.magnitude <= myRadius + pc.BodyRadius + 0.05f
                    && Mathf.Abs(pc.transform.position.y - self.y) <= MaxMeleeVerticalGap)
                {
                    pc.TakeDamage(9999f, self, this, fromMelee: false);
                    return;
                }
            }

            if (_match == null) return;
            var mercs = _match.Mercs;
            for (int i = 0; i < mercs.Count; i++)
            {
                var m = mercs[i];
                if (m == null || m.IsDead) continue;
                Vector3 d = self - m.transform.position;
                d.y = 0f;
                // 分离间隙约 0.12m，仍在"触碰"口径内
                if (d.magnitude <= myRadius + m.BodyRadius + 0.15f
                    && Mathf.Abs(m.transform.position.y - self.y) <= MaxMeleeVerticalGap)
                {
                    m.TakeDamage(9999f, self, this);
                    return;
                }
            }
        }

        private void SeparateNow()
        {
            // 【生化Z 人梯堆叠】跳跃点堆叠窗口内豁免分离（CSOL 叠罗汉上墙，v1.1 §3.2）——
            // 只影响正在爬墙的个体，常规行走分离不受干扰
            if (Time.time < _stackExemptUntil) return;

            // 【2026-12-04 修"碰撞推人"】位移测速：上个分离周期（~0.1s）挪了 <0.3m/s = 静止。
            // 静止的僵尸（攻击/硬直/驻留）不再参与分离 Warp —— 只有"移动方"让位，
            // 等效模型互撞但不推动另一方（与 MercAIController 同口径）
            Vector3 p = transform.position;
            float dt = Time.time - _lastSepTime;
            Vector3 d = p - _lastSepPos; d.y = 0f;
            bool idle = _lastSepTime > 0f && dt > 0.01f && d.magnitude / dt < 0.3f;
            _lastSepPos = p; _lastSepTime = Time.time;

            float my = SeparationRadius;
            // 同族僵尸互推（间隙 0.12 → 视觉不贴面）
            BotPerception.Separate(_agent, transform, my, CollectZombieTransforms(), 0.44f, idle);

            // 推离佣兵 + 玩家（攻击距离 1.8m > 分离距离 ~0.9m，不干扰出爪）
            _preyBuf.Clear();
            if (_match != null)
            {
                var ms = _match.Mercs;
                for (int i = 0; i < ms.Count; i++)
                {
                    var m = ms[i];
                    if (m != null && !m.IsDead) _preyBuf.Add(m.transform);
                }
            }
            var pc = FpsPlayerController.Instance;
            if (pc != null && !pc.IsDead) _preyBuf.Add(pc.transform);
            BotPerception.Separate(_agent, transform, my, _preyBuf, 0.48f, idle);
        }

        private Vector3 _lastSepPos;
        private float _lastSepTime = -999f;

        private readonly System.Collections.Generic.List<Transform> _allyBuf = new System.Collections.Generic.List<Transform>(12);
        private System.Collections.Generic.List<Transform> CollectZombieTransforms()
        {
            _allyBuf.Clear();
            if (_match == null) return _allyBuf;
            var zs = _match.Zombies;
            for (int i = 0; i < zs.Count; i++)
            {
                var z = zs[i];
                if (z != null && !z.IsDead && z != this) _allyBuf.Add(z.transform);
            }
            return _allyBuf;
        }

        /// <summary>统计某点 radius 内的佣兵数（玩家 + AI）—— 母体技能时机判定用</summary>
        private int CountMercsNear(Vector3 center, float radius)
        {
            int n = 0;
            var pc = FpsPlayerController.Instance;
            if (pc != null && !pc.IsDead
                && Vector3.Distance(center, pc.transform.position) <= radius) n++;
            if (_match != null)
            {
                var mercs = _match.Mercs;
                for (int i = 0; i < mercs.Count; i++)
                {
                    var m = mercs[i];
                    if (m != null && !m.IsDead
                        && Vector3.Distance(center, m.transform.position) <= radius) n++;
                }
            }
            return n;
        }

        private void HandleChase()
        {
            // 【2026-12-09 人梯】被同伴选为垫脚：站定不动，让同伴踩上头顶
            if (Time.time < _stackBaseUntil)
            {
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh) _agent.isStopped = true;
                return;
            }
            // 人梯第一段（跳到同伴头顶）期间锁住 root，等第二段 Warp 上高台
            if (_pendingLeap)
            {
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh) _agent.isStopped = true;
                return;
            }

            // 【2026-11 受击硬直】按武器决定的停顿期间：停步（朝向仍跟目标）
            if (Time.time < _staggerUntil)
            {
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh) _agent.isStopped = true;
                return;
            }

            // 【2026-12-13 用户规则】蜘蛛网等技能也只减速、不定身
            // （_rootUntil 保留字段但不再参与移动门禁）

            Vector3 targetPos = GetChaseTargetPos();
            if (targetPos == default) return;

            float dist = HorizontalDistanceTo(targetPos);
            // 【2026-11】垂直落差过大（目标在高台/空中）不进入攻击态 —— 否则地面僵尸会原地空挥
            bool reachable = Mathf.Abs(targetPos.y - transform.position.y) <= MaxMeleeVerticalGap;
            if (dist <= AttackRange && reachable)
            {
                _state = State.Attack;
                _stateTimer = AttackInterval;   // 【2026-12-06】进入攻击立刻出第一爪（走 HandleAttack 的完整挥击）
                return;
            }

            // 追击目的地 —— 目标点 + 实例固定侧翼偏置（±6m 绕行，僵尸群从两侧合围
            // 而不是全员一条直线怼脸）；远处有新鲜嘶吼且猎物尚远 → 先奔集结点合流
            Vector3 dest = targetPos;
            if (dist > 25f && Time.time - _rallyTime < 5f)
                dest = _rallyPos;
            else if (dist > 8f)
            {
                // 侧翼绕行只在远距离段生效；8m 内切回直线 ——
                // 否则偏置点会把寻路终点甩出攻击距离，僵尸永远挠不到人
                Vector3 to = targetPos - transform.position; to.y = 0f;
                if (to.sqrMagnitude > 0.01f)
                    dest = targetPos + Vector3.Cross(to.normalized, Vector3.up) * _flankOffset;
            }
            _chaseDest = dest;   // 【卡死翻越】记录当前追击目的地

            // 速度 = 基础 × 负伤暴走 × 技能增益 × 英雄阶段狂暴 × 变异技能（乘法叠加）
            // 【2026-12-11】Rage×G 原本叠到 ×2.25（母体 4→9 m/s，比玩家冲刺还快），
            // AI 僵尸钳到 ×1.8；玩家僵尸替身（IsPlayerProxy）不变，保持原手感。
            float skillMul = 1f;
            if (Time.time < _rageUntil) skillMul *= _rageFactor;
            if (Time.time < _speedBoostUntil) skillMul *= BioZConfig.SkillGSpeedMul;
            if (!IsPlayerProxy) skillMul = Mathf.Min(skillMul, AiMaxSkillSpeedMul);
            float mult = (_hpEnraged ? EnrageMultiplier : 1f) * skillMul;
            if (Time.time < _heroBerserkUntil) mult *= BioZConfig.HeroZombieBerserkSpeed;
            if (_prog != null)
            {
                mult *= _prog.GetSpeedMul();
                float crisisDashSlope = _prog.GetCrisisDashPerMissingPercent();
                if (crisisDashSlope > 0f)   // 危机冲刺 —— 按 0–1 的缺血比例提高移速
                    mult *= 1f + crisisDashSlope * (1f - Mathf.Clamp01(_hp / _maxHp));
            }
            // 【2026-12-06】武器命中减速：只降移速，不再靠硬直停步
            if (Time.time < _weaponSlowUntil) mult *= _weaponSlowFactor;
            float moveSpeed = _speed * mult;

            // 【2026-12-09 用户需求：僵尸主动上屋顶/高台】
            // 目标垂直高出近战窗口时，先判断 NavMesh 是否真能走到（楼梯/斜坡）。
            // 走不到就改道攀爬点/包围点并尝试攀爬跳 —— 不再把屋顶坐标交给
            // SetDestination 后在正下方站桩（旧版直接症状）。
            if (targetPos.y - transform.position.y > MaxMeleeVerticalGap)
            {
                if (HandleVerticalChase(targetPos, moveSpeed)) return;
            }
            else if (_targetUnreachable)
            {
                // 目标回到同层 —— 立刻解除垂直模式，恢复常规卡死翻越
                _targetUnreachable = false;
                _verticalApproach = Vector3.zero;
            }

            if (_agent != null && _agent.enabled)
            {
                MoveAlongNav(dest, moveSpeed);
                // 朝向走实际路径方向（velocity），绕过掩体时身体跟着路径转
                Vector3 v = _agent.velocity; v.y = 0f;
                if (v.sqrMagnitude > 0.01f) _baseRot = Quaternion.LookRotation(v.normalized);
            }
            else
            {
                MoveAlongNav(dest, moveSpeed);   // 内部已更新 _baseRot（直线方向）
            }
        }

        // ================================================================
        // 【2026-12-09 用户需求】垂直追击 —— 玩家站屋顶/高台时主动找路上
        // ================================================================

        /// <summary>
        /// 垂直追击处理。返回 true = 本帧已接管移动（调用方直接 return）；
        /// false = 目标其实可达（有楼梯/斜坡）或没有 NavMesh，交回常规追击。
        /// 只在目标明显高于自身时被调用，不改变地面追击手感。
        /// </summary>
        private bool HandleVerticalChase(Vector3 targetPos, float speed)
        {
            // 降级模式（烘焙未就绪/off-mesh）不做 NavMesh 可达性判断 —— 交回直线追击保底
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || !MapNavMeshBaker.IsReady)
                return false;

            _verticalProbeTimer -= Time.deltaTime;
            if (_verticalProbeTimer <= 0f)
            {
                _verticalProbeTimer = BioZConfig.RoofChaseProbeInterval + Random.Range(0f, 0.15f);

                if (IsPathReachable(targetPos))
                {
                    // 有楼梯/斜坡能走上去 → 常规追击自己会走路径
                    _targetUnreachable = false;
                    _verticalApproach = Vector3.zero;
                    VLog($"可达 dy={targetPos.y - transform.position.y:0.0} → 走常规路径");
                    return false;
                }

                _targetUnreachable = true;
                // 已有有效接近点就不重算；到达/目标跑远后才重新挑（省 CalculatePath 开销）
                if (_verticalApproach == Vector3.zero
                    || HorizontalDistanceTo(_verticalApproach) <= 1.2f
                    || FlatDistance(_verticalApproach, targetPos) > 12f)
                    _verticalApproach = PickVerticalApproach(targetPos);
                VLog($"不可达 dy={targetPos.y - transform.position.y:0.0} 接近点={_verticalApproach}");
            }

            if (!_targetUnreachable) return false;

            // 【2026-12-09 多段攀爬】刚跳上中间落脚点（窗台/箱子）：先原地尝试下一段，
            // 不要立刻走回地面接近点 —— 否则刚上去就自己走下来，永远上不了高屋顶。
            if (Time.time < _justClimbedUntil)
            {
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh) _agent.isStopped = true;
                if (_hopTime <= 0f && Time.time >= _verticalHopTimer && TryClimbToTarget(targetPos))
                {
                    _verticalProbeTimer = 0f;
                    _justClimbedUntil = Time.time + 2.5f;
                    _verticalHopTimer = Time.time;   // 落地视觉结束即可尝试下一段
                    _wallFailCount = 0;
                    _wallWaitUntil = 0f;
                    return true;
                }
                return true;   // 站在落脚点上等下一跳，不走开
            }

            // 【2026-12-09 人梯】攀爬失败后的短暂等待：留在墙脚让同伴聚拢（人梯需要多人同点）
            if (Time.time < _wallWaitUntil)
            {
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh) _agent.isStopped = true;
                return true;
            }

            // 移动目标：攀爬点/包围点；都没有就先压到目标网面投影（之后继续尝试攀爬）
            Vector3 dest = _verticalApproach != Vector3.zero ? _verticalApproach : targetPos;
            _chaseDest = dest;
            MoveAlongNav(dest, speed);

            if (_agent != null && _agent.enabled)
            {
                Vector3 v = _agent.velocity; v.y = 0f;
                if (v.sqrMagnitude > 0.01f) _baseRot = Quaternion.LookRotation(v.normalized);
            }

            // 走向接近点长时间无位移（路径断在另一块网面/被墙挡死）→ 换包围点，避免原地蹭墙
            if (_verticalApproach != Vector3.zero
                && HorizontalDistanceTo(_verticalApproach) > BioZConfig.VerticalClimbArriveDist)
            {
                _verticalProgressTimer += Time.deltaTime;
                if (_verticalProgressTimer >= 1.5f)
                {
                    if (Vector3.Distance(transform.position, _verticalLastPos) < 0.4f)
                        _verticalApproach = NextSiegeOrbitPoint(targetPos);
                    _verticalProgressTimer = 0f;
                    _verticalLastPos = transform.position;
                }
            }
            else
            {
                _verticalProgressTimer = 0f;
                _verticalLastPos = transform.position;
            }

            // 到点后尝试爬上去；失败就换一个方位继续找可攀爬面（不再原地站着）
            // 没有接近点（环采样全失败）时：只要已贴近目标脚下也持续尝试，别干等
            bool canTryClimb = _verticalApproach != Vector3.zero
                ? HorizontalDistanceTo(dest) <= BioZConfig.VerticalClimbArriveDist
                : HorizontalDistanceTo(targetPos) <= 6f;
            if (canTryClimb)
            {
                if (Time.time >= _verticalHopTimer)
                {
                    _verticalHopTimer = Time.time + BioZConfig.VerticalHopCooldown;
                    if (TryClimbToTarget(targetPos))
                    {
                        _verticalProbeTimer = 0f;    // 上去了，立刻重新评估下一段
                        _justClimbedUntil = Time.time + 2.5f;   // 优先续跳，别走回地面
                        _verticalHopTimer = Time.time;
                        _wallFailCount = 0;
                        _wallWaitUntil = 0f;
                        return true;
                    }
                    _wallFailCount++;
                    VLog($"攀爬失败#{_wallFailCount} pos={transform.position} 接近点={_verticalApproach} 目标={targetPos}");
                    if (_wallFailCount >= 3)
                    {
                        // 连续失败 → 换一面继续找可攀爬面（与冷却同步，避免每帧采样）
                        _wallFailCount = 0;
                        _wallWaitUntil = 0f;
                        _verticalApproach = NextSiegeOrbitPoint(targetPos);
                    }
                    else
                    {
                        // 先原地站 1.2s 等同伴聚拢 —— 人梯需要多只僵尸在同一段墙脚
                        _wallWaitUntil = Time.time + BioZConfig.StackWaitSeconds;
                    }
                }
            }
            return true;
        }

        /// <summary>NavMesh 是否能完整走到目标（且路径终点真的接近目标）</summary>
        private bool IsPathReachable(Vector3 targetPos)
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh) return true;
            // 运行时懒创建 —— 见字段处注释：不能在构造函数/字段初始化器里 new NavMeshPath()
            if (_verticalPath == null) _verticalPath = new NavMeshPath();
            if (!NavMesh.CalculatePath(transform.position, targetPos, NavMesh.AllAreas, _verticalPath))
                return false;
            if (_verticalPath.status != NavMeshPathStatus.PathComplete) return false;
            int n = _verticalPath.corners.Length;
            if (n == 0) return false;
            // 部分实现会给出"吸到楼下"的 Complete 路径 —— 终点离目标太远仍算不可达
            // （用 1.2m 容差：目标就在网面上时终点=目标，任何明显垂直偏移都说明没连通）
            return Vector3.Distance(_verticalPath.corners[n - 1], targetPos) <= 1.2f;
        }

        /// <summary>
        /// 挑一个"能帮僵尸接近高处目标"的点：
        /// ① 预置跳跃点里离目标最近的（僵尸聚集到建筑攀爬面，而非全图乱跑）
        /// ② 目标脚下的包围环点（低于目标、可达）
        /// ③ 目标网面投影兜底
        /// </summary>
        private Vector3 PickVerticalApproach(Vector3 targetPos)
        {
            // ① 预置跳跃点
            var pts = BioZClimbPoints.Points;
            Vector3 bestClimb = Vector3.zero;
            float bestScore = float.MaxValue;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector3 p = pts[i];
                float selfD = HorizontalDistanceTo(p);
                if (selfD > BioZConfig.RoofApproachRadius) continue;
                float targetD = FlatDistance(p, targetPos);
                if (targetD > 8f) continue;   // 只认目标所在建筑附近的跳跃点，避免全图乱跑
                float score = targetD + selfD * 0.25f;
                if (score < bestScore) { bestScore = score; bestClimb = p; }
            }
            if (bestClimb != Vector3.zero) return bestClimb;

            // ② 共享"最近外墙点" —— 固定世界角采样取离目标最近的一点；
            // 所有追击同一目标的僵尸算出的点一致，才能在同一段墙脚聚拢搭人梯。
            if (_sharedSiegePoint != Vector3.zero && Time.time < _sharedSiegeUntil
                && FlatDistance(_sharedSiegeTarget, targetPos) < 3f)
                return _sharedSiegePoint;

            Vector3 best = Vector3.zero;
            float bestD = float.MaxValue;
            for (int i = 0; i < 8; i++)
            {
                float ang = i * (Mathf.PI * 2f / 8f);   // 固定世界角（不是自身方位）→ 全员同点
                Vector3 p = SampleRingGround(targetPos, ang);
                if (p == Vector3.zero) continue;
                float d = FlatDistance(p, targetPos);
                if (d < bestD) { bestD = d; best = p; }
            }
            if (best != Vector3.zero)
            {
                _sharedSiegePoint = best;
                _sharedSiegeTarget = targetPos;
                _sharedSiegeUntil = Time.time + 2f;
                return best;
            }

            // ③ 兜底：只接受"和当前脚底同层、且寻路可达"的点 ——
            // 旧版直接吸目标正下方，可能吸到 5m 高平台/屋顶（日志实证：接近点 y=5.57，
            // 僵尸在 y=2.16 根本走不过去），反而贴墙蹭出穿模观感。
            if (NavMesh.SamplePosition(targetPos, out var down, 4f, NavMesh.AllAreas)
                && Mathf.Abs(down.position.y - transform.position.y) <= 1.5f
                && IsPathReachable(down.position))
                return down.position;
            return Vector3.zero;
        }

        /// <summary>
        /// 沿目标某方位找一个"建筑外侧、头顶开阔"的地面点：
        /// 半径从 5m 递增取第一个走出屋檐的环点，再朝目标探外墙、站到墙外 1.6m ——
        /// 只有站在这个位置，攀爬跳的 1.0~2.4m 前向探测才够得着屋檐。
        /// </summary>
        private Vector3 SampleRingGround(Vector3 targetPos, float angRad)
        {
            int geomMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
            Vector3 dirXZ = new Vector3(Mathf.Cos(angRad), 0f, Mathf.Sin(angRad));
            var ringRadii = BioZConfig.RoofSiegeRingRadii;
            for (int r = 0; r < ringRadii.Length; r++)
            {
                Vector3 cand = targetPos + dirXZ * ringRadii[r];
                if (!NavMesh.SamplePosition(cand, out var hit, 4f, NavMesh.AllAreas)) continue;
                if (hit.position.y > targetPos.y - 1.0f) continue;   // 别吸到目标所在屋顶网面上
                if (hit.position.y > transform.position.y + 1.5f) continue;   // 别选走不上去的高台
                Vector3 ground = hit.position;

                // 朝目标水平探外墙 → 挪到墙外 1.6m（探屋檐距离才够）
                Vector3 toT = targetPos - ground; toT.y = 0f;
                float dist = toT.magnitude;
                if (dist > 2f)
                {
                    Vector3 tdir = toT / dist;
                    if (Physics.Raycast(ground + Vector3.up * 1.0f, tdir, out var wallHit, dist,
                            geomMask, QueryTriggerInteraction.Ignore)
                        && Vector3.Dot(wallHit.normal, -tdir) > 0.5f)
                    {
                        Vector3 near = wallHit.point - tdir * 1.6f;
                        near.y = ground.y;
                        if (NavMesh.SamplePosition(near, out var nearHit, 2f, NavMesh.AllAreas))
                            ground = nearHit.position;
                    }
                }

                // 头顶必须开阔 —— 排除"仍站在屋檐下/建筑内部"的点
                if (Physics.Raycast(ground + Vector3.up * 0.5f, Vector3.up, out _, 8f, geomMask,
                        QueryTriggerInteraction.Ignore)) continue;
                return ground;
            }
            return Vector3.zero;
        }

        /// <summary>攀爬失败后绕目标换一个方位，保持绕行施压（避免所有僵尸挤在同一点站桩）</summary>
        private Vector3 NextSiegeOrbitPoint(Vector3 targetPos)
        {
            _siegeOrbitAngle += Random.Range(50f, 80f);
            for (int i = 0; i < 4; i++)
            {
                float ang = (_siegeOrbitAngle + i * 90f) * Mathf.Deg2Rad;
                Vector3 p = SampleRingGround(targetPos, ang);
                if (p != Vector3.zero) return p;
            }
            return Vector3.zero;
        }

        /// <summary>
        /// 尝试爬到高处目标：正前方高台边缘 → 攀爬跳（放宽到 MaxVerticalHopRise）；
        /// 站在预置跳跃点 → 人梯 + 原翻越兜底。成功返回 true（内部已 Warp + 跳跃视觉）。
        /// </summary>
        private bool TryClimbToTarget(Vector3 targetPos)
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh) return false;

            Vector3 dir = targetPos - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.04f) dir = _baseRot * Vector3.forward;
            else dir.Normalize();

            float feetY = transform.position.y;

            // 【2026-12-09 多段攀爬 + 技能兜底】
            // 普通僵尸单段最多爬 MaxVerticalHopRise（3.5m），落地后 _verticalProbeTimer 清零
            // 会重新评估下一段 —— 5~7m 屋顶靠中间窗台/箱子分两段上。
            // 激活"跳袭"（JumpBoost）时，本段落差上限放大到 SkillLeapRise，作为光墙兜底。
            float boost = _prog != null ? _prog.GetJumpBoost() : 1f;
            bool skillLeap = boost > 1.01f;
            float maxRise = skillLeap
                ? Mathf.Min(BioZConfig.SkillLeapRise, BioZConfig.MaxVerticalHopRise * boost)
                : BioZConfig.MaxVerticalHopRise;

            // ① 攀爬跳 —— minRise 至少 1m（太矮的台阶交给常规寻路），只接受真的往上爬
            if (BotPerception.TryFindLedgeCrossing(transform.position, dir, maxRise,
                    out var landing, out var rise, maxRise + 0.5f, MaxMeleeVerticalGap - 0.2f)
                && landing.y - feetY >= MaxMeleeVerticalGap - 0.2f)
            {
                // Warp 前做弧线净空校验：不通就换接近点/人梯，绝不跳穿墙
                float arc = HopArcFor(rise);
                if (!HopArcClear(transform.position, landing, arc))
                {
                    VLog($"弧线受阻 landing={landing}");
                    return false;
                }
                WarpHop(landing, rise);
                VLog($"攀爬成功 rise={landing.y - feetY:0.0} skillLeap={skillLeap} landing={landing}");
                if (skillLeap) _verticalHopTimer = Time.time + 4f;   // 技能跳额外冷却，避免连跳瞬移
                return true;
            }

            // ② 【2026-12-09 人梯】找不到可直接上的台面 → 召集身边同伴垫脚，
            //    踩到同伴头顶再跳（总高度 = 层数×1.8m + 单段 3.5m，最多 3 层 ≈ 7.1m）。
            if (Time.time >= _stackTryTimer && TryStackLeap(targetPos, dir, feetY))
                return true;

            // ③ 已站在预置跳跃点 → 踩人梯 + 原翻越（1.2m 以内的矮台/矮墙）
            if (BioZClimbPoints.Nearest(transform.position, 2.2f) != null)
            {
                TryStackAtClimbPoint();
                if (BotPerception.FindVaultPoint(transform.position, targetPos, out var vault)
                    && vault.y - feetY >= -0.5f)
                {
                    float vr = Mathf.Max(0.5f, vault.y - feetY);
                    if (HopArcClear(transform.position, vault, HopArcFor(vr)))
                    {
                        WarpHop(vault, vr);
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// 【2026-12-09 人梯】把身边 1~2 只同样上不去的同伴变成"垫脚"：
        /// 先跳到同伴头顶（root 不动，仅视觉），再从头顶 Warp 到高处。
        /// 只在"直接攀爬找不到台面"时调用；ID 小的当底座，避免两只互相踩。
        /// </summary>
        private bool TryStackLeap(Vector3 targetPos, Vector3 dir, float feetY)
        {
            if (_match == null) return false;
            var zs = _match.Zombies;
            int bases = 0;
            float topY = transform.position.y;
            Vector3 basePos = transform.position;   // 第一只垫脚的位置（人梯塔基）
            int myId = GetInstanceID();

            for (int i = 0; i < zs.Count && bases < BioZConfig.StackMaxBases; i++)
            {
                var ally = zs[i];
                if (ally == null || ally == this || ally.IsDead || ally.IsPlayerProxy) continue;
                // 只找"同样想上高处、没在跳跃"的同伴；ID 小者当底座，避免互相踩
                if (!ally._targetUnreachable || ally._hopTime > 0f) continue;
                if (ally.GetInstanceID() > myId) continue;
                if (Time.time < ally._stackBaseUntil) continue;   // 已被别的同伴占用
                if (Vector3.Distance(transform.position, ally.transform.position)
                    > BioZConfig.StackAllySearchRadius) continue;
                ally.BraceAsStackBase();
                if (bases == 0) basePos = ally.transform.position;   // 塔基取第一只垫脚
                bases++;
                topY = Mathf.Max(topY, ally.transform.position.y + BioZConfig.StackBoostPerZombie * bases);
            }
            if (bases == 0) return false;
            _stackTryTimer = Time.time + 1.5f;   // 失败也有冷却，别每 1.2s 反复消耗垫脚同伴

            float maxRise = BioZConfig.MaxVerticalHopRise;
            float boost = _prog != null ? _prog.GetJumpBoost() : 1f;
            if (boost > 1.01f) maxRise = Mathf.Min(BioZConfig.SkillLeapRise, maxRise * boost);
            Vector3 top = new Vector3(basePos.x, topY, basePos.z);

            // 从同伴头顶继续找屋檐落点（2 层时头顶可能已经高过屋檐，所以 minRise 放到 -0.5）
            if (!BotPerception.TryFindLedgeCrossing(top, dir, maxRise,
                    out var landing, out var rise, maxRise + 0.5f, -0.5f))
                return false;
            // 落点不能比人梯顶端低太多（不许踩着同伴往下跳）
            if (landing.y < top.y - 0.8f) return false;
            // 必须真的比当前脚下高 1m 以上（人梯不能变成原地蹦）
            if (landing.y - feetY < MaxMeleeVerticalGap - 0.2f) return false;

            // 两段跳都要做弧线净空校验，避免"踩头那一下/上屋檐那一下"穿墙
            float arc1 = HopArcFor(Mathf.Max(0.5f, top.y - transform.position.y));
            if (!HopArcClear(transform.position, top, arc1)) return false;
            float arc2 = HopArcFor(rise);
            if (!HopArcClear(top, landing, arc2))
            {
                VLog($"人梯弧线受阻 landing={landing}");
                return false;
            }

            _stackTryTimer = Time.time + BioZConfig.StackTryCooldown;
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh) _agent.isStopped = true;
            // 攀爬者同样短暂豁免分离，避免第一段起跳时被同伴挤走
            _stackExemptUntil = Time.time + BioZConfig.StackBraceSeconds;
            // 无模型（玩家替身/白盒）直接 Warp，不需要两段跳视觉
            if (_body == null)
            {
                _agent.Warp(landing);
                return true;
            }

            // 第一段：root 从当前位置跳到同伴头顶（命中体同步，不再只有模型在动）
            Vector3 from = transform.position;
            StartHop(from, top, Mathf.Max(0.5f, top.y - from.y));
            // 第二段：第一段结束的那一帧由 UpdateHop 执行 WarpHopFrom(top → landing)
            _pendingLeap = true;
            _pendingLeapFrom = top;
            _pendingLeapLanding = landing;
            _pendingLeapRise = rise;
            VLog($"人梯 {bases + 1} 层 → 落差 {landing.y - feetY:0.0} landing={landing}");
            return true;
        }

        /// <summary>水平面距离（忽略 Y）—— 垂直追击选点用</summary>
        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private void HandleAttack()
        {
            // 【2026-12-06】受击硬直期间：攻击也停手（受击者自己受影响，不影响其他僵尸）
            if (Time.time < _staggerUntil)
            {
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh) _agent.isStopped = true;
                return;
            }

            // 进攻击状态先钉住寻路 —— 否则 agent 还沿着上一段路径继续走，绕着目标转圈
            if (_agent != null && _agent.enabled) _agent.isStopped = true;

            Vector3 targetPos = GetChaseTargetPos();
            if (targetPos == default) return;

            float dist = HorizontalDistanceTo(targetPos);

            // 【2026-11】目标在高台/空中（垂直落差过大）→ 退回追击，避免原地空挥
            if (Mathf.Abs(targetPos.y - transform.position.y) > MaxMeleeVerticalGap)
            {
                _state = State.Chase;
                return;
            }

            // 攻击中始终盯住目标（朝向基准，前倾在 Update 叠加）
            Vector3 fd = targetPos - transform.position;
            fd.y = 0f;
            if (fd.sqrMagnitude > 0.0001f) _baseRot = Quaternion.LookRotation(fd.normalized);

            // 目标拉开距离 —— 退回追击
            if (dist > AttackRange * 2f)
            {
                _state = State.Chase;
                return;
            }

            // 【生化Z】攻速倍率（嗜血狂暴技能 + 英雄阶段僵尸狂暴）
            float atkMul = _prog != null ? _prog.GetAttackIntervalMul() : 1f;
            if (Time.time < _heroBerserkUntil) atkMul /= BioZConfig.HeroZombieBerserkAttack;

            // 【生化Z 攻击前摇】（PRD v1.1 §3.2）—— 抬手 0.35s 后才结算伤害，
            // 给玩家"看到抬手→拉开距离"的闪避窗口；前摇结束目标已出范围则挥空
            _stateTimer += Time.deltaTime / atkMul;
            if (_stateTimer >= AttackInterval && _windupUntil <= 0f)
            {
                _stateTimer = 0f;
                _windupUntil = Time.time + 0.35f;      // 前摇窗口
                PlayAttackAnimation(AttackInterval * Mathf.Max(0.15f, atkMul));   // 完整挥击（按节奏加速）
                _lungeUntil = Time.time + 0.22f;       // 每次出手配一段前扑 —— "挠人"动作感
            }
            if (_windupUntil > 0f && Time.time >= _windupUntil)
            {
                _windupUntil = 0f;
                if (dist <= ScratchReach)
                    HitClosestMerc(targetPos);
            }

            // 攻击中仍然贴脸微调（不移动会隔着 1.7m 空挥）
            if (dist > AttackRange)
            {
                Vector3 dir = targetPos - transform.position;
                dir.y = 0f;
                dir.Normalize();
                LungeMove(dir * _speed * Time.deltaTime * 0.6f);
            }
        }

        /// <summary>
        /// 动态追击目标 —— 找最近的存活佣兵（玩家优先 + 最近 AI 佣兵）。
        /// 返回 Vector3.zero 表示无目标
        /// </summary>
        private Vector3 GetChaseTargetPos()
        {
            Vector3 best = Vector3.zero;
            float bestDist = float.MaxValue;

            // 玩家（僵尸形态的玩家是"自己人"—— 不追不打）
            var pc = FpsPlayerController.Instance;

            // 【生化Z 嘲讽】（PRD v1.1 §4.2）—— 被嘲讽者 15m 内强制转火，覆盖最近目标逻辑
            if (pc != null && !pc.IsDead && !pc.IsZombieForm && pc.Progression != null
                && pc.Progression.TauntActive && HorizontalDistanceTo(pc.transform.position) <= 15f)
                return pc.transform.position;
            if (_match != null)
            {
                var mercs = _match.Mercs;
                for (int i = 0; i < mercs.Count; i++)
                {
                    var m = mercs[i];
                    if (m == null || m.IsDead || m.Progression == null) continue;
                    if (!m.Progression.TauntActive) continue;
                    float d = HorizontalDistanceTo(m.transform.position);
                    if (d <= 15f) return m.transform.position;
                }
            }

            // 【烟雾弹遮蔽】藏在烟幕里的人类不被"最近目标"逻辑锁定（嘲讽是嘶吼，可穿透烟雾）
            if (pc != null && !pc.IsDead && !pc.IsZombieForm
                && !BioZZone.IsConcealed(pc.transform.position))
            {
                float d = HorizontalDistanceTo(pc.transform.position);
                if (d < bestDist) { bestDist = d; best = pc.transform.position; }
            }

            // AI 佣兵 —— 通过 MatchController 查询（内部已过滤烟雾遮蔽）
            if (_match != null)
            {
                var merc = _match.GetNearestAliveMerc(transform.position);
                if (merc != null && !merc.IsDead)
                {
                    float d = HorizontalDistanceTo(merc.transform.position);
                    if (d < bestDist) { bestDist = d; best = merc.transform.position; }
                }
            }

            return best;
        }

        /// <summary>【2026-12-13】近战必须面朝目标 —— 防止"背后/侧后方隔空感染"。
        /// 旧阈值 0.15（±81°）几乎等于侧后方也能抓；收紧到 0.35（约 ±70°）。</summary>
        private bool InMeleeFront(Vector3 targetPos)
        {
            Vector3 to = targetPos - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude < 0.09f) return true;   // 贴身/重叠时不判朝向
            return Vector3.Dot(transform.forward, to.normalized) >= 0.35f;
        }

        /// <summary>
        /// 攻击命中 —— 优先攻击准的最近佣兵（玩家 / AI）
        /// </summary>
        private float ScratchReach => _isHound ? AttackRange + AttackHitTolerance
            : _prog?.ScratchReach(AttackRange + AttackHitTolerance) ?? (AttackRange + AttackHitTolerance);

        private void HitClosestMerc(Vector3 fromPos)
        {
            // 【2026-12-14】跳跃/攀爬期间不允许隔着空中位移感染人类
            if (IsHopping) return;

            // 玩家（僵尸形态的玩家是"自己人"—— 跳过，直接找 AI 佣兵）
            // 【烟雾弹遮蔽】藏在烟幕里的玩家不被爪击（僵尸失去目标，转打 AI 佣兵）
            var pc = FpsPlayerController.Instance;
            if (pc != null && !pc.IsDead && !pc.IsZombieForm && !BioZZone.IsConcealed(pc.transform.position)
                && Mathf.Abs(pc.transform.position.y - transform.position.y) <= MaxMeleeVerticalGap)
            {
                float d = HorizontalDistanceTo(pc.transform.position);
                if (d <= ScratchReach && InMeleeFront(pc.transform.position)
                    && (d <= AttackRange + AttackHitTolerance || !BotPerception.WorldLineBlocked(
                        transform.position + Vector3.up, pc.transform.position + Vector3.up)))
                {
                    // 【2026-12-03 轻重击】启用轻重击口径时按攻击计数分轻/重（每 N 击第 N 击重击）；
                    // 旧口径（lightDmg<0）维持单一 _attackDamage（生化Z 零波及）
                    float dmgToPlayer;
                    if (_lightDamage >= 0f)
                    {
                        _attackCounter++;
                        dmgToPlayer = (_attackCounter % _heavyEveryN == 0) ? _heavyDamage : _lightDamage;
                    }
                    else
                    {
                        dmgToPlayer = _attackDamage;
                    }

                    // 【2026-12-16 新规则】僵尸任何攻击命中人类一律感染，不再按贴身距离、
                    // 目标血量或僵尸技能判断；猎犬例外，仍按撕咬扣血，HP 归零后才感染。
                    float applied = _isHound ? dmgToPlayer : 9999f;
                    pc.TakeDamage(applied, transform.position, this, fromMelee: false);

                    // 【2026-11 用户需求】僵尸出手也要涨经验/等级（BOT 僵尸同样能升级学技能）
                    if (_prog != null) { _prog.AddDamageXp(applied); _prog.AddEnergyDealt(applied); }

                    return;   // 一次出手只打一个（近优先）
                }
            }

            // AI 佣兵
            if (_match != null)
            {
                var merc = _match.GetNearestAliveMerc(transform.position);
                if (merc != null && !merc.IsDead)
                {
                    float d = HorizontalDistanceTo(merc.transform.position);
                    if (d <= ScratchReach
                        && (d <= AttackRange + AttackHitTolerance || !BotPerception.WorldLineBlocked(
                            transform.position + Vector3.up, merc.transform.position + Vector3.up))
                        && Mathf.Abs(merc.transform.position.y - transform.position.y) <= MaxMeleeVerticalGap
                        && InMeleeFront(merc.transform.position))
                    {
                        // 【2026-12-16 新规则】僵尸任何攻击命中佣兵一律感染；猎犬走伤害，HP 归零后才感染。
                        float applied = _isHound ? _attackDamage : 9999f;
                        merc.TakeDamage(applied, transform.position, this);

                        // 【2026-11 用户需求】感染成功给僵尸大量经验 —— BOT 僵尸也能持续升级、学僵尸技能
                        if (_prog != null) { _prog.AddDamageXp(applied); _prog.AddEnergyDealt(applied); }
                    }
                }
            }
        }

        /// <summary>
        /// 普通级击杀佣兵计数 —— MatchController 在佣兵死亡回调里调用。
        /// 感染数达到阈值（默认 3）时返回 true：普通级 → 进化级，进化级 → 母体级。
        /// </summary>
        public bool RegisterMercKill(int evolveThreshold)
        {
            _mercKills++;
            return _mercKills >= evolveThreshold;
        }
        private int _mercKills;   // 当前等级形态下的感染数（进化后换壳清零）

        private float HorizontalDistanceTo(Vector3 targetPos)
        {
            Vector3 d = targetPos - transform.position;
            d.y = 0f;
            return d.magnitude;
        }

        // ================================================================
        // 受击 / 暴走 / 死亡
        // ================================================================

        /// <summary>
        /// 玩家僵尸的"替身"标记（【2026-11 玩家感染转化】）——
        /// 替身不跑 AI 不掉真血：受击重定向回玩家 HP，玩家死亡时替身随葬
        /// </summary>
        public bool IsPlayerProxy { get; set; }

        public void TakeDamage(float dmg, Vector3 hitPoint)
        {
            TakeDamage(dmg, hitPoint, fromMelee: false);
        }

        /// <summary>
        /// 带伤害来源的受击 —— fromMelee 决定死亡后是否复活
        /// （【2026-11 用户需求】枪/炸弹打死的僵尸 6 秒后原地复活，近战刀杀是真死亡）
        /// pierce01 = 玩家破甲弹头比例（铁壁吸收盾按 1-pierce 生效）
        /// </summary>
        public void TakeDamage(float dmg, Vector3 hitPoint, bool fromMelee, float pierce01 = 0f,
            bool fromLocalPlayer = false, bool isDot = false)
            => TakeDamage(dmg, hitPoint, fromMelee, pierce01, WeaponKind.Rifle, null, false, true,
                fromLocalPlayer, isDot);

        /// <summary>带武器类型的受击重载 —— 击退/停顿强度按武器区分（【2026-11 用户需求】）
        /// attackerName：击杀归属显示名（右上角信息流"XXX 击杀 XXX"用），可为 null
        /// headshot：枪械射线通过头部命中体和遮挡校验后传入；普通伤害不推断爆头。
        /// applyStagger：false = 本次命中不触发硬直/击退（霰弹枪同枪多弹丸只结算一次）
        /// fromLocalPlayer：【2026-12-14】true = 本地玩家造成的伤害，才允许弹伤害数字；
        /// isDot：【2026-12-14】true = 持续伤害（火区/疫苗雾/光环），弹黄色中字。</summary>
        public void TakeDamage(float dmg, Vector3 hitPoint, bool fromMelee, float pierce01, WeaponKind weaponKind,
            string attackerName = null, bool headshot = false, bool applyStagger = true,
            bool fromLocalPlayer = false, bool isDot = false, UnityEngine.Object directHumanGunSource = null)
        {
            if (_state == State.Die) return;

            // 【2026-12-09 用户需求】回合时间到/胜负已定 → 僵尸不再受到任何伤害（人类打僵尸无效），
            // 直到下一回合重新开始。爆炸/火焰等区域结算也统一从这里被拦下。
            if (_match != null && !_match.DamageAllowed) return;

            // 【2026-12-09 用户需求】重生出生保护 1 秒 —— 模型已出现但无法被攻击（不掉血、不弹飘字）
            if (IsSpawnInvulnerable) return;

            // 记录最后一击来源 —— 死亡播报需要"谁击杀的"
            if (!string.IsNullOrEmpty(attackerName)) _lastAttackerName = attackerName;

            if (isDot) directHumanGunSource = null;

            // 玩家僵尸替身不结算伤害；来源与真杀标记一起交给玩家本体。
            if (IsPlayerProxy)
            {
                var pc = FpsPlayerController.Instance;
                if (pc != null) pc.TakeDamage(dmg, hitPoint, null, fromMelee, directHumanGunSource);
                return;
            }

            // 【2026-12-03 终结者护盾】钢铁壁垒生效中 → 伤害减半（爆头判定前先折）
            if (ShieldActive) dmg *= BioZConfig.SkillGShieldReduce;

            // 爆头由射线命中阶段确认；钢铁头盔只减免爆头增伤部分。
            // 本地玩家仍沿用原有红色大字提示，不改变伤害倍率或显示规则。
            bool critHit = !fromMelee && !isDot && headshot;
            if (critHit)
            {
                dmg *= 1f + (BioZConfig.HeadshotDamageMul - 1f)
                     * (1f - (_prog != null ? _prog.GetHeadshotResist() : 0f));
            }

            if (directHumanGunSource != null && directHumanGunSource == PainMemorySource)
                dmg *= _prog != null ? _prog.GetPainMemoryMultiplier() : 1f;

            // 【生化Z】铁壁吸收盾 —— 致命伤先扣盾（v1.0 §4.2）；钢铁铠甲全局减伤
            if (_prog != null)
            {
                dmg *= 1f - _prog.GetDamageTakenReduce();
                float absorbed = dmg - _prog.ConsumeAbsorb(dmg, pierce01);
                // 【2026-12-09】只有真正打掉血才播血雾 —— 护盾全额吸收时血条不会变，
                // 旧版仍飙血会让玩家误判"打中了但没掉血"。
                if (absorbed > 0f && absorbed < dmg) ZombieFx.Blood(hitPoint, Vector3.up, 4, 0.8f);
                dmg -= absorbed;
                if (dmg <= 0f) return;

                // 【技能文档 v2 背刺反击】近战 + 攻击者在背后（dot(僵尸朝向, 指向攻击者) < -0.7）
                // → 攻击者（玩家）缴械 5s + 反伤 25～50
                if (fromMelee && _prog.HasPassive(MutationEffect.BackstabCounter))
                {
                    var pc2 = FpsPlayerController.Instance;
                    if (pc2 != null && !pc2.IsDead && !pc2.IsZombieForm)
                    {
                        Vector3 toAttacker = pc2.transform.position - transform.position;
                        toAttacker.y = 0f;
                        if (toAttacker.sqrMagnitude > 0.01f
                            && Vector3.Dot(_baseRot * Vector3.forward, toAttacker.normalized) < -0.7f)
                            pc2.ApplyBackstabCounter(5f, 25f * _prog.SkillLevelScale());
                    }
                }

                // 【技能文档 v2 分摊伤害】【2026-12-06 平衡】20% 转嫁 4m 内友军（非递归直扣），
                // 自己只回复转嫁量的一半 —— 旧版"转嫁 60% + 回复 60%"会变成净回血，直接无敌。
                float shareRatio = _prog.GetShareDamageRatio();
                if (shareRatio > 0f)
                {
                    float transfer = dmg * Mathf.Clamp01(shareRatio);
                    int shared = DistributeSharedDamage(transfer);
                    if (shared > 0)
                    {
                        dmg -= transfer;
                        _hp = Mathf.Min(_maxHp, _hp + transfer * 0.5f);
                    }
                }

                _prog.AddTakenXp(dmg);              // 承伤经验（v1.0 §4.1 僵尸口径）
            }

            // 【2026-11 用户需求】濒死近战处决：血量低于阈值时，任何近战命中一击必杀
            if (fromMelee && _hp > 0f && _hp <= _maxHp * MeleeExecuteRatio)
            {
                dmg = Mathf.Max(dmg, _hp + 1f);
                ZombieFx.Blood(hitPoint, Vector3.up, 16, 1.4f);
            }

            _hp -= dmg;
            _killedByMelee = fromMelee;
            _totalDamageTaken += dmg;   // 集火威胁评估用（SquadCoordinator 读 PlayerDamageDealt）
            _lastDamagedTime = Time.time;           // 生化Z：再生脱战锚点刷新
            _flashUntil = Time.time + 0.12f;   // 受击白闪（ApplyHitFeedback 还原）
            _hitAnimUntil = Time.time + 0.28f; // 受击抽搐（普通人形 Damage / 母体 GetHit）
            // 【2026-12-14 用户需求】只弹本地玩家造成的伤害：普通白小字 / 暴击红大字 / 持续黄中字
            // BOT 打僵尸不弹字（fromLocalPlayer=false），避免别人伤害刷满自己屏幕
            if (fromLocalPlayer)
            {
                FpsDamagePopup.Spawn(hitPoint, dmg, isDot ? FpsDamagePopup.DamageKind.OverTime
                    : critHit ? FpsDamagePopup.DamageKind.Critical : FpsDamagePopup.DamageKind.Normal);
            }
            UpdateHpBar();

            // 【2026-11 用户需求】受击停顿 + 击退强度按武器区分
            // 【2026-12-06】霰弹同枪多弹丸：只有第一颗弹丸结算硬直/击退，后续只扣血
            if (applyStagger) ApplyWeaponStagger(weaponKind, hitPoint);

            // 血雾 —— 从命中点朝身体外飞溅
            Vector3 outward = hitPoint - (transform.position + Vector3.up * (_isMother ? 1.1f : 0.95f));
            ZombieFx.Blood(hitPoint, outward, _isMother ? 12 : 8, _isMother ? 1.25f : 1f);

            // 负伤暴走 —— 一次性触发（CF 生化：残血母体反而更危险）
            if (!_hpEnraged && _hp > 0f && _hp < _maxHp * EnrageHpRatio)
            {
                _hpEnraged = true;
            }

            if (_hp <= 0f) Die(directHumanGunSource);
        }

        /// <summary>分摊伤害转嫁 —— 4m 内存活友军均分（非递归直扣血），返回实际分摊份数</summary>
        private int DistributeSharedDamage(float transfer)
        {
            if (_match == null || transfer <= 0f) return 0;
            var zs = _match.Zombies;

            // 先收集（避免边扣血边遍历）
            var allies = new System.Collections.Generic.List<ZombieEnemy>(4);
            for (int i = 0; i < zs.Count; i++)
            {
                var a = zs[i];
                if (a == null || a == this || a.IsDead || a.IsPlayerProxy) continue;
                if (Vector3.Distance(transform.position, a.transform.position) <= 4f) allies.Add(a);
            }
            if (allies.Count == 0) return 0;

            float each = transfer / allies.Count;
            for (int i = 0; i < allies.Count; i++) allies[i].ApplySharedDamage(each);
            return allies.Count;
        }

        /// <summary>分摊伤害承接 —— 直接扣血不走受击管线（防递归分摊/白闪/经验）</summary>
        private void ApplySharedDamage(float v)
        {
            if (_state == State.Die) return;
            _hp -= v;
            _flashUntil = Time.time + 0.1f;
            if (_hp <= 0f)
            {
                _killedByMelee = false;
                Die();
            }
        }

        /// <summary>僵尸版生命补液 —— 上限按基准×技能倍率重算，增量同步补进当前血</summary>
        private void RecomputeMaxHpFromSkills()
        {
            float newMax = _baseMaxHp * (_prog != null ? _prog.GetMaxHpMul() : 1f);
            float diff = newMax - _maxHp;
            _maxHp = newMax;
            if (diff > 0f) _hp += diff;
        }

        private bool _killedByMelee;   // 死亡时是否死于近战（Die → MatchController 决定复活与否）

        /// <summary>技能狂暴 —— RageSkill 写（时限内移速/攻速 ×factor）</summary>
        public void ApplyRage(float duration, float factor)
        {
            _rageUntil = Time.time + duration;
            _rageFactor = factor;
            // 攻速简化实现：狂暴期间攻击节奏计时按倍率快进 ——
            // 在 HandleAttack 的累计处乘 factor 太绕，直接把已累计时间前置折算
            _stateTimer += AttackInterval * (factor - 1f) * 0.5f;
            // 【2026-12-11 技能可见化】红光爆发 + 头顶技能名
            ZombieFx.SkillBurst(transform.position, RageFxColor, 30, 1.15f);
            ShowSkillLabel("狂暴", RageFxColor);
        }

        /// <summary>母体践踏的视觉反馈 —— StompSkill 命中后调用（扬尘环 + 红色爆发 + 技能名）</summary>
        public void PlayStompShockwave()
        {
            ZombieFx.Stomp(transform.position);
            ZombieFx.SkillBurst(transform.position, RageFxColor, 30, 1.3f);
            ShowSkillLabel("践踏", RageFxColor);
        }

        /// <summary>
        /// 母体抢 Z 箱强化 —— 移速 ×1.5 时限内（生化Z 机制）
        /// 实现：直接加在 _speed 上，时限结束还原
        /// </summary>
        private float _motherBoostExpireTime;
        private float _baseSpeed;
        public void ApplyMotherBoost(float duration)
        {
            if (!_isMother) return;
            if (_motherBoostExpireTime == 0f) _baseSpeed = _speed;
            _speed = _baseSpeed * 1.5f;
            _motherBoostExpireTime = Time.time + duration;
            // 状态到期在 LateUpdate 里处理
        }

        internal UnityEngine.Object PainMemorySource { get; set; }

        private void Die(UnityEngine.Object directHumanGunSource = null)
        {
            PainMemorySource = directHumanGunSource;
            _state = State.Die;
            if (!_isHound && !IsPlayerProxy && _match is BiochemicalZMatch bioZ)
                bioZ.SpawnBlackHole(transform.position, _prog);
            _prog?.MarkDead();   // 生化Z：停止成长推进

            // 击杀音效 —— 母体更低沉（3D 世界音，附近玩家都能听到）
            FpsSfx.PlayZombieDeath(transform.position, _isMother);

            // 通知对战控制器 —— 计数 + 复活调度（近战击杀除外）+ 发布击杀事件（fps_kill）
            if (_match != null) _match.OnZombieKilled(this, _killedByMelee, _lastAttackerName);

            // 停止移动/碰撞（保留渲染，尸体留 3 秒）
            if (_agent != null) _agent.enabled = false;
            var col = GetComponent<Collider>();
            if (col != null) col.enabled = false;
            // 【2026-12-02】死亡隐藏头顶血条
            if (_hpBarRoot != null) _hpBarRoot.gameObject.SetActive(false);

            // 死亡动画 —— 兵种专属模型/终结者有真实倒地剪辑；Zombie_Man 的 Damage 只是抽搐，配合侧倒协程
            if (_animator != null && _animator.runtimeAnimatorController != null)
            {
                _animator.speed = 1f;
                _currentAnimState = null;   // 强制重播（普通僵尸受击态与死亡态同名）
                _animator.CrossFadeInFixedTime(_dieState, 0.1f, 0);
                _currentAnimState = _dieState;
            }

            ZombieFx.Blood(transform.position + Vector3.up * (_isMother ? 1.1f : 0.95f),
                Vector3.up, _isMother ? 18 : 12, _isMother ? 1.4f : 1.1f);

            StartCoroutine(DeathRoutine());
        }

        private IEnumerator DeathRoutine()
        {
            if (_hasModel && _fakeDeathFall && _body != null)
            {
                // Zombie_Man 没有死亡剪辑 —— 0.3s 受击后侧倒，再轻微下沉
                // （普通/进化/母体三档只要是感染者家族都走这里，避免倒地长片段里"躺着起身"）
                yield return new WaitForSeconds(0.3f);
                Quaternion start = _body.transform.localRotation;
                Quaternion end = start * Quaternion.Euler(0f, 0f, 78f);
                float t = 0f;
                while (t < 0.5f)
                {
                    t += Time.deltaTime;
                    _body.transform.localRotation = Quaternion.Slerp(start, end, Mathf.Clamp01(t / 0.5f));
                    yield return null;
                }
                Vector3 p0 = transform.position;
                t = 0f;
                while (t < 0.35f)
                {
                    t += Time.deltaTime;
                    transform.position = p0 + Vector3.down * (0.25f * Mathf.Clamp01(t / 0.35f));
                    yield return null;
                }
                SetTint(new Color(0.35f, 0.32f, 0.3f));
            }
            else
            {
                // 兵种专属模型 / 终结者的倒地剪辑播完再微微下沉
                yield return new WaitForSeconds(0.9f);
                Vector3 p0 = transform.position;
                float t = 0f;
                while (t < 0.45f)
                {
                    t += Time.deltaTime;
                    transform.position = p0 + Vector3.down * (0.35f * Mathf.Clamp01(t / 0.45f));
                    yield return null;
                }
                SetTint(new Color(0.35f, 0.32f, 0.3f));
            }

            SetEmission(Color.black);
            yield return new WaitForSeconds(DestroyDelay - 1.2f);
            ReturnBodyToPool();   // 【2026-12-05】模型骨架归还池 —— 只销毁逻辑根对象
            Destroy(gameObject);
        }
    }
}
