/**
 * MercAIController.cs
 * ------------------------------------------------------
 * FPS AI 佣兵 —— 高智商 BOT 改造版（感知 → 效用决策 → NavMesh 行动 三层）
 *
 * 架构（2026-11 高智商 BOT 改造 P1~P4 落地）：
 *   感知层  BotPerception：视锥 110°/45m + 视线 + 6s 记忆；
 *           听觉走 EventBus（GunshotEvent/ZombieRoarEvent），10Hz tick 按 botId 错帧
 *   决策层  效用分选目标（仇恨 100 > 集火 50 > 可见 40 > 距离衰减），
 *           行为分支：Engage（反应延迟+散布走火）/ ChaseLastKnown / Investigate（听声）/
 *           Regroup（残局抱团）/ Guardian 回拉 / 低血后撤
 *   行动层  NavMeshAgent 寻路（会绕集装箱/钢架）+ 友军分离转向（不挤坨）；
 *           烘焙未就绪时降级直线移动，对战链路永远可玩
 *
 * 与 MatchController 的通信：
 *   1. MatchController 调 Setup 注入引用 + 难度档案 + 小队角色
 *   2. 被感染 HP→0：merc.OnMercKilled?.Invoke(merc, _lastAttacker)
 */

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Dawn.Core;   // EventBus / GunshotEvent / ZombieRoarEvent

namespace Dawn.Gameplay.FPS
{
    public class MercAIController : MonoBehaviour, IDamageable
    {
        // ---- 调参常量 ----
        private const float MaxHp = 100f;
        private const float Damage = 28f;
        private const float FireRate = 4f;              // 发/秒 → 间隔 0.25s
        private const float AttackRange = 40f;          // 开火距离（≈视锥 45m 内）
        private const float ChaseRange = 80f;           // 超过这个距离直接放弃
        private const float BackstepHpRatio = 0.3f;     // 血量 30% 以下后撤保命
        private const float WalkSpeed = 3.8f;
        private const float SprintSpeed = 6f;
        private const float GunshotHearRadius = 30f;    // 自己枪声传播半径（给队友听觉用）

        // ---- 组件 ----
        private BiochemicalMatchBase _match;
        private NavMeshAgent _agent;                    // 寻路行动层（烘焙未就绪时 enabled=false）
        private BotProfile _profile = BotProfile.Get("default");
        private float _hp = MaxHp;
        private float _fireCooldown;
        private bool _isDead;
        private ZombieEnemy _lastAttacker;   // 最后一次挠我的僵尸 —— 击杀归属（进化链用）
        private ZombieEnemy _hateTarget;     // 仇恨目标：挠过我的僵尸优先报复（效用分最高权重）

        // ---- 感知状态（10Hz tick 刷新）----
        private float _perceptTimer;          // 感知节流计时
        private ZombieEnemy _target;          // 当前效用分最高僵尸
        private bool _targetVisible;
        private Vector3 _lastSeenPos;
        private float _lastSeenTime = -999f;
        private float _acquiredTime;          // 锁定时刻 —— reactionTime 之后才允许开火
        private Vector3 _soundPos;            // 最近听到的枪声/嘶吼位置
        private float _soundTime = -999f;
        private Vector3 _destination;
        private float _destTimer;             // 目的地重设节流（0.25s）
        private float _navRetryTimer;         // 降级模式自愈计时（2026-11 修"有时穿墙"）
        private float _strafeDir = 1f;        // 走位方向（2s 翻转，绕子弹）
        private float _strafeFlipTimer;

        // ---- 事件订阅句柄（OnDisable 必须成对退订，防 BOT 销毁后总线悬挂）----
        private System.Action<GunshotEvent> _onGunshot;
        private System.Action<ZombieRoarEvent> _onRoar;
        private System.Action _unsubGunshot;
        private System.Action _unsubRoar;

        // ---- 事件：HP→0 通知母体化（携带击杀者 —— 进化链需要知道是谁挠死的）----
        public System.Action<MercAIController, ZombieEnemy> OnMercKilled;

        // ---- 战绩与扩展标识（Tab 战绩面板 / BOT 配置档案）----
        public string BotId = "BOT";   // MatchController 生成时赋名（战绩行显示）
        public int Kills;              // 该 BOT 的僵尸击杀数

        // ================================================================
        // 【生化Z】Bot 弹药模型（PRD v1.1 §5.1 FindAmmo 行为的数据基础）——
        //   弹匣 30 / 备弹 120；打空自动换弹；备弹 <30% 且无贴脸威胁 → 寻补给箱
        // ================================================================
        private const int MagSize = 30;
        private const int ReserveMax = 120;
        private const float ReloadSeconds = 1.8f;
        private int _magAmmo = MagSize;
        private int _reserveAmmo = ReserveMax;
        private int _reserveCap = ReserveMax;   // 备弹上限（"备弹补充"技能抬高，拾箱/换弹按它结算）
        private float _reloadTimer;

        // ---- 【生化Z】再生手雷：回合内累积，一次只投一枚 ----
        private const float FragFuseSeconds = 2.6f;
        private const float FragGravity = 18f;
        private const float FragProjectileRadius = 0.07f;
        private int _regenGrenadeRound = -1;
        private float _regenGrenadeProgress;
        private int _regenGrenadeAmmo;
        private Transform _fragProjectile;
        private Vector3 _fragStart;
        private Vector3 _fragVelocity;
        private float _fragAge;
        private float _fragFlightTime;
        private readonly HashSet<ZombieEnemy> _fragVictims = new HashSet<ZombieEnemy>();

        // ---- 【生化Z】成长/英雄/强化状态 ----
        private BioZProgression _prog;              // XP/等级/能量/变异技能（Setup 挂载）
        private bool _isHero;                       // 英雄决战阶段被随机选中
        private float _heroDamageMul = 1f;          // 英雄伤害倍率
        private float _crateBoostUntil;             // Z 箱伤害×2 截止
        private float _lodCheckTimer;               // 远距离 LOD 降频检查（0.5s）
        public BioZProgression Progression => _prog;
        public bool IsHero => _isHero;

        // ---- 渲染占位（胶囊 AI + 颜色区分，框架阶段不接角色模型）----
        private GameObject _body;

        private void Awake()
        {
            BuildBody();

            // 【2026-11 防穿模】根实体胶囊 —— 旧版佣兵全身无碰撞体，玩家/BOT 走过去
            // 时身体直接插进佣兵模型（穿模）。胶囊让玩家 CharacterController 被实体挡住；
            // 玩家子弹（FireAt 过滤队友）与 BOT 射击/感知（GetComponentInParent 过滤）
            // 都不会误伤/被遮挡，行为不变
            var bodyCol = gameObject.AddComponent<CapsuleCollider>();
            bodyCol.radius = 0.45f;   // 2026-11 修穿模：0.4→0.45，与模型肩宽对齐
            bodyCol.height = 1.8f;
            bodyCol.center = new Vector3(0f, 0.9f, 0f);

            // 行动层 —— NavMeshAgent（替代旧 CharacterController 直线冲）
            _agent = gameObject.AddComponent<NavMeshAgent>();
            _agent.acceleration = 8f;
            _agent.stoppingDistance = 1.2f;
            _agent.radius = 0.5f;        // 与烘焙 agentRadius(0.5) 对齐 —— RVO 保持 BOT 间距防互相穿插
            _agent.height = 1.8f;
            _agent.baseOffset = 0f;      // 【闪回根因】默认 baseOffset=height/2=1.0 会把脚底 pivot
                                         // 抬到网面上方 1m —— 位置漂出可走体素，Unity 反复把 agent
                                         // 拽回最近网面点（观感"走几步又回到之前位置"）。pivot 在脚底 → 0
            _agent.updateUpAxis = true;  // 【2026-11 修"浮空行走"】旧版 false 让 agent 忽略
                                         // 网面高度变化 —— 从高处（钢架/平台 Warp 点）走到
                                         // 低处网面时 Y 冻结在出生高度，模型"飘在空中"走路。
                                         // baseOffset=0 修正后该设置不再需要（闪回根因已除）
            _agent.updateRotation = false;   // 朝向由决策层管 —— agent 自动转会和"面向目标开火"打架
            _agent.autoTraverseOffMeshLink = true;
            _agent.enabled = MapNavMeshBaker.IsReady;
            if (_agent.enabled)
            {
                // 出生点吸附网面（钢架顶/悬空点在网面外 → agent 会瘫痪，必须先 Warp）
                Vector3 samplePos;
                if (MapNavMeshBaker.IsReady && BotPerception.SampleNavPoint(transform.position, out samplePos))
                    _agent.Warp(samplePos);
                else
                    _agent.enabled = false;   // 吸附失败 —— 直接降级直线，别让 agent 在网面外抽风
            }
        }

        /// <summary>
        /// 佣兵身体 —— 优先用项目内 Arch 角色模型（CF 提取素材，Resources 路径），
        /// 加载失败降级蓝胶囊。模型无 AnimatorController 资产（Generic 骨骼 + 运行时
        /// 无法造 controller），姿态为绑定静止形 + 整机程序化移动，观感已远好于胶囊。
        /// 碰撞体全部禁用：玩家打不了队友、僵尸近战走距离判定、感知走列表。
        /// </summary>
        private void BuildBody()
        {
            var prefab = Resources.Load<GameObject>("Dawn/Characters/Arch");
            if (prefab != null)
            {
                _body = Instantiate(prefab, transform);
                _body.transform.localPosition = Vector3.zero;
                _body.transform.localScale = Vector3.one;
                // 【2026-11 修"倒立"】Arch 是 3ds Max 导出的 CF 素材（Z-up 轴向），
                // Unity Y-up 下直接实例化整个模型躺倒 —— 绕 X 转 +90° 头朝上脚朝下
                // （-90 会倒立，实测用户截图确认；若后续换标准 Y-up 素材记得删掉这行）
                _body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                _body.name = "Body";
                // 【2026-11 修正"佣兵没在地图内"】Renderer.bounds 在 Instantiate 同帧是占位旧值
                // （首帧剔除后才真实）—— 用它算贴地偏移会把模型视觉甩出几米远。
                // 推迟到第一帧 LateUpdate 再量，且做合理性钳制。
                _bodyNeedsFit = true;
                foreach (var c in _body.GetComponentsInChildren<Collider>(true)) Destroy(c);

                // 【2026-11 补走路动画】Arch 的 Person.controller（Idle/Walk/Jump 状态齐全，
                // 已拷入 Resources）—— 旧版模型无 controller 是"飘着滑步"根因
                var anim = _body.GetComponentInChildren<Animator>(true);
                if (anim == null) anim = _body.AddComponent<Animator>();
                // 【2026-11 修漂浮】优先 Person-Loco（极简 Idle/Walk 双态，状态名与
                // UpdateBodyAnimation 的 CrossFade("Walk"/"Idle") 契约一致，
                // 由 ViewmodelControllerGenerator 自动生成/菜单补生成）。
                // 旧 Person.controller 是 CF 原始状态名（M4_Idle/Walk Pistol...），
                // CrossFade("Walk"/"Idle") 找不到状态静默失败 → 全程默认态滑行。
                var ctrl = Resources.Load<RuntimeAnimatorController>("Dawn/Characters/Person-Loco")
                    ?? Resources.Load<RuntimeAnimatorController>("Dawn/Characters/Person");
                if (ctrl != null)
                {
                    anim.runtimeAnimatorController = ctrl;
                    anim.applyRootMotion = false;   // 位移归 agent —— 根运动会让模型自己走出根节点
                    anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    _anim = anim;
                    CaptureAxisPins();
                }
                return;
            }

            // 降级 —— 蓝胶囊（素材缺失时保持可玩，与旧版一致）
            _body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            _body.transform.SetParent(transform);
            _body.transform.localPosition = new Vector3(0, 1f, 0);
            _body.transform.localScale = new Vector3(0.8f, 0.9f, 0.8f);
            bool urpActive = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            _body.GetComponent<Renderer>().material = new Material(Shader.Find(urpActive ? "Universal Render Pipeline/Lit" : "Standard"))
            {
                color = new Color(0.28f, 0.55f, 0.95f)
            };
            var col = _body.GetComponent<Collider>();
            if (col != null) Destroy(col);
        }

