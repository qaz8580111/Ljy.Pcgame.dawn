# 《曙光》设计文档 —— FPS 生化模式

> 第二个故事包。FPS 生化模式（参考 CF 生化 + 生化Z 融合），单人先行版。
> 主题：黎明前的最后一战。地图池见 `FpsRoomConfig.Maps`（当前为三张 CS16Forge 地图）。

---

## 1. 玩法循环图

```
剧情简报（act_brief 旁白 ×2，各 3s）
        │  Trigger 节点等待 fps_match_start（时序协议见 §7）
        ▼
┌─ Warmup（10s 倒计时，HUD 顶部报数）────────────────────────┐
│  玩家可自由移动/射击/换枪；Z 箱不刷新；僵尸不上船              │
└──────────────┬─────────────────────────────────────────────┘
               │ 发布 fps_match_start（第一波来袭时，剧情进 act_defend）
               ▼
┌─ Battle（波次循环）─────────────────────────────────────────┐
│   wave1(3 只) → 10s 间隔 → wave2(5 只) → 10s 间隔            │
│   → wave3(7 只 + 母体，母体带 Rage/Stomp 技能)                │
│                                                              │
│   并行：每 20s 刷一个 Z 补给箱（3 个箱点随机 + 偏移）           │
│         玩家 1.5m 内自动拾取 → 10s 伤害 ×2（HUD 提示强化）      │
│                                                              │
│   负伤暴走：僵尸 HP<30% 时移速 ×1.5（CF 生化同款压迫感）        │
└──────────────┬───────────────────────────────────────────────┘
               │
     玩家死亡 ──┤── 第三波清空 + 存活
               ▼                    ▼
           失败结算              胜利结算
   flag_dawn_lose         flag_dawn_win
   ──────────── 共同 ────────────
   发布 fps_match_end（剧情 Goal 等待 → act_settle 分支）
   击杀全程广播 GameModeEvent{key="fps_kill", value=累计击杀}
```

## 2. 阶段 / 波次参数表

| 阶段/参数 | 数值 | 说明 |
|---|---|---|
| Warmup 时长 | 10s | 倒计时期间可动，HUD 每秒报数 |
| 波次 | wave1=3 / wave2=5 / wave3=7+母体 | 波间间隔 10s |
| 波间隔 | 10s | 清空上一波后倒计时，HUD 报数 |
| 普通僵尸 | HP 100 / 伤 15 / 速 3 | 胶囊白模 1.9m 绿黑 |
| 母体 | HP 800 / 伤 30 / 速 4 | 2.2m 红色，第三波压轴 |
| 暴走 | HP<30% → 速 ×1.5 | 普通僵尸与母体通用 |
| 僵尸攻击节奏 | 距离 1.8m 内每 1.2s 出手，命中判定 +0.8m 容差 | 容差防绕圈走位挥空 |
| Z 补给箱 | 每 20s 刷 1 个，拾取半径 1.5m，拾取后 10s 伤害 ×2 | 黄色自发光立方体，甲板中部 3 箱点随机 |
| 玩家 | HP 100 / 走 4.5 / 疾跑 7 / 跳 5 / 重力 -15 | 灵敏度接 SettingsManager |
| AK47 | 伤 28 / 射速 10/s / 弹匣 35 / 备弹 140 / 换弹 2.2s | 全自动主力 |
| DESERT | 伤 60 / 射速 2.5/s / 弹匣 7 / 备弹 42 / 换弹 1.8s | 半自动重炮 |
| Knife | 伤 40 / 攻速 1.2/s / 射程 2m | 数据就绪，框架阶段不做 viewmodel |

## 3. 技能表

| 技能 | 阵营 | 键 | 效果 | CD | 时长 |
|---|---|---|---|---|---|
| 疾跑 Dash | 佣兵 | Q | 移速 ×1.6 | 8s | 3s |
| 护盾 Shield | 佣兵 | F | 受伤 ×0.4 | 15s | 4s |
| 狂暴 Rage | 母体 | AI 自动 | 移速/攻速 ×1.5 | 12s | 5s |
| 践踏 Stomp | 母体 | AI 自动（距玩家≤3.5m） | 半径 4m 伤 35 + 击退 | 10s | 瞬时 |

