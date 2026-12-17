/**
 * FpsInput.cs
 * ------------------------------------------------------
 * FPS 玩法输入 —— 纯代码构建 InputActionAsset（无外部 .asset 依赖）
 *
 * 为什么不用外部输入资产：
 *   项目惯例（PlayerController.BuildDefaultInputAsset 同款手法）：
 *   外部资产缺失时代码内置兜底。FPS 是全新玩法，干脆直接代码内置，
 *   不建外部资产 —— 故事包自包含，拷代码即拷输入方案。
 *
 * 输入映射（与任务约定一致）：
 *   Move      = WASD 2D 复合绑定（Value）
 *   Look      = 鼠标增量（Value, <Mouse>/delta）
 *   Fire      = 鼠标左键（Button）    ADS    = 鼠标右键（Button，框架阶段未接瞄准镜，留位）
 *   Jump      = Space                 Sprint = LeftShift
 *   Reload    = R                     （初始技能 Dash/Shield 已删除，键位释放）
 *   Pause     = Escape（由 UIManager 全局 ESC 逻辑处理 —— FPS 模式下按 ESC
 *              走暂停菜单链路，玩家控制器不消费它；此处留绑定仅为完整性）
 *
 * 读取方式：Update 轮询式（不是事件回调）——
 *   玩家控制器每帧先调用 Update() 刷新"按帧边沿"缓存（FirePressed 等），
 *   再读便捷属性。理由：不依赖 InputSystem 的 WasPressedThisFrame 版本差异，
 *   且轮询读取顺序完全可控（先刷新后消费），帧间状态不会丢。
 *
 * 单例约定：FpsGameplayMode.OnEnterMode 创建并 BindShared；
 *   玩家控制器通过 FpsInput.Shared 读取。玩家兜底自建（场景先于模式初始化
 *   的异常时序）也走 Shared，保证退出清理始终只有一个入口。
 */

using UnityEngine;
using UnityEngine.InputSystem;

namespace Dawn.Gameplay.FPS
{
    public class FpsInput
    {
        // ================================================================
        // 共享实例 —— 模式层创建 / 玩家层消费 / 退出时统一销毁
        // ================================================================

        /// <summary>当前生效的 FPS 输入实例（FPS 模式全场唯一）</summary>
        public static FpsInput Shared { get; private set; }

        /// <summary>绑定共享实例 —— 模式进入时传 this，退出时传 null</summary>
        public static void BindShared(FpsInput input) { Shared = input; }

        // ================================================================
        // InputAction 句柄
        // ================================================================

        private InputActionAsset _asset;   // 整套资产（ScriptableObject，退出时 Destroy）
        private InputAction _move;         // WASD 移动
        private InputAction _look;         // 鼠标增量
        private InputAction _fire;         // 开火（左键）
        private InputAction _ads;          // 机瞄（右键，框架阶段预留）
        private InputAction _jump;         // 跳跃
        private InputAction _sprint;       // 疾跑
        private InputAction _reload;       // 换弹
        private InputAction _pause;        // 暂停（实际由 UIManager 消费）

        // 【生化Z】变异主动技能键已全部取消（2026-11：人类不再有主动技能，避免与武器键冲突）；
        // B 键改为"开局倒计时选武器"
        private InputAction _weaponSelect;
        private bool _weaponSelectPressedCached;
        private bool _weaponSelectHeldPrev;
        // 【生化Z 技能点】5=随机学新技能 P=进化已有技能 O=技能面板（纯查看）
        private InputAction _skillAcquire;
        private InputAction _skillEvolve;
        private InputAction _skillPanel;
        private bool _skillAcquirePressedCached;
        private bool _skillAcquireHeldPrev;
        private bool _skillEvolvePressedCached;
        private bool _skillEvolveHeldPrev;
        private bool _skillPanelPressedCached;
        private bool _skillPanelHeldPrev;

        // 【2026-12-03 终结者模式】E=幽灵猎手变身 G=僵尸主动技能
        private InputAction _hunterTransform;
        private InputAction _zombieSkillG;
        private bool _hunterTransformPressedCached;
        private bool _hunterTransformHeldPrev;
        private bool _zombieSkillGPressedCached;
        private bool _zombieSkillGHeldPrev;

        // ---- 按帧边沿缓存（Update() 刷新）----
        private bool _fireHeldPrev;
        private bool _firePressedCached;
        private bool _adsHeldPrev;
        private bool _adsPressedCached;
        private bool _jumpHeldPrev;
        private bool _jumpPressedCached;
        private bool _reloadHeldPrev;
        private bool _reloadPressedCached;