        // ---- 模型贴地适配（首帧 LateUpdate 执行，见 BuildBody 注释）----
        private bool _bodyNeedsFit;
        private float _fitRetryTimer;
        private int _fitAttempts;                  // 量测重试次数（蒙皮 bounds 首帧未就绪时下一轮再试）
        private const int FitMaxAttempts = 16;     // ~4s（0.25s×16）仍拿不到有效 bounds —— 放弃拟合按原样挂枪

        // ---- 轴向钉扎（修"动画一播人类又躺下"）----
        private Transform[] _pinNodes;
        private Quaternion[] _pinRots;
        private Vector3[] _pinPos;
        private bool[] _pinPosEnabled;   // _body 不钉位置（跳跃视觉/贴地拟合要改它）

        private Vector3 _lastGroundPosition;
        private bool _hasGroundPosition;

        private void LateUpdate()
        {
            // NavMeshAgent 不走物理求解；世界几何挡住时回退本帧步长，保留原路径。
            Vector3 now = transform.position;
            if (_hasGroundPosition && _hopTime <= 0f && !IsDead && _agent != null && _agent.enabled
                && _agent.isOnNavMesh && (now - _lastGroundPosition).sqrMagnitude > 0.0001f
                && BotPerception.WorldCapsuleBlocked(_lastGroundPosition + Vector3.up, now + Vector3.up, 0.35f))
                _agent.Move(_lastGroundPosition - now);
            _lastGroundPosition = transform.position;
            _hasGroundPosition = _hopTime <= 0f;
            RestoreAxisPins();   // Animator 在 Update 与 LateUpdate 之间写骨骼 —— 每帧钉回轴向转换节点
            AlignRifleToBody();  // 枪向钉在角色正前 —— 手骨轴向不可靠，保底"枪不歪"
            if (!_bodyNeedsFit) return;

            // 【2026-11 修"漂浮走路"回归】旧版只量测一次 —— 蒙皮 bounds 首帧未就绪时
            // FitBody 直接放弃且不再重试，身体永远停在 prefab 原始高度（CF 素材导出
            // 原点常悬空几十 cm）= 漂浮。现在 0.25s 节流重试，直到量测成功或超次数兜底
            if (_fitRetryTimer > 0f) { _fitRetryTimer -= Time.deltaTime; return; }
            bool done = FitBody();
            if (!done) _fitAttempts++;
            if (done || _fitAttempts >= FitMaxAttempts)
            {
                _bodyNeedsFit = false;
                AttachRifle();   // 贴地量测完成后再挂枪 —— 枪 bounds 不能污染身体拟合
            }
            else _fitRetryTimer = 0.25f;
        }

        // ================================================================
        // 【2026-11 修"拿空气枪"】第三人称手持步枪
        // ================================================================
        // 佣兵播的是 M4 持枪动画（Idle-M4/Walk clip），但 BuildBody 只实例化了角色
        // 模型、没挂任何枪械 → 观感"端着空气枪走路"。
        // AK47 viewmodel prefab 的枪体（PV-AK47）与第一人称手臂（FVIEW_*）是
        // 独立 SkinnedMeshRenderer 节点 —— 整体实例化到右手骨后只留枪体渲染器；
        // FvARM 骨骼层级保留在实例内（枪体蒙皮引用它们，拆走会丢网格）。
        // 位置跟手骨（走路时随手臂摆动），旋转每帧钉到角色正前（CF 手骨轴向
        // 不可预测，纯靠父子旋转大概率枪是歪的 —— 定向钉死是观感下限最高的做法）。

        private GameObject _rifleGo;        // 枪实例（僵尸化后隐藏 —— 僵尸不持枪）
        private Renderer _gunRenderer;      // 枪体渲染器 —— 枪口火花/曳光弹发射点定位
        private Transform _rifleHand;       // 右手骨引用 —— 枪位钉回掌心用（2026-11 修"枪悬在双手下面"）

        // 挂载微调常量：实测枪位置/朝向有偏差时改这里（不必动逻辑）
        private static readonly Vector3 RiflePosOffset = Vector3.zero;          // 相对手骨的位置微调
        // 【2026-11 修"枪头朝下"→"枪倒立"】viewmodel 素材的枪体建模 forward 是 -Y（预制体层级里
        // 由挂载点旋转修正，玩家第一人称靠 ViewmodelAnchor 的层级转正）—— 我们钉到
        // 角色正前时少这一层，实测枪口垂直朝地。绕角色右轴上仰 90° 把枪口 -Y(下)→+Z(前)；
        // 但该素材的"枪顶"实际在 -Z（上一轮按 +Z 假设，修正后弹匣/枪托翻到上方 = "倒立"），
        // 再绕枪口轴（+Z）滚转 180° 翻正：枪口保持朝前、枪顶 +Y、枪托朝下。
        // 乘法顺序 = 先 Rx(-90) 上仰、后 Rz(180) 滚转（Unity q1*q2 语义：q2 先生效）
        private static readonly Quaternion RifleRotOffset =
            Quaternion.Euler(0f, 0f, 180f) * Quaternion.Euler(-90f, 0f, 0f);

        // 【2026-11 修"枪悬浮在双手下面"】位置补偿 —— 180° 滚转是绕 pivot 翻的，
        // 枪身整体挂到了手骨下方（悬浮感根因）。每帧用枪体网格 AABB 中心反算平移，
        // 把"视觉枪身中心"钉到掌心高度（身体空间微调：上=枪身略抬过掌线，
        // 前=向枪口侧偏，补偿握把实际在枪身中心偏后）。观感有偏差只改这两个数
        private const float RifleHoldLift = 0.03f;
        private const float RifleHoldFwd = 0.10f;

        private void AttachRifle()
        {
            if (_body == null || _rifleGo != null) return;

            var hand = FindDeep(_body.transform, "M-bone R Hand");
            _rifleHand = hand;   // 白模兜底也保留引用（_gunRenderer 为 null 时自动跳过钉位）
            var prefab = Resources.Load<GameObject>("Dawn/Weapons/AK47/Prefab/AK47");

            if (prefab != null && hand != null)
            {
                var rifle = Instantiate(prefab, hand);
                rifle.name = "Rifle";
                // FitBody 把 _body 缩放到 1.8m（s ≠ 1 时手骨也带该缩放）——
                // 枪按 1/s 反向补偿，保持素材真实尺寸，否则模型缩放会把枪捏大/捏小
                float s = Mathf.Max(_body.transform.localScale.x, 0.001f);
                rifle.transform.localPosition = RiflePosOffset / s;
                rifle.transform.localScale = Vector3.one / s;

                foreach (var r in rifle.GetComponentsInChildren<Renderer>(true))
                {
                    bool isGun = r.name.StartsWith("PV-");   // 只留枪体，关第一人称手臂/手
                    r.enabled = isGun;
                    if (isGun && _gunRenderer == null) _gunRenderer = r;
                }
                var anim = rifle.GetComponentInChildren<Animator>(true);
                if (anim != null) anim.enabled = false;      // 不驱动动画 —— 保持绑定持枪形
                foreach (var c in rifle.GetComponentsInChildren<Collider>(true)) Destroy(c);

                // 层跟随身体 —— viewmodel 素材若在 ViewModel 层会被世界相机剔除（第三人称看不见）
                foreach (var tr in rifle.GetComponentsInChildren<Transform>(true))
                    tr.gameObject.layer = _body.layer;

                _rifleGo = rifle;
                if (_gunRenderer == null)
                    Debug.LogWarning("[Merc] AK47 prefab 未找到 PV-* 枪体节点 —— 枪可能不显示（检查素材命名）");
                return;
            }

            // 兜底白模步枪（素材/骨骼缺失时至少手里有东西）
            _rifleGo = BuildWhiteboxRifle(hand ?? _body.transform);
        }

        /// <summary>白模步枪 —— 枪身+枪管+握把三个方块，0.7m 长步枪轮廓。
        /// 几何按"枪口 +Z、枪顶 +Y"的标准朝向制作，而 AlignRifleToBody 会把
        /// RifleRotOffset（为素材 -Y 枪口定制）钉在实例根上 —— 加一层反向旋转
        /// 轴校正节点抵消，白模才不会被"修正"到朝天/朝地</summary>
        private GameObject BuildWhiteboxRifle(Transform parent)
        {
            var go = new GameObject("Rifle_Whitebox");
            go.transform.SetParent(parent, false);
            float s = Mathf.Max(_body.transform.localScale.x, 0.001f);
            go.transform.localPosition = RiflePosOffset / s;
            go.transform.localScale = Vector3.one / s;   // 反向补偿身体缩放 —— 白模保持真实尺寸

            var axisFix = new GameObject("AxisFix");
            axisFix.transform.SetParent(go.transform, false);
            axisFix.transform.localRotation = Quaternion.Inverse(RifleRotOffset);
            parent = axisFix.transform;

            bool urpActive = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            var mat = new Material(Shader.Find(urpActive ? "Universal Render Pipeline/Lit" : "Standard"))
            { color = new Color(0.22f, 0.22f, 0.25f) };

            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "GunBody"; body.transform.SetParent(parent, false);
            body.transform.localScale = new Vector3(0.06f, 0.09f, 0.45f);
            body.transform.localPosition = new Vector3(0f, 0f, 0.12f);

            var barrel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            barrel.name = "Barrel"; barrel.transform.SetParent(parent, false);
            barrel.transform.localScale = new Vector3(0.035f, 0.035f, 0.3f);
            barrel.transform.localPosition = new Vector3(0f, 0.02f, 0.45f);

            var mag = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mag.name = "Mag"; mag.transform.SetParent(parent, false);
            mag.transform.localScale = new Vector3(0.05f, 0.14f, 0.08f);
            mag.transform.localPosition = new Vector3(0f, -0.1f, 0.08f);
            mag.transform.localRotation = Quaternion.Euler(12f, 0f, 0f);

            foreach (var col in go.GetComponentsInChildren<Collider>(true)) Destroy(col);
            foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(true)) mr.material = mat;
            foreach (var tr in go.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = _body.layer;
            return go;
        }