HUD 底部两个技能框显示 Q/F 冷却（遮罩条 + 百分比文本，就绪显示"就绪"）。
母体技能按 CD 无脑施放（单人版 AI 简化，无前置判断；Stomp 打空不进冷却）。

## 4. 与 CF 生化 / 生化Z 的对应与裁剪说明

| CF/生化Z 特性 | 本版处理 |
|---|---|
| 真人联机（佣兵 vs 僵尸阵营对抗） | **砍掉**。单人先行：玩家=佣兵，僵尸全 AI。扩展点：Netcode for GameObjects 联机、佣兵 AI 队友 |
| 母体感染玩家 → 玩家变僵尸阵营 | **砍掉**。单人版死亡即结算失败（变僵尸无意义） |
| 僵尸拾取 Z 箱升级变异链（幽灵/隐身/毒尸） | **砍掉**，留 TODO 扩展点（ZombieEnemy 目标分支）。本版僵尸 AI 不与 Z 箱交互 |
| 英雄武器（拾 Z 箱换特殊枪） | 简化为「伤害 ×2 buff（10s）」—— 数值循环先立住，武器变换后续接 |
| 多张生化地图 / 回合计分 | 单图单局。波次表写死在 BiochemicalMatchController（一处调平衡） |
| 僵尸卡点/寻路复杂化 | CharacterController 直线追击 + 挥击容差，不做 A* |
| 技能 | 生化Z 精神移植：佣兵 2 技能（疾跑/护盾）+ 母体 2 技能（狂暴/践踏） |

## 5. 素材来源与替换计划

| 资产 | 来源（CrossFire---UNITY-main/Client/Assets） | 本包路径（Resources 可加载） |
|---|---|---|
| AK47 | CROSSFIRE ITEMS/Weapons FPS/AK47（69 文件） | Art/Resources/Dawn/Weapons/AK47/ |
| DESERT | CROSSFIRE ITEMS/Weapons FPS/DESERT（52 文件） | Art/Resources/Dawn/Weapons/DESERT/ |
| Knife | CROSSFIRE ITEMS/Weapons FPS/Knife（19 文件） | Art/Resources/Dawn/Weapons/Knife/ |
| 角色备料（Arch） | CROSSFIRE ITEMS/Characters/Arch（127 文件） | Art/Characters/Arch/（非 Resources，暂无运行时引用） |

- 拷贝含全部 `.meta`（GUID 引用链：prefab→fbx→材质→贴图不破坏）。**拷入内容 0 个 .cs 文件**，无脚本冲突处理需求。
- **替换计划**：CF 素材为占位（版权风险，后续自制）。美术替换只需保持 Resources 路径下同名 prefab/fbx。
- 当前地图池为三张 CS16Forge GoldSrc 转换地图（生化仓库 2014 / 生化意大利 v3 / ZOD 沙漠），由 DawnIndustrialSceneBuilder 按 Build Settings 以 Additive 方式追加加载，支持生化Z、终结者和竞技模式。

## 6. 已知限制与下一步路线

**已知限制（框架阶段接受）**
1. 僵尸白模胶囊 + 玩家无身体占位（第一人称不渲染自己）。
2. viewmodel 只挂模型不播动画（AK47 prefab 的 Animator 状态名未核对，留 TODO）。
3. 无音效（开火/受击/母体吼叫全缺）；无命中特效。
4. ADS（右键）输入已绑定未接瞄准（FOV/准星变化未做）。
5. 落点 Raycast 可能命中舰岛顶面 —— 生成日志有告警，手工调点即可。
6. 剧情结算需要鼠标 —— 光标由 FpsPlayerController 守护（选择面板弹出自动解锁）。

**下一步路线**
1. 联机：Netcode for GameObjects —— 真人佣兵 vs 真人僵尸阵营，MatchController 状态机服务器权威化。
2. 武器拾取：地图散落枪械点（生化Z 掉落逻辑），Knife 升级为可用武器槽。
3. 僵尸变异链：Z 箱僵尸拾取 → 幽灵/毒尸/隐身分支 AI。
4. 手感打磨：开火音效/命中反馈/后坐力散布/ADS 瞄准/换枪动画。
5. 美术替换：自制角色（Arch 备料已就位）与武器，替换 CF 素材。