        // ================================================================
        // 构建 —— ActionMap "Fps" + 全部动作与绑定
        // ================================================================

        public FpsInput()
        {
            _asset = ScriptableObject.CreateInstance<InputActionAsset>();
            var map = new InputActionMap("Fps");
            _asset.AddActionMap(map);

            // Move —— 2DVector 复合绑定把 WASD 合成 Vector2（照抄项目默认输入手法）
            _move = map.AddAction("Move", InputActionType.Value);
            _move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");

            // Look —— 鼠标增量（每帧像素位移，灵敏度换算在玩家控制器里做）
            _look = map.AddAction("Look", InputActionType.Value);
            _look.AddBinding("<Mouse>/delta");

            // 按键动作 —— Button 类型，按下时触发
            _fire = map.AddAction("Fire", InputActionType.Button);
            _fire.AddBinding("<Mouse>/leftButton");

            _ads = map.AddAction("ADS", InputActionType.Button);
            _ads.AddBinding("<Mouse>/rightButton");

            _jump = map.AddAction("Jump", InputActionType.Button);
            _jump.AddBinding("<Keyboard>/space");

            _sprint = map.AddAction("Sprint", InputActionType.Button);
            _sprint.AddBinding("<Keyboard>/leftShift");

            _reload = map.AddAction("Reload", InputActionType.Button);
            _reload.AddBinding("<Keyboard>/r");

            // 2026-11：删除初始技能（疾跑 E / 护盾 F）—— 键位释放，成长全部走变异技能池
            _pause = map.AddAction("Pause", InputActionType.Button);
            _pause.AddBinding("<Keyboard>/escape");

            // 【开局选武器】B 键（倒计时内打开武器选择面板；人类主动技能已全部取消）
            _weaponSelect = map.AddAction("WeaponSelect", InputActionType.Button);
            _weaponSelect.AddBinding("<Keyboard>/b");

            // 【生化Z 技能点】5=随机学新技能 P=进化已有技能 O=技能面板（纯查看）
            _skillAcquire = map.AddAction("SkillAcquire", InputActionType.Button);
            _skillAcquire.AddBinding("<Keyboard>/5");
            _skillEvolve = map.AddAction("SkillEvolve", InputActionType.Button);
            _skillEvolve.AddBinding("<Keyboard>/p");
            _skillPanel = map.AddAction("SkillPanel", InputActionType.Button);
            _skillPanel.AddBinding("<Keyboard>/o");

            // 【2026-12-03 终结者模式】E=人类变幽灵猎手（条件满足时）G=僵尸主动技能（终结者护盾/母体加速）
            _hunterTransform = map.AddAction("HunterTransform", InputActionType.Button);
            _hunterTransform.AddBinding("<Keyboard>/e");
            _zombieSkillG = map.AddAction("ZombieSkillG", InputActionType.Button);
            _zombieSkillG.AddBinding("<Keyboard>/g");
        }

        // ================================================================
        // 生命周期 —— 模式进入/退出配对调用
        // ================================================================

        public void Enable()
        {
            if (_asset != null && !_asset.enabled) _asset.Enable();
        }

        public void Disable()
        {
            if (_asset != null && _asset.enabled) _asset.Disable();
        }

        /// <summary>销毁底层 ScriptableObject 资产 —— 退出模式时调用（配对 Enable）</summary>
        public void Dispose()
        {
            if (_asset != null)
            {
                _asset.Disable();
                Object.Destroy(_asset);
                _asset = null;
            }
        }

        // ================================================================
        // 每帧刷新 —— 玩家控制器 Update 最先调用（保证边沿状态新鲜）
        // ================================================================

        public void Update()
        {
            _firePressedCached = RefreshEdge(FireHeld, ref _fireHeldPrev);
            _adsPressedCached = RefreshEdge(AdsHeld, ref _adsHeldPrev);
            _jumpPressedCached = RefreshEdge(JumpHeld, ref _jumpHeldPrev);
            _reloadPressedCached = RefreshEdge(ReloadPressed2, ref _reloadHeldPrev);
            _weaponSelectPressedCached = RefreshEdge(WeaponSelectHeld, ref _weaponSelectHeldPrev);
            _skillAcquirePressedCached = RefreshEdge(SkillAcquireHeld, ref _skillAcquireHeldPrev);
            _skillEvolvePressedCached = RefreshEdge(SkillEvolveHeld, ref _skillEvolveHeldPrev);
            _skillPanelPressedCached = RefreshEdge(SkillPanelHeld, ref _skillPanelHeldPrev);
            _hunterTransformPressedCached = RefreshEdge(HunterTransformHeld, ref _hunterTransformHeldPrev);
            _zombieSkillGPressedCached = RefreshEdge(ZombieSkillGHeld, ref _zombieSkillGHeldPrev);
        }