        /// <summary>每帧（Animator 写骨骼之后）把枪钉到"角色正前 + 掌心托举位" ——
        /// 朝向钉死保底不歪；位置不再纯靠父子（180° 滚转把枪身翻到 pivot 下方 = 悬浮），
        /// 改为按枪体 AABB 中心反算平移，让双手"托住"枪身</summary>
        private void AlignRifleToBody()
        {
            if (_rifleGo == null || !_rifleGo.activeInHierarchy) return;
            _rifleGo.transform.rotation = transform.rotation * RifleRotOffset;

            if (_rifleHand == null || _gunRenderer == null) return;   // 白模兜底：保持父子挂手即可
            Vector3 want = _rifleHand.position
                         + transform.up * RifleHoldLift
                         + transform.forward * RifleHoldFwd;
            _rifleGo.transform.position += want - _gunRenderer.bounds.center;
        }

        /// <summary>按名深度查找子节点（Generic 骨骼无 Humanoid 映射，只能按名找）</summary>
        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform c in root)
            {
                var r = FindDeep(c, name);
                if (r != null) return r;
            }
            return null;
        }

        /// <summary>
        /// 记录轴向转换节点的初始姿态。Arch 是 3ds Max Z-up 导出，Z-up→Y-up 转换
        /// 烘在模型本体旋转（+90°）和 "Scene Root"/"M-bone" 两个结构节点的绑定旋转里；
        /// 而 Person.controller 的动画 clip 会把这两个节点的旋转曲线重写为 Z-up 空间值，
        /// 转换一被覆盖，模型整体躺倒 —— 即"没动画时正立、一播动画就躺"。
        /// </summary>
        private void CaptureAxisPins()
        {
            var pins = new List<Transform> { _body.transform };
            foreach (Transform c in _body.transform)
                if (c.name == "Scene Root" || c.name == "M-bone") pins.Add(c);
            _pinNodes = pins.ToArray();
            _pinRots = new Quaternion[_pinNodes.Length];
            _pinPos = new Vector3[_pinNodes.Length];
            _pinPosEnabled = new bool[_pinNodes.Length];
            for (int i = 0; i < _pinNodes.Length; i++)
            {
                _pinRots[i] = _pinNodes[i].localRotation;
                _pinPos[i] = _pinNodes[i].localPosition;
                _pinPosEnabled[i] = _pinNodes[i] != _body.transform;
            }
        }

        /// <summary>
        /// 每帧 LateUpdate（Animator 写入之后、渲染之前）把结构节点钉回初始姿态 ——
        /// 只放行真正做动作的骨骼（M-bone Pelvis 及以下），走路/待机动画照常播放。
        /// </summary>
        private void RestoreAxisPins()
        {
            if (_anim == null || _pinNodes == null) return;
            for (int i = 0; i < _pinNodes.Length; i++)
            {
                if (_pinNodes[i] == null) continue;
                _pinNodes[i].localRotation = _pinRots[i];
                if (_pinPosEnabled[i]) _pinNodes[i].localPosition = _pinPos[i];
            }
        }

        /// <summary>
        /// 把 Arch 模型归一化到 1.8m 并脚底贴地 —— 全部换算在佣兵 root 的本地空间做
        /// （世界 bounds 转本地，与 root 当前移动/旋转无关），并做合理性钳制：
        /// bounds 异常（占位/超大）时返回 false 交给 LateUpdate 下一轮重试（见修"漂浮走路"回归），
        /// 绝不再产生米级甩飞偏移。成功贴地返回 true。
        /// </summary>
        private bool FitBody()
        {
            if (_body == null) return true;
            var rs = _body.GetComponentsInChildren<Renderer>(false);
            if (rs.Length == 0) return false;

            Matrix4x4 w2l = transform.worldToLocalMatrix;
            var lb = new Bounds();
            bool init = false;
            foreach (var r in rs)
            {
                Bounds wb = r.bounds;
                if (wb.size.sqrMagnitude < 0.0001f) continue;   // 占位空 bounds 直接跳过
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = new Vector3(
                        (i & 1) == 0 ? wb.min.x : wb.max.x,
                        (i & 2) == 0 ? wb.min.y : wb.max.y,
                        (i & 4) == 0 ? wb.min.z : wb.max.z);
                    Vector3 local = w2l.MultiplyPoint3x4(corner);
                    if (!init) { lb = new Bounds(local, Vector3.zero); init = true; }
                    else lb.Encapsulate(local);
                }
            }
            if (!init) return false;   // 所有 Renderer.bounds 占位空 —— 等下一帧重试

            float s = 1.8f / lb.size.y;
            if (s < 0.1f || s > 10f) return false;   // bounds 离谱 —— 等下一帧重试
            _body.transform.localScale = Vector3.one * s;

            Vector3 off = new Vector3(-lb.center.x * s, -lb.min.y * s, -lb.center.z * s);
            off = Vector3.ClampMagnitude(off, 2f);
            _body.transform.localPosition = off;
            return true;
        }

        private void OnEnable()
        {
            // 听觉订阅 —— 10Hz 感知 tick 之外事件随时到达，只记位置不打断行为
            _onGunshot = e => OnHeardSound(e.position, e.radius);
            _onRoar = e => OnHeardSound(e.position, e.radius);
            _unsubGunshot = EventBus.Subscribe(_onGunshot);
            _unsubRoar = EventBus.Subscribe(_onRoar);

            _lastAnimPos = transform.position;   // 位移测速基线 —— 防首帧从原点算出假高速
        }

        private void OnDisable()
        {
            ResetRegenGrenade();
            _unsubGunshot?.Invoke();
            _unsubRoar?.Invoke();
            _unsubGunshot = _unsubRoar = null;
        }

        /// <summary>
        /// 注入对战控制器 + 难度档案 —— MatchController 创建 AI 时调用。
        /// 小队角色由 MatchController 通过 SquadCoordinator.AssignRole 分配。
        /// </summary>
        public void Setup(BiochemicalMatchBase match, BotProfile profile)
        {
            ResetRegenGrenade();
            _match = match;
            if (profile != null) _profile = profile;
            _perceptTimer = Random.Range(0f, 0.1f);   // 感知 tick 错帧，16 人分摊同帧物理查询
            _wanderTimer = Random.Range(0f, 3f);      // 巡逻计时器（禁止字段初始化器用 Random.Range —— Unity 会抛 ctor 异常）
            InitBioZ();
        }

        /// <summary>【生化Z】成长组件挂载 + 宿主钩子接线（Setup 尾部调用）</summary>
        private void InitBioZ()
        {
            _prog = gameObject.AddComponent<BioZProgression>();
            // 【2026-12-03 终结者模式】无技能成长模式下关闭技能获取（组件保留，聚合器中性）
            if (_match != null) _prog.SkillsEnabled = _match.SupportsSkillProgression;
            _prog.Faction = SkillFaction.Human;
            _prog.IsPlayerControlled = false;
            _prog.HostTransform = transform;
            _prog.LevelCap = _match != null ? _match.CurrentLevelCap : BioZConfig.LevelCapBase;
            if (_match != null) _prog.AiXpRateMul = _match.Dda != null ? _match.Dda.AiXpRateMul : 1f;
            _prog.HealHook = v => _hp = Mathf.Min(MaxHpLive, _hp + v);
            _prog.GetMaxHpHook = () => MaxHpLive;
            _prog.OnMaxHpGrew = () => { };   // Bot 上限不缩放（生命补液对 Bot 表现为等量回血）
            _prog.InCombatHook = () => _target != null || _hateTarget != null;
            // 备弹补充不再一次性扩仓 —— Update 里按当前等级动态重算上限（满 100% 无限备弹）
        }

        /// <summary>当前生命上限（英雄/猎手强化后放大；人类基础血量按模式 100/1000）</summary>
        private float MaxHpLive
        {
            get
            {
                if (_isHero) return BioZConfig.HeroMercHp;
                if (_isGhostHunter) return BioZConfig.GhostHunterHp;
                // 【2026-12-03 人类血量模式化】生化Z=100（原值）/ 终结者=1000
                float baseHp = (_match != null) ? _match.HumanBaseHp : 100f;
                return baseHp;
            }
        }

        /// <summary>
        /// 【生化Z 英雄决战】被随机选为 AI 英雄 —— 血量放大 + 伤害倍率 + 金色染色。
        /// MatchController.EnterHeroPhase 调用（玩家已阵亡/感染时 AI 顶位）
        /// </summary>
        public void BecomeHero()
        {
            if (_isHero || _isDead) return;
            _isHero = true;
            _heroDamageMul = BioZConfig.HeroMercDamageMul;
            _hp = BioZConfig.HeroMercHp;
            _reserveAmmo = _reserveCap;
            if (_body != null)
                foreach (var r in _body.GetComponentsInChildren<Renderer>())
                    r.material.color = new Color(1f, 0.85f, 0.25f);   // 金色 = 英雄识别色
            Debug.Log($"[BioZ] {BotId} 成为英雄！");
        }

        /// <summary>
        /// 【2026-12-03 终结者模式】BOT 变幽灵猎手 —— 8000血/金红染色/强制近战（Damage 走猎手口径）。
        /// 由 Match.UpdateGhostHunterBots 在条件满足时调用；一次定终身。
        /// </summary>
        public void BecomeGhostHunter()
        {
            if (_isGhostHunter || _isDead) return;
            _isGhostHunter = true;
            _hp = BioZConfig.GhostHunterHp;
            // BOT 攻击伤害换成猎手近战口径（轻重按攻击计数轮换与僵尸同款节奏）
            _hunterAttackCounter++;
            if (_body != null)
                foreach (var r in _body.GetComponentsInChildren<Renderer>())
                    r.material.color = new Color(0.85f, 0.55f, 0.2f);   // 金橙 = 猎手识别色
            Debug.Log($"[BioMatch] 🗡️ {BotId} 变身为幽灵猎手！");
        }

        public bool IsGhostHunter => _isGhostHunter;
        private bool _isGhostHunter;
        private int _hunterAttackCounter;

        /// <summary>BOT 猎手当前攻击伤害 —— 轻击/重击按计数轮换（每3击第3击重击）</summary>
        public float HunterMeleeDamage
        {
            get
            {
                _hunterAttackCounter++;
                return (_hunterAttackCounter % BioZConfig.TermZombieHeavyEveryN == 0)
                    ? BioZConfig.HunterMeleeHeavy : BioZConfig.HunterMeleeLight;
            }
        }

        /// <summary>【生化Z】佣兵拾取人类补给箱 —— 伤害×2 限时 + 备弹补满（FindAmmo 闭环）</summary>
        public void ApplyCrateBoost(float duration)
        {
            _crateBoostUntil = Time.time + duration;
            _magAmmo = MagSize;
            _reserveAmmo = _reserveCap;
            _reloadTimer = 0f;
        }

        /// <summary>备弹比例（FindAmmo 行为判定 —— 按扩仓后的上限算）</summary>
        public float ReserveRatio => (_prog != null && _prog.HasInfiniteReserve)
            ? 1f
            : (float)_reserveAmmo / Mathf.Max(1, _reserveCap);

        // ---- 粘液兽颅减速/禁锢（佣兵侧）----
        private float _slimeSlowUntil;
        private float _slimeRootUntil;

        /// <summary>【粘液兽颅】进入粘液区 —— 移速减半（持续刷新）</summary>
        public void ApplySlimeSlow() { if (!_isDead) _slimeSlowUntil = Time.time + 0.8f; }
        /// <summary>【粘液兽颅】久留禁锢 —— 水平位移归零</summary>
        public void ApplySlimeRoot(float seconds) { if (!_isDead) _slimeRootUntil = Time.time + seconds; }

        /// <summary>
        /// 【生化Z 屠夫鬼手】被拉拽 —— 朝 src 方向拉近 dist 米（NavMesh 合法化后 Warp）。
        /// 【2026-12-05 修穿墙】旧版 CheckCapsule 从自身胶囊内部起步会命中自己而永远失败，
        /// 且不校验落点是否在网面上。现在：
        ///   ① 整段路径做世界几何校验（含 MinimapHidden 边界墙，过滤角色实体）
        ///   ② 落点必须能吸附到 NavMesh，否则放弃
        /// </summary>
        private float _ghostPullBusyUntil;
        private float _blackHolePullReadyAt;

        public bool PullTowards(Vector3 src, float dist, bool blackHole = false)
        {
            if (_isDead || (blackHole && (Time.time < _ghostPullBusyUntil || Time.time < _blackHolePullReadyAt))) return false;
            Vector3 dir = src - transform.position; dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) return false;
            Vector3 target = transform.position + dir.normalized * Mathf.Min(dist, dir.magnitude);

            if (BotPerception.WorldCapsuleBlocked(transform.position + Vector3.up * 1.0f,
                    target + Vector3.up * 1.0f, 0.35f)) return false;

            if (!UnityEngine.AI.NavMesh.SamplePosition(target, out var navHit, blackHole ? 0.25f : 1.5f,
                    UnityEngine.AI.NavMesh.AllAreas)) return false;
            target = navHit.position;
            if (blackHole && (_agent == null || !_agent.enabled || !_agent.isOnNavMesh
                || UnityEngine.AI.NavMesh.Raycast(transform.position, target, out _, _agent.areaMask)
                || BotPerception.WorldCapsuleBlocked(transform.position + Vector3.up, target + Vector3.up, 0.35f))) return false;

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                if (!_agent.Warp(target)) return false;
            }
            else transform.position = target;
            if (blackHole) _blackHolePullReadyAt = Time.time + 0.25f;
            else _ghostPullBusyUntil = Time.time + 0.2f;
            return true;
        }

        /// <summary>
        /// 【2026-12-02 抗拒炸弹】把佣兵从 from 点向外推开 dist 米（NavMesh 采样合法化）。
        /// 与 PullTowards 反向：用于闪光弹变体"抗拒炸弹"炸开时推开人类。
        /// </summary>
        public void PushAway(Vector3 from, float dist)
        {
            if (_isDead) return;
            Vector3 dir = transform.position - from;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f)
            {
                dir = new Vector3(UnityEngine.Random.Range(-1f, 1f), 0f, UnityEngine.Random.Range(-1f, 1f));
            }
            Vector3 target = transform.position + dir.normalized * dist;

            // 【2026-12-05】推开同样禁止穿墙：整段路径先过世界几何校验
            if (BotPerception.WorldCapsuleBlocked(transform.position + Vector3.up,
                    target + Vector3.up, 0.35f)) return;

            if (UnityEngine.AI.NavMesh.SamplePosition(target, out var navHit, 4f, UnityEngine.AI.NavMesh.AllAreas))
            {
                target = navHit.position;
            }
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh) _agent.Warp(target);
            else transform.position = target;
        }

        private void Update()
        {
            if (_isDead || _match == null) return;

            // 【2026-11 暂停门禁】与玩家同款 —— timeScale=0 时 fireCooldown 不再递减，
            // 恰好 ≤0 的 BOT 会在暂停中每帧开火（伤害照结算），必须整帧拦住
            if (GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Paused) return;

            TickRegenGrenade();
            _fireCooldown -= Time.deltaTime;
            _strafeFlipTimer -= Time.deltaTime;
            // 【人性化】走位翻转间隔随机化 —— 旧版固定 2s 一翻，节奏太均匀像脚本
            if (_strafeFlipTimer <= 0f) { _strafeFlipTimer = Random.Range(1.2f, 2.8f); _strafeDir = -_strafeDir; }

            // 【生化Z】换弹推进（高速填装技能加速；满 100% 直接瞬间完成）
            if (_prog != null)
            {
                int cap = Mathf.CeilToInt(ReserveMax * (1f + _prog.GetReserveAmmoMul()));
                if (cap != _reserveCap)
                {
                    if (cap > _reserveCap) _reserveAmmo += cap - _reserveCap;
                    _reserveCap = cap;
                    if (_reserveAmmo > _reserveCap) _reserveAmmo = _reserveCap;
                }
            }
            if (_reloadTimer > 0f)
            {
                bool instantReload = _prog != null && _prog.HasInstantReload;
                _reloadTimer -= instantReload
                    ? 999f
                    : Time.deltaTime * (_prog != null ? _prog.GetReloadSpeedMul() : 1f);
                if (_reloadTimer <= 0f)
                {
                    int need = MagSize - _magAmmo;
                    bool infiniteReserve = _prog != null && _prog.HasInfiniteReserve;
                    int take = infiniteReserve ? need : Mathf.Min(need, _reserveAmmo);
                    _magAmmo += take;
                    if (!infiniteReserve) _reserveAmmo -= take;
                    _reserveAmmo = Mathf.Min(_reserveAmmo, _reserveCap);
                }
            }
            _lodCheckTimer -= Time.deltaTime;
            if (_lodCheckTimer <= 0f)
            {
                _lodCheckTimer = 0.5f;
                UpdateLod();
            }

            UpdateBodyAnimation();   // 【2026-11】Idle/Walk 状态切换 + 步频匹配
            UpdateHop();             // 落地前由跳跃独占移动，不让追击或分离逻辑覆盖轨迹。
            if (_hopTime > 0f) return;
            UpdateFootsteps();       // 【2026-12-06】脚步（与玩家共用真实脚步素材）
            CheckStuck();            // 卡死检测 → 跳跃/翻越障碍
            if (_hopTime > 0f) return;

            // 【2026-11 修堆叠穿模】位置级分离 —— 10Hz + 随机错帧（16 人同帧做物理查询会抖）
            _sepTimer -= Time.deltaTime;
            if (_sepTimer <= 0f)
            {
                _sepTimer = 0.1f + Random.Range(0f, 0.05f);
                SeparateNow();
            }

            // 【听觉转身】转身窗口内原地回头 —— "听到身后有动静先回头确认方向"，
            // 而不是扭头就跑；窗口内不接其他决策（方向不明时任何移动都是瞎跑）
            if (Time.time < _soundTurnUntil)
            {
                Vector3 to = _soundTurnPos - transform.position; to.y = 0f;
                if (to.sqrMagnitude > 0.04f)
                {
                    Quaternion look = Quaternion.LookRotation(to.normalized);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, look, 240f * Time.deltaTime);
                }
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh) _agent.isStopped = true;
                return;
            }

            // ---- 感知 tick（10Hz）：效用分重选目标 + 记忆刷新 ----
            _perceptTimer -= Time.deltaTime;
            if (_perceptTimer <= 0f)
            {
                _perceptTimer = 0.1f;
                UpdatePerception();
            }

            // 【生化Z FindAmmo】备弹 <30% 且无贴脸威胁 → 寻补给箱（PRD v1.1 §5.1）
            if (TryHandleSupplyRun()) return;

            // ---- 决策 + 行动 ----
            if (_target == null)
                HandleNoTarget();
            else
                HandleCombat();

            // 【2026-12-04 修"碰撞推人"】每帧贴体让位 —— 本帧移动结束后检查与玩家胶囊
            // 是否重叠，重叠则挪佣兵自己（玩家 CC 的 depenetration 不再被触发推人）。
            // 必须在移动之后执行，保证玩家下一帧 MoveSplit 前已让位
            BotPerception.ClampToPlayer(_agent, transform, 0.45f);
        }

        private void TickRegenGrenade()
        {
            if (!(_match is BiochemicalZMatch) || !_match.DamageAllowed || !_match.MercDamageAllowed
                || _prog == null || !_prog.SkillsEnabled || _prog.Faction != SkillFaction.Human)
            {
                ResetRegenGrenade();
                return;
            }

            if (_regenGrenadeRound != _match.currentRound)
            {
                ResetRegenGrenade();
                _regenGrenadeRound = _match.currentRound;
            }

            float interval = _prog.GetRegenGrenadeInterval();
            if (interval <= 0f)
            {
                ResetRegenGrenade();
                return;
            }

            _regenGrenadeProgress += Time.deltaTime / interval;
            int earned = Mathf.FloorToInt(_regenGrenadeProgress);
            _regenGrenadeAmmo += earned;
            _regenGrenadeProgress -= earned;

            if (_fragProjectile != null) TickFragProjectile();
        }

        private void ResetRegenGrenade()
        {
            _regenGrenadeRound = -1;
            _regenGrenadeProgress = 0f;
            _regenGrenadeAmmo = 0;
            ClearFragProjectile();
        }

        private void ClearFragProjectile()
        {
            if (_fragProjectile == null) return;
            Destroy(_fragProjectile.gameObject);
            _fragProjectile = null;
        }

        private void TryThrowRegenGrenade(ZombieEnemy target, float distance)
        {
            if (_regenGrenadeAmmo <= 0 || _fragProjectile != null || !_match.DamageAllowed
                || distance < BioZConfig.FragRadius || distance > 20f
                || target.IsDead || target.IsPlayerProxy || target.IsSpawnInvulnerable) return;

            Vector3 start = transform.position + Vector3.up * 1.5f;
            if (BotPerception.WorldLineBlocked(start, target.transform.position + Vector3.up)) return;

            Vector3 landing = target.transform.position + Vector3.up * FragProjectileRadius;
            Vector3 offset = landing - start;
            float flatDistance = new Vector2(offset.x, offset.z).magnitude;
            _fragFlightTime = Mathf.Clamp(flatDistance / 14f, 0.35f, 1.5f);
            _fragStart = start;
            _fragVelocity = offset / _fragFlightTime + Vector3.up * (0.5f * FragGravity * _fragFlightTime);
            _fragAge = 0f;

            var projectile = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            projectile.name = "BOT_Frag_Projectile";
            var collider = projectile.GetComponent<Collider>();
            collider.enabled = false;
            _fragProjectile = projectile.transform;
            _fragProjectile.position = start;
            _fragProjectile.localScale = Vector3.one * (2f * FragProjectileRadius);
            _regenGrenadeAmmo--;
        }

        private void TickFragProjectile()
        {
            float prevAge = _fragAge;
            _fragAge += Time.deltaTime;
            if (prevAge < _fragFlightTime)
            {
                float t = Mathf.Min(_fragAge, _fragFlightTime);
                Vector3 next = _fragStart + _fragVelocity * t - Vector3.up * (0.5f * FragGravity * t * t);
                Vector3 from = _fragProjectile.position;
                Vector3 step = next - from;
                float distance = step.magnitude;
                if (distance > 0.001f)
                {
                    Vector3 direction = step / distance;
                    int n = Physics.SphereCastNonAlloc(from, FragProjectileRadius, direction, _shotBuf,
                        distance, ~LayerMask.GetMask("MinimapHidden", "ViewModel"), QueryTriggerInteraction.Ignore);
                    float nearest = float.MaxValue;
                    for (int i = 0; i < n; i++)
                    {
                        var hit = _shotBuf[i];
                        if (hit.collider == null || BotPerception.IsCharacterCollider(hit.collider)) continue;
                        nearest = Mathf.Min(nearest, hit.distance);
                    }
                    if (nearest < float.MaxValue)
                    {
                        next = from + direction * Mathf.Max(0f, nearest - 0.01f);
                        _fragFlightTime = t;   // 碰到世界几何后停在碰撞处，等待引信
                    }
                }
                _fragProjectile.position = next;
            }

            if (_fragAge < FragFuseSeconds) return;
            Vector3 center = _fragProjectile.position;
            ClearFragProjectile();
            ExplodeRegenGrenade(center);
        }

        private void ExplodeRegenGrenade(Vector3 center)
        {
            // 玩家 Frag 入口是私有且绑定玩家归属；这里复用同一套配置、反馈与僵尸受伤入口。
            FpsSfx.PlayThrowableExplosion(center, ThrowableKind.Frag);
            ZombieFx.Explosion(center, 1.2f);
            ZombieFx.Blood(center, Vector3.up, 6, 1f);
            float pierce = _prog.GetArmorPierce();
            _fragVictims.Clear();
            foreach (var hit in Physics.OverlapSphere(center, BioZConfig.FragRadius))
            {
                if (!_match.DamageAllowed) break;
                var zombie = hit.GetComponentInParent<ZombieEnemy>();
                if (zombie == null || zombie.IsDead || zombie.IsPlayerProxy || zombie.IsSpawnInvulnerable
                    || !_fragVictims.Add(zombie)) continue;

                float distance = Vector3.Distance(center, zombie.transform.position);
                float damage = BioZConfig.FragDamage * Mathf.Lerp(1f, BioZConfig.FragEdgeDamageMul,
                    Mathf.Clamp01(distance / BioZConfig.FragRadius));
                zombie.TakeDamage(damage, hit.ClosestPoint(center), false, pierce, WeaponKind.Throwable,
                    BotId, fromLocalPlayer: false);
                if (zombie.IsDead) { Kills++; _match.OnBotKill(this); }
                _prog.AddDamageXp(damage);
                _prog.AddEnergyDealt(damage);
            }
            _fragVictims.Clear();
        }

        /// <summary>
        /// 【生化Z】寻箱补给行为 —— 备弹低于 30% 且 10m 内没有僵尸贴脸时，
        /// 优先奔向最近的人类补给箱（拾取判定在 MatchController.CheckCratePickup，
        /// 拾到 = 伤害×2 + 备弹补满）。无目标/无威胁才让位给找箱子。
        /// </summary>
        private bool TryHandleSupplyRun()
        {
            if (_magAmmo + _reserveAmmo > MagSize * 0.3f && ReserveRatio > 0.3f) return false;
            if (_reloadTimer > 0f && _magAmmo > 0) return false;   // 还有子弹边打边换，不跑

            // 贴脸威胁 —— 先自卫（正常战斗逻辑接管）
            var near = _match.GetNearestAliveZombie(transform.position);
            if (near != null && Vector3.Distance(transform.position, near.transform.position) < 10f) return false;

            Vector3? crate = _match.FindNearestSupplyCrate(transform.position, 60f);
            if (crate == null) return false;

            MoveTo(crate.Value, SprintSpeed);
            // 顺路自卫：视野里有僵尸照打（不打空拳送箱子）
            if (_target != null && _targetVisible && _magAmmo > 0 && _fireCooldown <= 0f)
                FireAt(_target);
            return true;
        }

        /// <summary>【生化Z 性能】>40m 关闭蒙皮动画更新（v1.1 §6 远处 AI 降精度）</summary>
        private void UpdateLod()
        {
            if (_anim == null) return;
            var cam = UnityEngine.Camera.main;
            if (cam == null) return;
            float d = Vector3.Distance(cam.transform.position, transform.position);
            var want = d > 40f ? AnimatorCullingMode.CullUpdateTransforms : AnimatorCullingMode.AlwaysAnimate;
            if (_anim.cullingMode != want) _anim.cullingMode = want;
        }

        // ---- 听觉转身 / 掩体利用 / 残局谨慎（第二档改造 2026-11）----
        private Vector3 _soundTurnPos;          // 听觉转身面向的声源点
        private float _soundTurnUntil = -999f;  // 转身窗口截止时刻
        private Vector3 _coverPos;              // 掩体驻守点
        private float _coverHoldUntil = -999f;  // 掩体驻守截止时刻
        private float _retreatCheckTimer;       // 低血掩体骰节流（1s）
        private Vector3 _retreatCover;          // 低血后撤掩体点
        private bool _lmsCached;                // 残局判定缓存（1s 重查一次）
        private float _lmsCheckTimer;

        /// <summary>
        /// 听到声音（枪声/嘶吼）—— 记录排查点；无目标且声源在身后（>90°）时
        /// 先起 0.6s 转身窗口（真人"背后有动静先回头"的反应，而非扭头就跑）
        /// </summary>
        private void OnHeardSound(Vector3 pos, float radius)
        {
            if (Vector3.Distance(transform.position, pos) > radius) return;
            _soundPos = pos;
            _soundTime = Time.time;

            Vector3 to = pos - transform.position; to.y = 0f;
            if (_target == null && to.sqrMagnitude > 1f
                && Vector3.Angle(transform.forward, to) > 90f)
            {
                _soundTurnPos = pos;
                _soundTurnUntil = Time.time + 0.6f;
            }
        }

        /// <summary>残局谨慎 —— 仅剩自己一个人类（无 AI 队友存活且玩家已死/已感染）</summary>
        private bool IsLastManStanding()
        {
            if (Time.time < _lmsCheckTimer) return _lmsCached;
            _lmsCheckTimer = Time.time + 1f;

            var mercs = _match.Mercs;
            for (int i = 0; i < mercs.Count; i++)
            {
                var m = mercs[i];
                if (m != null && !m.IsDead && m != this) { _lmsCached = false; return false; }
            }
            var p = FpsPlayerController.Instance;
            _lmsCached = p == null || p.IsDead || p.IsZombieForm;
            return _lmsCached;
        }

        // ================================================================
        // 感知层 —— 效用分目标选择（仇恨 > 集火 > 可见 > 距离）
        // ================================================================

        private void UpdatePerception()
        {
            var zombies = _match.Zombies;
            ZombieEnemy best = null;
            float bestScore = -1f;
            bool bestVisible = false;

            for (int i = 0; i < zombies.Count; i++)
            {
                var z = zombies[i];
                if (z == null || z.IsDead) continue;
                float dist = Vector3.Distance(transform.position, z.transform.position);
                if (dist > ChaseRange) continue;

                // 【2026-12-13 用户需求】威胁优先级：先打"距离更近的僵尸"，而不是死盯玩家方向。
                // 距离项权重 20→50（最近目标决定性更大），可见性加成 40→25（避免"看得远就追远"）。
                float score = 50f * (1f - dist / ChaseRange);
                bool vis = BotPerception.CanSee(transform, z.transform.position + Vector3.up * 1f);
                if (vis) score += 25f;
                if (z == _hateTarget) score += 100f;                    // 报复：最高权重
                if (_match.Squad != null && z == _match.Squad.FocusTarget) score += 50f;   // 集火指令

                if (score > bestScore) { bestScore = score; best = z; bestVisible = vis; }
            }

            if (best != _target)
            {
                _target = best;
                _acquiredTime = Time.time;   // 新目标 → 反应延迟重新起表
                _targetVisible = false;
            }

            if (_target == null) return;

            if (bestVisible)
            {
                _targetVisible = true;
                _lastSeenPos = _target.transform.position;
                _lastSeenTime = Time.time;
            }
            else
            {
                _targetVisible = false;
                // 记忆超时 —— 丢失视野太久放弃（aggression 越高越记仇）
                float memory = BotPerception.LostSightMemory * (2f - _profile.aggression);
                if (Time.time - _lastSeenTime > memory)
                {
                    if (_target == _hateTarget) _hateTarget = null;
                    _target = null;
                }
            }
            if (_hateTarget != null && _hateTarget.IsDead) _hateTarget = null;
        }

        // ================================================================
        // 决策层 —— 无目标时：听声调查 / 残局集结 / 守卫回拉 / 待机扫视
        // ================================================================

        private void HandleNoTarget()
        {
            var squad = _match.Squad;
            var player = FpsPlayerController.Instance;
            var role = squad != null ? squad.GetRole(this) : SquadCoordinator.Role.Assault;
            // 【残局谨慎】孤狼模式 —— 队友全灭且玩家不在人类阵营：脚步放慢、
            // 活动半径缩小、循声响应窗口拉长（胆子小了，贴着掩体小步挪）
            bool cautious = IsLastManStanding();

            // 守卫：离玩家太远先归位（守点是他的活，不是循声）
            // 【2026-12-13】但附近有僵尸时不再往玩家那边跑 —— 先处理眼前的威胁。
            if (role == SquadCoordinator.Role.Guardian && player != null && !player.IsDead
                && Vector3.Distance(transform.position, player.transform.position) > 14f
                && !AnyZombieNear(20f))
            {
                MoveTo(player.transform.position + Random.insideUnitSphere * 2f);
                return;
            }

            // 残局集结 —— 抱团守点，不给母体逐个击破的机会
            if (squad != null && squad.RegroupActive)
            {
                MoveTo(squad.RegroupPoint + Random.insideUnitSphere * 1.5f);
                return;
            }

            // 循声排查 —— 游猎角色永远响应，其他人 4s 内的新声音也去看一眼；
            // 孤狼响应窗口拉长到 10s（更胆小也更敏感），且只小步接近（6m 内不冒进）
            bool scout = role == SquadCoordinator.Role.Scout;
            float soundWindow = scout ? 8f : (cautious ? 10f : 4f);
            float soundDist = Vector3.Distance(transform.position, _soundPos);
            if (soundDist > (cautious ? 6f : 3f) && Time.time - _soundTime < soundWindow)
            {
                MoveTo(_soundPos, cautious ? WalkSpeed * 0.6f : WalkSpeed);
                return;
            }

            // 巡逻 —— 自由活动：倒计时/无战事时全图溜达，绝不原地罚站；
            // 孤狼活动半径缩到 8m（不远走），速度放慢
            _wanderTimer -= Time.deltaTime;
            bool arrived = Vector3.Distance(transform.position, _wanderDest) < 1.5f;
            if (_wanderTimer <= 0f || arrived || _wanderDest == default)
            {
                _wanderTimer = cautious ? Random.Range(4f, 7f) : Random.Range(3f, 6f);
                _wanderDest = PickWanderPoint(role, player, cautious ? 8f : 16f);
            }
            MoveTo(_wanderDest, cautious ? WalkSpeed * 0.6f : WalkSpeed * 0.85f);
        }

        private float _wanderTimer;
        private Vector3 _wanderDest;

        /// <summary>【2026-12-13】附近是否有存活僵尸 —— 有近处威胁时守卫优先交战，不回玩家身边</summary>
        private bool AnyZombieNear(float radius)
        {
            var zs = _match != null ? _match.Zombies : null;
            if (zs == null) return false;
            float r2 = radius * radius;
            for (int i = 0; i < zs.Count; i++)
            {
                var z = zs[i];
                if (z == null || z.IsDead) continue;
                Vector3 d = z.transform.position - transform.position;
                d.y = 0f;
                if (d.sqrMagnitude <= r2) return true;
            }
            return false;
        }

        // ================================================================
        // 【2026-11】走路动画 + 卡死翻越
        // ================================================================

        private Animator _anim;              // Arch 的 Person.controller（BuildBody 接入）
        private string _animState = "";      // 当前动画状态名（避免每帧 CrossFade）

        /// <summary>
        /// Idle/Walk 切换 + 步频匹配 —— 旧版模型静止滑步（飘）根因是无 controller。
        /// Walk 状态是按 "Walk" float 参数混合的 blend tree，移速占比驱动步幅
        /// </summary>
        private Vector3 _lastAnimPos;   // 上帧位置 —— 实际位移测速（降级直移/分离推挤的滑步修复）

        private void UpdateBodyAnimation()
        {
            if (_anim == null) return;
            // 【2026-12-06】跳跃窗口内保持 Jump 状态，不被 Idle/Walk 每帧覆盖
            if (_hopTime > 0f)
            {
                _anim.SetFloat("Walk", 0f);
                return;
            }
            Vector3 v = (_agent != null && _agent.enabled && _agent.isOnNavMesh) ? _agent.velocity : Vector3.zero;

            // 【2026-11 修"漂浮走路"】agent 离线时（烘焙未就绪的降级直移、出生自愈前的
            // 空窗、分离 Warp）velocity=0 —— 旧版只认 agent 速度，这些位移全程站地"滑行"
            // （moonwalk 观感=漂浮）。取 agent 速度与实际位移/帧的较大者，步频跟真实移动走
            Vector3 disp = transform.position - _lastAnimPos; disp.y = 0f;
            _lastAnimPos = transform.position;
            float realSpeed = Time.deltaTime > 0.001f ? disp.magnitude / Time.deltaTime : 0f;
            float speed = Mathf.Max(v.magnitude, realSpeed);
            bool moving = speed > 0.4f;

            _anim.SetFloat("Walk", moving ? Mathf.Clamp01(speed / SprintSpeed) : 0f);
            string want = moving ? "Walk" : "Idle";
            if (want != _animState)
            {
                _animState = want;
                _anim.CrossFadeInFixedTime(want, 0.18f, 0);
            }

            // 【2026-11 修漂浮】步频匹配 —— Walk clip 按 ~4.5m/s 设计，
            // 实际移速（潜行 0.45x / 追击 1.05x / 撤离冲刺）按比例缩放播放速度，
            // 消除"腿频与脚速对不上"的滑步感（与 ZombieEnemy 步频匹配同款思路）
            _anim.speed = moving ? Mathf.Clamp(speed / 4.5f, 0.85f, 1.6f) : 1f;
        }

        // ---- 【2026-12-06 用户需求】AI 佣兵脚步声（与玩家共用真实脚步素材） ----
        private float _footstepMeter;

        private void UpdateFootsteps()
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh) return;

            Vector3 v = _agent.velocity; v.y = 0f;
            float speed = v.magnitude;
            if (speed < 0.6f) { _footstepMeter = 0f; return; }

            _footstepMeter += speed * Time.deltaTime;
            float stride = speed > 5.5f ? 2.4f : 1.9f;   // 冲刺步幅更大
            if (_footstepMeter < stride) return;

            _footstepMeter = 0f;
            FpsSfx.PlayFootstepAt(transform.position, false,
                speed > 5.5f ? 1.15f : 1f);
        }

        // ---- 卡死检测：1.2s 位移 < 0.35m 且路径未走完 = 被障碍挡住 → 找翻越点 Warp ----
        private float _stuckTimer;
        private Vector3 _stuckPos;
        private float _ledgeProbeTimer;      // 【2026-12-06】行进中主动找矮台跳跃
        private float _nextLedgeHopTry;
        private float _hopTime;              // 跳跃视觉剩余时间

        private void CheckStuck()
        {
            // agent 不可用 / 快到了 = 不算卡（Warp 后直接接回寻路，不再做上下跳跃视觉）
            bool vaultable = _agent != null && _agent.enabled && _agent.isOnNavMesh
                             && _agent.remainingDistance > 1.5f
                             && _hopTime <= 0f;
            if (!vaultable)
            {
                _stuckTimer = 0f;
                _stuckPos = transform.position;
                return;
            }

            // 【2026-12-06 用户需求】行进中也主动探测矮台 —— 不能只等 1.2s 卡死：
            // NavMesh 可能直接穿过障碍（地图侧壁无碰撞），BOT 看起来像"平走过去"。
            // 这里用俯视探台面（不依赖竖直碰撞），命中就 Warp + 播放跳跃动作翻过去。
            _ledgeProbeTimer -= Time.deltaTime;
            if (_ledgeProbeTimer <= 0f)
            {
                _ledgeProbeTimer = 0.3f;
                if (TryLedgeHop())
                {
                    _stuckTimer = 0f;
                    _stuckPos = transform.position;
                    return;
                }
            }

            if (_stuckTimer <= 0f) _stuckPos = transform.position;
            _stuckTimer += Time.deltaTime;

            if (_stuckTimer >= 1.2f)
            {
                if (Vector3.Distance(transform.position, _stuckPos) < 0.35f
                    && BotPerception.FindVaultPoint(transform.position, _destination, out var vault))
                {
                    TryStartHop(vault);
                }
                _stuckTimer = 0f;
                _stuckPos = transform.position;
            }
        }

        /// <summary>行进中矮台跳跃 —— 朝当前目的地直线探台面，命中则跨过去并播跳跃</summary>
        private bool TryLedgeHop()
        {
            if (Time.time < _nextLedgeHopTry || _hopTime > 0f) return false;
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh) return false;

            Vector3 dir = _destination - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.25f) return false;

            if (!BotPerception.TryFindLedgeCrossing(transform.position, dir, 1.1f,
                    out var landing, out _)) return false;

            _nextLedgeHopTry = Time.time + 1.2f;
            return TryStartHop(landing);
        }

        private Vector3 _hopFrom, _hopTo;
        private bool _hopUpdatePosition;
        private const float HopArc = 1.1f;
        private const float HopDuration = 0.45f;

        private bool TryStartHop(Vector3 landing)
        {
            if (_hopTime > 0f || landing.y - transform.position.y > 1.1f) return false;
            var col = GetComponent<CapsuleCollider>();
            if (!BotPerception.JumpPathClear(transform.position, landing, HopArc,
                    col.bounds.extents.x, col.bounds.size.y)) return false;
            if (MapNavMeshBaker.UsesGoldSrcSpawnProbes)
            {
                // 跳过断开的网面会让 Bot 落地后无法返回当前巡逻区域。
                if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh ||
                    !UnityEngine.AI.NavMesh.SamplePosition(landing, out var hit, 0.25f, _agent.areaMask)) return false;
                var path = new UnityEngine.AI.NavMeshPath();
                if (!_agent.CalculatePath(hit.position, path) || path.status != UnityEngine.AI.NavMeshPathStatus.PathComplete) return false;
                landing = hit.position;
            }
            _hopFrom = transform.position;
            _hopTo = landing;
            _hopTime = HopDuration;
            _hopUpdatePosition = _agent.updatePosition;
            _agent.isStopped = true;
            _agent.updatePosition = false;
            if (_anim != null && _anim.HasState(0, Animator.StringToHash("Jump")))
                _anim.CrossFadeInFixedTime("Jump", 0.08f, 0);
            return true;
        }

        private void UpdateHop()
        {
            if (_hopTime <= 0f) return;
            _hopTime = Mathf.Max(0f, _hopTime - Time.deltaTime);
            transform.position = BotPerception.JumpPoint(_hopFrom, _hopTo, HopArc, 1f - _hopTime / HopDuration);
            if (_hopTime > 0f) return;
            // 落地才同步网面；同步失败则回到仍在网面上的起跳点。
            if (!_agent.Warp(_hopTo)) transform.position = _hopFrom;
            _agent.updatePosition = _hopUpdatePosition;
            if (_agent.isOnNavMesh) _agent.isStopped = false;
            _hasGroundPosition = false; // 落地这一帧重新记录地面基准，不把跳跃末段当作平走。
            _animState = "";
        }

        /// <summary>巡逻选点 —— NavMesh 采样保证可达；守卫只在玩家 8m 圈内转，其他人全图溜达；
        /// 残局孤狼 radius 传 8m（活动半径收窄 = 贴掩体小范围挪动）</summary>
        private Vector3 PickWanderPoint(SquadCoordinator.Role role, FpsPlayerController player, float maxRadius = 16f)
        {
            bool guardian = role == SquadCoordinator.Role.Guardian && player != null && !player.IsDead;
            Vector3 center = guardian ? player.transform.position : transform.position;
            float radius = guardian ? 8f : maxRadius;

            for (int attempt = 0; attempt < 6; attempt++)
            {
                Vector3 cand = center + Random.insideUnitSphere * radius;
                cand.y = transform.position.y;
                if (!MapNavMeshBaker.IsReady) return cand;   // 降级模式：不做可达性校验
                if (BotPerception.SampleNavPoint(cand, out var on)) return on;
            }
            return transform.position;   // 连续打空 —— 原地等下个周期
        }

        // ================================================================
        // 决策层 —— 有目标：Engage（可见进射程）/ Chase（追最后已知位置）
        // ================================================================

        // ---- 人性化节奏（第一档改造 2026-11）----
        private int _burstLeft;             // 本轮点射剩余发数（0=等下一轮起表）
        private float _burstPauseUntil = -999f;   // 点射间歇结束时刻（连射完停 0.3~0.6s）

        private void HandleCombat()
        {
            Vector3 tPos = _targetVisible ? _target.transform.position : _lastSeenPos;
            float dist = Vector3.Distance(transform.position, tPos);
            bool lowHp = _hp < MaxHpLive * BackstepHpRatio;

            if (_targetVisible && dist <= AttackRange)
            {
                // 【掩体驻守】点射间歇躲进掩体 —— 跑向掩体（自然朝向），
                // 到位后贴墙站住"假装换弹"，驻守结束探头（离开掩体视线恢复）重新接战
                if (_coverHoldUntil > Time.time)
                {
                    Vector3 toCover = _coverPos - transform.position; toCover.y = 0f;
                    if (toCover.magnitude > 0.8f)
                        MoveTo(_coverPos, SprintSpeed);
                    else if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
                        _agent.isStopped = true;   // 已贴墙 —— 屏息停住
                    return;
                }

                // ---- Engage ---- 面向目标 + 距离带管理 + 开火
                Vector3 flat = tPos - transform.position; flat.y = 0f;
                if (flat.sqrMagnitude > 0.01f)
                {
                    Quaternion look = Quaternion.LookRotation(flat);
                    // 【人性化】瞄准惯性 —— 旧版 360°/s 瞬间锁脸太机械；
                    // 降到 220°/s 有真人转身的惯性，<12° 开火门限天然变成"瞄准收敛时间"
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, look, 220f * Time.deltaTime);
                }

                Vector3 away = -flat.normalized;
                Vector3 right = Vector3.Cross(flat.normalized, Vector3.up);
                Vector3 dest;
                float speed;
                if (lowHp)
                {
                    // 【掩体后撤】低血时每 1s 掷一次骰：附近有掩体优先撤进掩体，
                    // 找不到才背向直线拉开（旧版无脑背向跑容易被追尾）
                    _retreatCheckTimer -= Time.deltaTime;
                    if (_retreatCheckTimer <= 0f)
                    {
                        _retreatCheckTimer = 1f;
                        _retreatCover = BotPerception.FindCoverPoint(transform.position, tPos, out var c)
                            ? c : transform.position + away * 8f;
                    }
                    dest = _retreatCover;
                    speed = WalkSpeed * 0.8f;
                }
                else if (dist < 10f)
                {
                    dest = transform.position + away * 4f;     // 贴脸拉开（僵尸 1.8m 挠人）
                    speed = SprintSpeed;
                }
                else if (dist > 30f)
                {
                    dest = tPos;                               // 太远压进射程
                    speed = SprintSpeed;
                }
                else
                {
                    dest = transform.position + right * _strafeDir * 3f;   // 射程内横向走位
                    speed = WalkSpeed;
                }
                MoveTo(dest, speed, autoFace: false);   // 脸已面向目标，走位不转脸

                // 【2026-12-05】交火小跳已删除 —— 旧版每 1.5~3s 随机把模型抬起 0.45m，
                // 造成 BOT 快速上下跳/幻影。现在模型始终贴地，只保留横向走位。

                bool aimed = Time.time - _acquiredTime >= _profile.reactionTime
                    && Vector3.Angle(transform.forward, flat) < 12f;
                if (aimed) TryThrowRegenGrenade(_target, dist);

                // 【人性化】点射节奏 —— 连射 3~5 发 → 停 0.3~0.6s（真人压枪换节奏），
                // 不再匀速 4 发/秒泼水；反应延迟照旧在点射放行前把关
                bool burstActive = Time.time >= _burstPauseUntil;
                if (burstActive && _burstLeft <= 0) _burstLeft = Random.Range(3, 6);
                if (burstActive && aimed && _fireCooldown <= 0f && _magAmmo > 0 && _reloadTimer <= 0f)
                {
                    FireAt(_target);
                    _magAmmo--;
                    if (_magAmmo <= 0) _reloadTimer = ReloadSeconds;   // 打空自动换弹
                    _fireCooldown = lowHp ? 1.5f / FireRate : 1f / FireRate;
                    _burstLeft--;
                    if (_burstLeft <= 0)
                    {
                        _burstPauseUntil = Time.time + Random.Range(0.3f, 0.6f);
                        // 【掩体骰】点射间歇 35% 概率躲掩体（激进型更少躲）—— 战术停顿
                        if (Random.value < 0.35f - _profile.aggression * 0.1f
                            && BotPerception.FindCoverPoint(transform.position, tPos, out var cov))
                        {
                            _coverPos = cov;
                            _coverHoldUntil = _burstPauseUntil + 0.6f;
                        }
                    }
                }
            }
            else
            {
                // ---- Chase ---- 追最后已知位置（NavMesh 会绕过掩体，旧版直线撞墙根因已除）
                MoveTo(_lastSeenPos, SprintSpeed);
            }
        }

        // ================================================================
        // 行动层 —— NavMesh 寻路 + 分离转向；烘焙未就绪降级直线
        // ================================================================

        private void MoveTo(Vector3 dest, float speed = WalkSpeed, bool autoFace = true)
        {
            if (_agent != null && _agent.enabled)
            {
                // off-mesh 自愈 —— agent 漂出网面（Z箱挖洞覆盖脚下/传送/烘焙缝隙）时，
                // Unity 会反复把它拽回最近网面点 = "走几步闪回"。主动吸附或降级，绝不硬扛
                if (!_agent.isOnNavMesh)
                {
                    // 【2026-12-05】吸附回网面也要防隔墙：目标点与当前点之间有墙就不 Warp
                    bool healed = BotPerception.SampleNavPoint(transform.position, out var back)
                        && !BotPerception.WorldCapsuleBlocked(transform.position + Vector3.up,
                            back + Vector3.up, 0.4f);
                    if (healed)
                        _agent.Warp(back);
                    else
                    {
                        _agent.enabled = false;   // 附近无网面或被墙挡住 —— 降级直线移动
                        return;
                    }
                }

                _agent.isStopped = false;
                float spdMul = _prog != null ? _prog.GetSpeedMul() : 1f;
                if (Time.time < _slimeSlowUntil) spdMul *= 0.5f;   // 粘液兽颅减速
                if (Time.time < _slimeRootUntil) spdMul = 0f;      // 粘液久留禁锢
                _agent.speed = speed * spdMul;

                // 朝向走实际路径方向（降级模式下才用目的地方向）；Engage 走位传 autoFace=false
                // —— 那时决策层已把身体面向目标，横向位移不该把脸转走
                if (autoFace)
                {
                    Vector3 v = _agent.velocity; v.y = 0f;
                    if (v.sqrMagnitude < 0.04f)
                    {
                        v = dest - transform.position; v.y = 0f;
                    }
                    if (v.sqrMagnitude > 0.01f)
                    {
                        Quaternion look = Quaternion.LookRotation(v.normalized);
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, look, 360f * Time.deltaTime);
                    }
                }

                // 目的地重设节流 —— 0.25s 或目标点挪了 1m 以上才重算路径（省寻路开销）
                _destTimer -= Time.deltaTime;
                if (_destTimer <= 0f || Vector3.Distance(_destination, dest) > 1f)
                {
                    _destTimer = 0.25f;
                    _destination = dest;
                    var friendlies = CollectFriendlyTransforms();
                    _agent.SetDestination(BotPerception.WithSeparation(transform, dest, friendlies));
                }
            }
            else
            {
                // 【2026-11 修"有时穿墙"】降级直线推进 —— 旧版完全无碰撞（agent 在烘焙完成前
                // 出生/掉出网面的佣兵会永久停在这条路上，直穿墙体）。两件套：
                //   1. 烘焙就绪自愈：每 2s 重试吸附网面重开 agent（回到有碰撞的主路径）
                //   2. 每步胶囊扫掠体检：撞世界几何就停（决策层稍后重选目的地）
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
                            return;   // 本帧交给 agent 接管
                        }
                    }
                }

                Vector3 dir = dest - transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.04f)
                {
                    dir.Normalize();
                    float spd = speed * (_prog != null ? _prog.GetSpeedMul() : 1f);
                    if (Time.time < _slimeSlowUntil) spd *= 0.5f;
                    if (Time.time < _slimeRootUntil) spd = 0f;
                    Vector3 next = transform.position + dir * (spd * Time.deltaTime);

                    // 扫掠体检要排除自己的实体胶囊（CheckCapsule 会命中自身重叠 —— 先临时关）
                    var selfCol = GetComponent<CapsuleCollider>();
                    bool colOn = selfCol != null && selfCol.enabled;
                    if (selfCol != null) selfCol.enabled = false;
                    int wallMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
                    // 【2026-12-05】统一世界几何校验：包含 MinimapHidden 边界墙，过滤角色实体
                    bool blocked = BotPerception.WorldCapsuleBlocked(transform.position + Vector3.up,
                        next + Vector3.up, 0.4f);
                    if (selfCol != null) selfCol.enabled = colOn;

                    if (!blocked)
                    {
                        // 【2026-11 修"浮空行走"】降级路径没有 agent 贴网面 —— 出生/被击退
                        // 悬空时直线位移会保持原 Y 永远飘着；每步向下短射线贴地
                        if (Physics.Raycast(next + Vector3.up * 0.6f, Vector3.down, out var gHit, 2.5f,
                                wallMask, QueryTriggerInteraction.Ignore)
                            && gHit.normal.y > 0.6f)
                            next.y = gHit.point.y + 0.05f;

                        transform.position = next;
                        if (autoFace) transform.rotation = Quaternion.LookRotation(dir);
                    }
                }
            }
        }

        /// <summary>
        /// 【2026-11 修堆叠穿模】位置级分离 —— 佣兵之间/与玩家推开重叠（友军列表），
        /// 与僵尸之间也推开（敌对贴身只发生在被挠瞬间，攻击距离 1.8m > 分离距离 0.9m，不干扰交战）。
        /// 【2026-12-04 修"碰撞推人"】友军与僵尸两个方向统一改为"只对移动方生效"——
        /// 静止的实体不再被 Warp 推开（等效模型互撞但不推动另一方）。
        /// 旧版"对僵尸的推离保留（尸潮挤压）"设计废弃：任何方向都不得推走静止实体。
        /// 静止判定用分离周期间的实际位移（agent 速度/降级直移两种模式统一口径）。
        /// </summary>
        private float _sepTimer;
        private readonly List<Transform> _zombieBuf = new List<Transform>(16);
        private Vector3 _lastSepPos;
        private float _lastSepTime = -999f;

        /// <summary>
        /// 【2026-12-04 玩家侧确定性让位】玩家 MoveSplit 前调用 —— BOT 本帧移动产生的
        /// 与玩家的胶囊重叠立即让位。Update 尾部钳制会被提前 return 分支（寻箱/转身
        /// 窗口等）跳过且脚本顺序不可控，玩家侧调用与 CC.Move 同帧同脚本，时序确定。
        /// 返回是否实际弹开（供玩家侧 SyncTransforms 降频）。
        /// </summary>
        public bool EjectFromPlayer()
        {
            return BotPerception.ClampToPlayer(_agent, transform, 0.45f);
        }

        private void SeparateNow()
        {
            const float myRadius = 0.45f;   // 2026-11 修穿模：0.4→0.45

            // 位移测速：上个分离周期（~0.1s）挪了 <0.03m = 静止
            Vector3 p = transform.position;
            float dt = Time.time - _lastSepTime;
            Vector3 d = p - _lastSepPos; d.y = 0f;
            bool idle = _lastSepTime > 0f && dt > 0.01f && d.magnitude / dt < 0.3f;
            _lastSepPos = p; _lastSepTime = Time.time;

            BotPerception.Separate(_agent, transform, myRadius, CollectFriendlyTransforms(), 0.5f, idle);

            _zombieBuf.Clear();
            var zs = _match.Zombies;
            for (int i = 0; i < zs.Count; i++)
            {
                var z = zs[i];
                if (z != null && !z.IsDead) _zombieBuf.Add(z.transform);
            }
            BotPerception.Separate(_agent, transform, myRadius, _zombieBuf, 0.46f, idle);
        }

        /// <summary>友军分离列表 —— 存活佣兵 + 玩家（僵尸不算友军，不推开）</summary>
        private readonly List<Transform> _friendBuf = new List<Transform>(20);
        private List<Transform> CollectFriendlyTransforms()
        {
            _friendBuf.Clear();
            var mercs = _match.Mercs;
            for (int i = 0; i < mercs.Count; i++)
            {
                var m = mercs[i];
                if (m != null && !m.IsDead && m != this) _friendBuf.Add(m.transform);
            }
            var player = FpsPlayerController.Instance;
            if (player != null && !player.IsDead) _friendBuf.Add(player.transform);
            return _friendBuf;
        }

        // ================================================================
        // 射击 —— 反应延迟在 HandleCombat 把关；这里处理散布 miss + 枪声广播
        // ================================================================

        /// <summary>
        /// 射击 —— 街机 AI 惯例：视线通畅即有命中意图，难度档案的 aimError 折算 miss 概率
        /// （miss = 曳光弹偏出、伤害不结算 —— 观感"打偏了"而不是"没打"）。
        /// 【2026-11 智能度修复】伤害直接结算到目标，射线只画弹道 —— 友军不挡弹。
        /// </summary>
        private void FireAt(ZombieEnemy target)
        {
            Vector3 origin = transform.position + Vector3.up * 1.6f;
            Vector3 aim = target.transform.position + Vector3.up * 1.2f;   // 瞄僵尸胸口
            Vector3 dir = (aim - origin).normalized;

            // 弹道终点：沿射线找真实几何遮挡（墙就打在墙上），无遮挡打到目标身上
            Vector3 end = aim;
            int n = Physics.RaycastNonAlloc(origin, dir, _shotBuf, AttackRange + 5f);
            float bestBlock = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var h = _shotBuf[i];
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.collider.GetComponentInParent<MercAIController>() != null) continue;
                if (h.collider.GetComponentInParent<FpsPlayerController>() != null) continue;
                if (h.collider.GetComponentInParent<ZombieEnemy>() != null) continue;
                if (h.distance < bestBlock) { bestBlock = h.distance; end = h.point; }
            }

            // 散布 —— aimErrorDeg/20 折算 miss 率（Elite 1.5°≈7%，Veteran 4°≈20%，Rookie 8°≈40%）
            // 【生化Z 隐身交互】目标处于隐身（芭比脉冲/隐身技能）→ 命中率按系数打折（v1.1 §4.2）
            float miss = Mathf.Clamp01(_profile.aimErrorDeg / 20f);
            var tProg = target.Progression;
            if (tProg != null) miss += (1f - miss) * tProg.GetStealthFactor();
            bool hit = Random.value > Mathf.Clamp01(miss);
            if (hit)
            {
                // 【生化Z】伤害 = 基础 × 英雄 × Z箱×2 × 士气 × DDA佣兵系数 × 步枪大师
                float dmg = Damage * _heroDamageMul;
                if (Time.time < _crateBoostUntil) dmg *= 2f;
                if (_match != null) dmg *= _match.MoraleBonusMul * (_match.Dda != null ? _match.Dda.MercDamageMul : 1f);
                if (_prog != null) dmg *= (1f + _prog.GetGunDamageMul()) * _prog.GetGlassCannonGunMultiplier();
                // 【2026-11 武器类型扩充】佣兵固定持步枪 —— 只吃步枪大师；
                // 抽到冲锋枪/霰弹/狙击大师时空转（Roguelike 随机性代价，与"Bot 抽到袋鼠"同口径）

                // 致命打击（Bot 自动释放后下一发处决 —— 计真杀不复活）
                bool lethal = _prog != null && _prog.HasActive(MutationEffect.LethalEdge);
                if (lethal) { dmg = 99999f; _prog.TryConsumeActive(MutationEffect.LethalEdge); }
                if (_prog != null) dmg *= _prog.GetFrontAssaultMultiplier(target.transform, transform.position);

                target.TakeDamage(dmg, aim, lethal, 0f, WeaponKind.Rifle, BotId, directHumanGunSource: this);   // lethal 仍复用近战真杀通道
                if (target.IsDead) { Kills++; _match?.OnBotKill(this); }

                // 输出经验 + 能量（人类口径：伤害×0.5）
                if (_prog != null) { _prog.AddDamageXp(dmg); _prog.AddEnergyDealt(dmg); }
            }
            else
            {
                // 打偏 —— 弹着点按散布角偏出（曳光弹视觉要"看起来真的偏了"）
                Quaternion spread = Quaternion.AngleAxis(
                    _profile.aimErrorDeg * Random.Range(0.5f, 1.5f),
                    Random.onUnitSphere);
                end = origin + spread * (end - origin);
            }

            // 视觉反馈：曳光弹 + 枪口火花（远处玩家能看到"BOT 在开火"）——
            // 优先从真实枪管尖端发射（挂枪后"火光悬空"很出戏），无枪回退胸口估算点
            Vector3 muzzle = GunMuzzleTip(origin + dir * 0.4f, dir);
            BotTracerPool.Spawn(muzzle, end);
            MuzzleFxPool.Spawn(muzzle, dir);
            // BOT 枪声（3D 世界音，玩家能听出交火方向）
            FpsSfx.PlayBotGunshot(muzzle);

            // 枪声广播 —— 僵尸循声摸人、游猎队友排查（听觉系统数据源）
            EventBus.Publish(new GunshotEvent { position = origin, radius = GunshotHearRadius });
        }
        private readonly RaycastHit[] _shotBuf = new RaycastHit[16];

        /// <summary>
        /// 枪管尖端 —— 枪体 AABB 沿射击方向的支撑角点（蒙皮包围盒每帧更新，
        /// 跟着持枪动画走）；枪未挂载/已隐藏时回退 fallback（胸口估算点）。
        /// </summary>
        private Vector3 GunMuzzleTip(Vector3 fallback, Vector3 dir)
        {
            if (_gunRenderer == null || !_gunRenderer.enabled) return fallback;
            Bounds b = _gunRenderer.bounds;
            if (b.size.sqrMagnitude < 0.0001f) return fallback;   // 首帧占位空 bounds
            return b.center + Vector3.Scale(b.extents, new Vector3(
                Mathf.Sign(dir.x), Mathf.Sign(dir.y), Mathf.Sign(dir.z)));
        }

        // ================================================================
        // 受击 / 死亡
        // ================================================================

        /// <summary>被攻击 —— IDamageable 标准入口（玩家射线走这里，无僵尸归属）</summary>
        public void TakeDamage(float dmg, Vector3 hitPoint)
        {
            TakeDamage(dmg, hitPoint, null);
        }

        /// <summary>
        /// 被僵尸攻击（带击杀归属）—— ZombieEnemy 挠佣兵走这个重载。
        /// HP 归零后 OnMercKilled 事件会把 _lastAttacker 传给 MatchController，
        /// 普通僵尸凭击杀数进化成母体（进化链的归属依据）
        /// </summary>
        public void TakeDamage(float dmg, Vector3 hitPoint, ZombieEnemy attacker, bool scratchOnly = false)
        {
            if (_isDead) return;
            // Warmup 期间佣兵无敌 —— 感染链还没开始，不能被玩家提前打乱
            if (_match != null && !_match.MercDamageAllowed) return;
            // 【2026-12-09 用户需求】回合结束后（时间到/胜负已定）僵尸不再能感染佣兵，
            // 直到下一回合开始才恢复结算。
            if (_match != null && !_match.DamageAllowed) return;

            if (scratchOnly)
            {
                if (_prog != null) dmg *= (1f - _prog.GetDamageTakenReduce()) * _prog.GetGlassCannonTakenMultiplier();
                _hp -= Mathf.Clamp(dmg, 0f, Mathf.Max(0f, _hp - 1f));
                return;
            }

            if (attacker != null)
            {
                _lastAttacker = attacker;
                _hateTarget = attacker;   // 报复：效用分最高权重钉死挠我的那只
                // 被打即"知道它在哪"—— 哪怕在墙后也刷新记忆（受击定位，FPS 常识）
                _target = attacker;
                _acquiredTime = Time.time;
                _lastSeenPos = attacker.transform.position;
                _lastSeenTime = Time.time;
            }
            // 【生化Z】承伤充能（能量条不因只挨打就停滞）
            if (_prog != null) _prog.AddEnergyTaken(dmg);
            // 钢铁铠甲 —— 佣兵侧也吃减伤（通用技能双方共享）
            if (_prog != null) dmg *= (1f - _prog.GetDamageTakenReduce()) * _prog.GetGlassCannonTakenMultiplier();
            _hp -= dmg;
            if (_hp <= 0f)
            {
                _hp = 0f;
                // 技能只认致死伤害来源；不能把无来源伤害归给上一次攻击者。
                LethalDamageSource = attacker;
                Die();
            }
        }

        internal ZombieEnemy LethalDamageSource { get; private set; }

        private void Die()
        {
            if (_isDead) return;
            _isDead = true;
            ResetRegenGrenade();
            _prog?.MarkDead();   // 生化Z：停止成长推进
            if (_agent != null) _agent.isStopped = true;
            // 通知 MatchController：我被感染了，把我变成僵尸（带上击杀者供进化链判定）
            OnMercKilled?.Invoke(this, _lastAttacker);
            if (_rifleGo != null) _rifleGo.SetActive(false);   // 僵尸不持枪
            // 视觉提示：全身染绿（感染中，模型/胶囊通用）
            if (_body != null)
                foreach (var mr in _body.GetComponentsInChildren<Renderer>())
                    mr.material.color = new Color(0.45f, 0.7f, 0.3f);
        }

        private void OnDestroy()
        {
            if (_body != null) Destroy(_body);
        }

        /// <summary>血量（HUD/调试用）</summary>
        public float Hp => _hp;
        public bool IsDead => _isDead;
        /// <summary>【2026-12-16】接触感染用实体胶囊半径（与根节点 CapsuleCollider 一致）</summary>
        public float BodyRadius => 0.45f;

        /// <summary>【2026-12-07】疫苗烟雾：站在疫苗区内的佣兵弹匣直接补满</summary>
        public void RefillMagazine()
        {
            if (_isDead) return;
            _magAmmo = MagSize;
            _reloadTimer = 0f;
        }
    }
}