## 7. 剧情 / 对战握手协议（triggerId 对账）

| triggerId | 发布点 | 消费点 |
|---|---|---|
| `fps_match_start` | BiochemicalMatchController.StartBattleWave(0)（第一波来袭时发布） | story.json act_brief 的 Trigger 节点 |
| `fps_match_end` | BiochemicalMatchController.FinishMatch（胜/负结算时） | story.json act_defend 的 Goal 节点（minCount 1） |

**为什么 fps_match_start 在第一波来袭而不是 Warmup 开始时发布**：
StoryManager 的 Trigger 节点无历史回查（`OnTriggerActivated` 只解除"正在等待"的等待），
事件先于等待发布会被永久错过、剧情卡死。场景构建发生在 act_brief 开始时（fps_match_start
若在构建里立刻发布，此时简报旁白还没播完、Trigger 节点尚未开始等待 → 错过）。
延迟到 Warmup 结束（t=10s）发布：旁白 2×3s 播完（t=6s）后 Trigger 已在等待 → 必定命中。

**胜负分支设计（act_settle → act_win/act_lose，依据引擎精确语义）**：
- `ExecuteNodeRoutine` 开头统一检查节点级 `requireFlags`，不满足 → 整节点静默跳过（StoryManager.cs）；
- `ChoicePanel` 会过滤掉 requireFlags 不满足的选项，**若某 Choice 的全部选项都被过滤，面板出现零按钮 → 永久卡死**。
- 因此采用「两个串行 Choice，各自只带一个无选项级过滤的选项」：
  - 胜：Choice1（节点 requireFlags=["flag_dawn_win"]）显示 → 玩家选「继续」→ gotoActId="act_win"；
  - 败：Choice1 被静默跳过 → Choice2（无条件）显示「继续」→ gotoActId="act_lose"；
  - 幕数组顺序 `[brief, defend, settle, lose, win]`，act_win 是**最后一幕**且其旁白节点带
    requireFlags=["flag_dawn_win"]：
    - 胜路：settle 跳 act_win 播文案 → 数组越界 → OnStoryEndEvent 结束 ✓
    - 败路：settle 跳 act_lose 播文案 → 顺序自动推进 act_win → 旁白节点被 requireFlags 静默跳过 → 越界结束 ✓
  - 两条路都走得通、永不卡死、永不播错文案。

## 8. 文件清单

```
Assets/Stories/Dawn/
├── Design.md                 # 本文档
├── story.json                # 剧情包（5 幕：简报/防守/结算/失守/曙光）
├── Art/Resources/Dawn/Weapons/AK47|DESERT|Knife/   # 武器 prefab/fbx/动画（Resources 加载）
├── Art/Characters/Arch/      # 角色备料（暂无运行时引用）
└── Scripts/DawnShipSceneBuilder.cs          # FPS 玩家工厂（出生贴地/相机复用）

Assets/Scripts/Gameplay/FPS/
├── FpsInput.cs               # 纯代码 InputActionAsset + 轮询便捷属性
├── IDamageable.cs            # 受击接口
├── WeaponBase.cs             # 武器数据 + 弹药状态机 + 三枪数值工厂
├── SkillBase.cs              # 技能基类 + Dash/Shield/Rage/Stomp
├── FpsPlayerController.cs    # 第一人称移动/射击/技能/光标守护/HUD 推送
├── ZombieEnemy.cs            # 僵尸 AI 状态机（普通/母体）
├── BiochemicalMatchController.cs   # 对战状态机（Warmup/波次/Z箱/结算）
├── FpsHudPanel.cs            # HUD 面板（准星/HP/弹药/技能/消息行，纯代码构建，UIPanel 子类）
└── FpsGameplayMode.cs        # 玩法模式（注册 "FPS" / 输入与 HUD 生命周期）

Assets/Resources/Stories/
├── manifest.json             # 追加 Dawn 条目（gameplayMode:"FPS"）
└── Dawn/story.json           # 剧情包注册
```