        /// <summary>边沿检测：本帧按住且上帧未按住 = 刚按下</summary>
        private static bool RefreshEdge(bool heldNow, ref bool heldPrev)
        {
            bool pressed = heldNow && !heldPrev;
            heldPrev = heldNow;
            return pressed;
        }

        // ================================================================
        // 便捷读取属性 —— 持续状态直接透传，按帧状态读缓存
        // ================================================================

        /// <summary>移动向量（WASD 合成，x=左右 y=前后，需要玩家自己转到相机空间）</summary>
        public Vector2 MoveVector => _move != null ? _move.ReadValue<Vector2>() : Vector2.zero;

        /// <summary>鼠标增量（像素/帧）</summary>
        public Vector2 LookDelta => _look != null ? _look.ReadValue<Vector2>() : Vector2.zero;

        /// <summary>开火键按住（连发枪用）</summary>
        public bool FireHeld => _fire != null && _fire.IsPressed();
        /// <summary>开火键刚按下（半自动/近战用）</summary>
        public bool FirePressed => _firePressedCached;

        /// <summary>机瞄按住（框架阶段预留 —— 不改准星/FOV，留扩展点）</summary>
        public bool AdsHeld => _ads != null && _ads.IsPressed();
        /// <summary>右键刚按下（近战重击消费 —— CF 经典左轻右重）</summary>
        public bool AdsPressed => _adsPressedCached;

        /// <summary>跳跃刚按下</summary>
        public bool JumpPressed => _jumpPressedCached;
        /// <summary>跳跃按住（不用于可变跳跃高度，预留）</summary>
        public bool JumpHeld => _jump != null && _jump.IsPressed();

        /// <summary>疾跑按住</summary>
        public bool SprintHeld => _sprint != null && _sprint.IsPressed();

        /// <summary>换弹刚按下</summary>
        public bool ReloadPressed => _reloadPressedCached;
        /// <summary>换弹按住（内部边沿用字段名带 2 避免与公开属性重名）</summary>
        private bool ReloadPressed2 => _reload != null && _reload.IsPressed();

        /// <summary>【开局选武器】B 刚按下（倒计时内打开主武器选择面板）</summary>
        public bool WeaponSelectPressed => _weaponSelectPressedCached;
        private bool WeaponSelectHeld => _weaponSelect != null && _weaponSelect.IsPressed();
        /// <summary>【生化Z 技能点】随机学新技能（数字 5）刚按下</summary>
        public bool SkillAcquirePressed => _skillAcquirePressedCached;
        /// <summary>【2026-12-06】随机学新技能键当前按住中 —— 长按连续学习</summary>
        public bool SkillAcquireHeld => _skillAcquire != null && _skillAcquire.IsPressed();
        /// <summary>【生化Z 技能点】进化已有技能（P）刚按下</summary>
        public bool SkillEvolvePressed => _skillEvolvePressedCached;
        private bool SkillEvolveHeld => _skillEvolve != null && _skillEvolve.IsPressed();
        /// <summary>【生化Z】技能面板（O，纯查看）刚按下</summary>
        public bool SkillPanelPressed => _skillPanelPressedCached;
        private bool SkillPanelHeld => _skillPanel != null && _skillPanel.IsPressed();

        /// <summary>【终结者模式】E 刚按下 —— 人类变幽灵猎手（条件由 Match 校验）</summary>
        public bool HunterTransformPressed => _hunterTransformPressedCached;
        private bool HunterTransformHeld => _hunterTransform != null && _hunterTransform.IsPressed();
        /// <summary>【终结者模式】G 刚按下 —— 僵尸主动技能（终结者护盾/母体加速）</summary>
        public bool ZombieSkillGPressed => _zombieSkillGPressedCached;
        private bool ZombieSkillGHeld => _zombieSkillG != null && _zombieSkillG.IsPressed();

        /// <summary>暂停键（FPS 模式不消费 —— UIManager 全局 ESC 逻辑负责开暂停菜单）</summary>
        public bool PausePressed => _pause != null && _pause.WasPressedThisFrame();
    }
}
