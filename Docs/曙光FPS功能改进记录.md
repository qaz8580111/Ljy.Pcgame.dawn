# 《曙光》FPS 五项功能实施记录

> 本文只记录**实施计划与验证**（五项功能：防掉落 / BOT 对战 / Tab 战绩 / 小地图 / 弹痕）。
> 机制与数值的权威说明见同目录《生化Z模式设计文档.md》，两者冲突时以设计文档为准。

## Context

《曙光》(Dawn) FPS 模式跑通后，用户提出 5 项改进：①玩家会从地图空隙掉出；②子弹打到任何东西都无弹痕反馈；③Tab 仍打开故事线索笔记而非战绩；④缺通用 FPS 小地图；⑤BOT 对战不完整（要开局生成人类→20s 倒计时→随机感染母体→全灭/超时判负，且 BOT 可配置留扩展标识）。

探索结论：**BOT 系统已有大半底子**（`BiochemicalMatchController` 已有 SpawnMercs/RandomizeMother/倒计时/胜负判定），主要缺口是时序（现在是倒计时结束才生成人类）、参数全 `private const` 不可配、胜负缺"僵尸全灭→人类胜"分支。弹痕根因已定位：`FireOnce` 只记录 `IDamageable` 命中，打墙/地面的命中点被 `continue` 丢弃。

约束：Built-in 管线（禁 URP API）、UGUI 纯代码构建（AutoBuildUI 范式）、中文注释、SafeStep 防炸、日志链验收。用户已拍板小地图形态：**俯视正交相机 RenderTexture 实拍 + 只显示自己和队友（僵尸不显示）**。

## 实施顺序与各项方案

### 第 1 步：防掉落

当前检查口径见《地图规范与导入指南.md》§0.4、§0.7；多层地图误救援事故见《纠错本.md》E11。

### 第 2 步：BOT 对战完善（战绩面板依赖它，先做）

**修改 `Assets/Scripts/Gameplay/FPS/BiochemicalMatchController.cs`**：

参数 const → public 序列化字段（`[Header]` 分组；组件是运行时 AddComponent，字段初始化值即默认值，构建器可代码覆盖）：
```csharp
[Header("对战时序")] public float warmupDuration = 20f; public float battleDuration = 180f;
[Header("BOT配置")]  public int aiCount = 2; public float botSpawnJitter = 1f;
                     public string botProfileId = "default";  // 扩展标识 → 未来 BotDefinition/SO
[Header("Z箱")]      public float crateInterval = 20f; ...（其余 3 个箱参数同步去 const）
```

时序调整（用户要求：开局生成人类 → 倒计时 20s → 感染）：
- `StartMatch()`：**先 `SpawnMercs()`**，再 `_phaseTimer = warmupDuration`，消息改"佣兵已就位 ×N —— 20 秒后感染爆发"。
- `HandleWarmup()` 到 0：**只做 `RandomizeMother() + StartBattlePhase()`**（删 SpawnMercs 调用）。
- `fps_match_start` 仍在 `StartBattlePhase` 发，剧情 Trigger 时序不变。
- `RandomizeMother()` 成功时置 `_infectionStarted = true`。

胜负判定 `CheckWinCondition()` 加分支：
- 人类全灭 → Lose（现状保留）
- **`_zombies.Count == 0 && _infectionStarted` → Win（僵尸全灭=人类胜，"一方全部消灭"）**
- 时间到且佣兵存活 → Win（现状保留）

Warmup 保护：Warmup 期间佣兵不可被伤害（`TakeDamage` 屏蔽，Battle 开始放开）——否则玩家提前开火打死佣兵会搅乱感染链。

**修改 `MercAIController.cs`**：加 `public string BotId;`（扩展标识）+ 击杀/死亡计数字段（供战绩）。
**修改 `DawnIndustrialSceneBuilder.cs`**：创建 MatchController 后可用代码覆盖配置字段（留注释说明 Inspector/代码两个配置入口）。

### 第 3 步：Tab 战绩面板

- **FPS 模式判定**：`Assets/Scripts/Core/GameManager.cs` 加 `public string ActiveModeId => _activeGameplayMode?.ModeId;`（字段 L74、赋值 L262 已核实）——UI 只依赖 Core，不反向引用 FPS 命名空间。
- **修改 `Assets/Scripts/UI/UIManager.cs` L100-111**：`ActiveModeId == "FPS"` 时 Tab 走 **hold 按住显示**（FPS 惯例）：`GetKeyDown` 开、`GetKeyUp` 且 `_activePanel == scoreboard` 才关（防误关暂停菜单）；非 FPS 保持 JournalPanel 切换；DocumentPanel 守卫沿用。
- **新建 `Assets/Scripts/Gameplay/FPS/FpsScoreboardPanel.cs`**（UIPanel 子类，`PanelLayer.HUD` 不暂停；`OnPanelOpened` AutoBuildUI + `SetAsLastSibling()`；行 Text 预建、打开期间每帧刷新；纯代码构建，参考 `FpsHudPanel` 的 `CreateText` 范式）。
- **数据源**：MatchController 加只读战绩接口：
  - `struct ScoreRow { string name; int kills; int deaths; bool alive; bool isPlayer; }`
  - `public IReadOnlyList<ScoreRow> GetScoreboard()`（行 = 玩家 + 各 BOT）
- **击杀归属修正**（现在 bot 击杀记到玩家头上）：`IDamageable` 加 `bool IsDead { get; }`（FpsPlayerController L404 已有同名属性，另两个实现补齐）；`FireOnce` 打完检查目标 IsDead → `match.OnPlayerKill()`；`OnZombieKilled` 只移除+发事件不再 `_killCount++`；BOT 死亡在 `OnMercKilled` 记 deaths。

### 第 4 步：小地图（俯视相机 RT + HUD RawImage）

**新建 `Assets/Scripts/Gameplay/FPS/FpsMinimapRenderer.cs`**（拥有 Camera + RenderTexture）：
- 相机：`orthographic=true`、`orthographicSize=25`（视野 50m）、`rotation=Euler(90,0,0)` **固定朝北**（RT 几何稳定，朝向箭头在 UI 层转）、`clearFlags=SolidColor` 深灰、**不设 MainCamera tag、无 AudioListener**、`enabled=false` 手动 `Render()` 每 0.1s 一次（256×256 RT）。
- 位置每帧 `(player.x, bounds.max.y + 40, player.z)`。
- **僵尸不显示的解法（cullingMask 分层）**：
  - `ProjectSettings/TagManager.asset` layer 8（已核实空闲）命名 `MinimapHidden`。
  - `ZombieEnemy.Create` 里 `go.layer = 层索引`；`FpsPlayerController.BuildViewmodel` 的枪模同样设该层（否则枪悬在小地图中心）。
  - 相机 `cullingMask = ~(1 << 8)`。佣兵胶囊在 Default 层 → **RT 直接显示队友点，零 UI 成本**；玩家本体无 renderer 天然不入镜。

**修改 `Assets/Scripts/Gameplay/FPS/FpsHudPanel.cs`**（AutoBuildUI 范式）：
- `BuildMinimap()`：RawImage anchor/pivot `(1,1)`、`anchoredPosition(-20,-20)`、`sizeDelta 200×200`、`raycastTarget=false`。
- 面板打开时创建 Renderer 赋 `rawImage.texture`，关闭时释放（RT.Release + Destroy）——挂 HUD 面板生命周期，模式退出自动清理。
- 中心自己箭头：三角 Image，Update 读 `FpsPlayerController.Instance.transform.eulerAngles.y` 旋转。

### 第 5 步：子弹弹痕

**新建 `Assets/Scripts/Gameplay/FPS/BulletHolePool.cs`**：
- 单例、容量 64、预实例化、FIFO 指针覆盖最老、共享一个 Material。
- 贴图程序化生成：`Texture2D 128²` —— 中心高斯衰减暗圆 + 6~10 条随机裂纹射线 + 边缘噪点，`Apply()` 一次；shader `Unlit/Transparent` 深灰（Built-in 管线），零素材依赖。

**修改 `FpsPlayerController.FireOnce`（L282-316）**：
- 循环拆双轨：IDamageable 逻辑照旧；**另记 `bestSurface`（最近物理命中 point+normal，不因无 IDamageable 而 continue）** —— 这是"打什么都没效果"的根因修复。
- 射击后 `BulletHolePool.Spawn(point, normal)`：
  - `pos = point + normal * 0.015f`（防 z-fighting）
  - `rot = Quaternion.LookRotation(-normal) * Euler(0,0,Random(0,360))`（法线对齐 + 随机滚转）
  - `scale = Random(0.12, 0.18)`
- 近战不生成；命中动态体（僵尸/佣兵）生成短命弹痕（3s 协程销毁，防尸体下沉后浮空）。

## 相互依赖

- 战绩面板依赖第 2 步的 `GetScoreboard()` 与击杀归属修正 → 顺序 1→2→3。
- 小地图队友点依赖 BOT 已生成（第 2 步）。
- 小地图复用构建器计算的地图 `bounds` 来确定相机高度。
- 弹痕独立。

## 关键文件

| 操作 | 文件 |
|---|---|
| 新建 | `Assets/Scripts/Gameplay/FPS/FallGuard.cs`、`BulletHolePool.cs`、`FpsScoreboardPanel.cs`、`FpsMinimapRenderer.cs` |
| 修改 | `Assets/Scripts/Gameplay/FPS/BiochemicalMatchController.cs`（配置化+时序+胜负+战绩接口）、`FpsPlayerController.cs`（FireOnce 双轨+viewmodel 层）、`FpsHudPanel.cs`（小地图 UI）、`MercAIController.cs`（BotId+战绩）、`ZombieEnemy.cs`（layer）、`IDamageable.cs`（IsDead） |
| 修改 | `Assets/Scripts/UI/UIManager.cs`（Tab 分流）、`Assets/Scripts/Core/GameManager.cs`（ActiveModeId） |
| 修改 | `Assets/Stories/Dawn/Scripts/DawnIndustrialSceneBuilder.cs`（挡墙+FallGuard+配置覆盖）、`ProjectSettings/TagManager.asset`（layer 8 命名） |

## 验证

编译零报错后 Play《曙光》，按日志链 + 逐项手测：

1. **防掉落**：见[地图规范与导入指南](地图规范与导入指南.md) §0.4、§0.7。
2. **弹痕**：对墙/地面/箱子/僵尸各开几枪 → 每次命中点出现旋转随机的弹孔，斜面不穿插；连发 100+ 发无性能卡顿（池覆盖生效）；近战无弹痕。
3. **Tab**：FPS 模式按住 Tab → 战绩面板（玩家+BOT 的击杀/死亡/存活），松开关闭；ESC 暂停菜单正常；切回故事（非 FPS 模式）Tab 仍是线索笔记。
4. **小地图**：右上角 200×200 实拍小地图，显示地图轮廓 + 队友点 + 中心自己箭头随视角旋转；**僵尸/枪模不出现在小地图**；退出 FPS 模式 RT 释放无报错。
5. **BOT**：开局立即见佣兵生成（日志 `佣兵 AI 同伴已就位 ×N`）→ HUD 逐秒倒计时 20 → `母体出现` → 战斗中击杀僵尸 `fps_kill` 计数进战绩；杀光僵尸应判胜（`flag_dawn_win`）；`botProfileId`/`aiCount` 字段存在且可从构建器代码覆盖。

验收底线：对照 `Docs/地图规范与导入指南.md` 阶段五日志链，`✅ 构建完成 —— 玩家就位=True`、`跳过 ApplySpawnToPlayer` 必须仍在。

---

## 2026-12-09 增补（回合伤害门禁 / 伊卡洛斯拆分 / 再生手雷 / 疫苗弹 / 暴击飘字）

> 机制与数值的权威说明仍以《生化Z模式设计文档.md》§6.52~§6.54 为准。

### 1. 回合结束伤害门禁

- `BiochemicalMatchBase.DamageAllowed => _phase != Phase.End`（时间到/胜负已定后伤害无效，直到下一回合）。
- 拦截入口：`ZombieEnemy.TakeDamage`、`MercAIController.TakeDamage`、`FpsPlayerController.TakeDamage`、`FpsPlayerController.ShootOneRay`。
- 覆盖：人类射击/近战/爆炸/火焰/疫苗区域打僵尸，僵尸爪击/光环/孢子/践踏感染人类，全部在 `Phase.End` 后不结算（连击退与击杀经验也不结算）。

### 2. 伊卡洛斯拆分为两个通用技能

- `icarus` → **二段跳**（保留原 id，空中再跳一次）。
- `glide` → **滑翔**：下落时按住跳跃键，垂直缓降 `GlideFallSpeed=1.6m/s`，水平移速 `GlideSpeedMul=1.45`；不再要求二段跳资格。

### 3. 再生手雷（新人类被动）

- `regen_grenade`：持有期间每 15 秒 `AddThrowableAmmo(ThrowableKind.Frag, 1)`，手雷数量可无限叠加。
- `Phase.End` 停止累计；新回合玩家重建后手雷库存与 15s 计时一起重置（技能本身跨回合保留）。

### 4. 疫苗炸弹 → 疫苗弹

- 投掷物显示名改为**疫苗弹**（沿用 `SK_grenade_smoke` 烟雾弹模型）。
- 爆点生成 `BioZZone.Kind.Vaccine`：对僵尸持续少量伤害；疫苗雾内的玩家与佣兵持续回满弹夹；爆炸瞬间同时回满投掷者弹夹。
- `GrantCarriedThrowables`：跨回合恢复技能表后补发疫苗弹/闪光弹（旧版只在学会当下补 1 枚）。

### 5. 暴击伤害飘字

- `FpsDamagePopup.Spawn`：普通伤害直接不生成；仅暴击（爆头）飘字。
- 字号 76/0.052 → 96/0.064；颜色由橙红改为深红橙 `(0.82,0.12,0.04)`。

### 关键文件

| 操作 | 文件 |
|---|---|
| 修改 | `Assets/Scripts/Gameplay/FPS/BioZ/BiochemicalMatchBase.cs`（DamageAllowed） |
| 修改 | `Assets/Scripts/Gameplay/FPS/ZombieEnemy.cs`、`MercAIController.cs`、`FpsPlayerController.cs`（伤害门禁/滑翔/再生手雷/疫苗补发/弹夹回复） |
| 修改 | `Assets/Scripts/Gameplay/FPS/BioZ/BioZConfig.cs`、`BioZProgression.cs`（技能枚举与聚合器） |
| 修改 | `Assets/Scripts/Gameplay/FPS/BioZ/BioZZones.cs`（疫苗雾玩家回弹） |
| 修改 | `Assets/Scripts/Gameplay/FPS/WeaponBase.cs`（疫苗弹命名）、`FpsDamagePopup.cs`（仅暴击飘字） |

### 验证要点

1. 对局倒计时到 0 后继续射击僵尸 / 让僵尸挠人 → 血量与感染状态不再变化，HUD 正常显示回合结算。
2. 只学二段跳 → 可跳两下；只学滑翔 → 空中按住跳跃缓降且水平更快；两者都学可同时生效。
3. 学再生手雷后每 15 秒手雷 +1（HUD ×N 增长）；回合结束后新回合回到初始库存。
4. 学疫苗炸弹 → 4 号槽有“疫苗弹”；投出后绿雾持续伤僵尸，站在雾里弹夹回满；新回合仍有 1 枚。
5. 普通命中无数字；爆头出现更大、更深的深红橙暴击数字。

### 6. 僵尸重生 3s + 1s 出生保护（2026-12-09 追加）

- 枪械/爆炸击杀僵尸 → 3 秒后随机出生点重生（原逻辑即 3s，保持不变；近战刀杀仍为真死亡）。
- 重生落地即显示模型，并获得 1 秒出生保护：
  - `ZombieEnemy.Update` 提前返回：强制 Idle、停 NavMeshAgent，不追击/不攻击/不释放主动技能。
  - `ZombieEnemy.TakeDamage`、`AddKnockback`、`FpsPlayerController.ShootOneRay` 三处拦截：不吃伤害、不弹飘字、不结算击退/经验/击杀。
- 1 秒后自动恢复：可正常感染人类，也可正常被击伤。
- 生成队列新增 `PendingZombieSpawn.spawnInvuln`（普通生成=0，复活生成=1s），`BiochemicalMatchBase.ZombieRespawnInvuln` 控制时长。

### 7. 投掷伤害飘字 / 高速装填备弹 / 手雷增伤（2026-12-09 追加）

- **投掷武器伤害必显示**：`FpsDamagePopup.Spawn(worldPos, amount, crit, force)`；手雷爆炸、燃烧瓶火区、疫苗弹绿雾的 `TakeDamage` 传 `showDamagePopup: true`，不论暴击都弹金色伤害数字；普通枪械仍不显示、暴击仍为大号深红橙。
- **高速装填不耗弹 BUG**：`WeaponBase.ConsumeShot` 在 `InfiniteMagazine` 且无 `InfiniteReserve` 时每发扣 1 备弹；`CanShoot` 在备弹为 0 时禁止开火。只有「备弹补充」满 100% 才真正不消耗。
- **手雷增伤**：`BioZConfig.FragDamage 120→800`，新增 `FragEdgeDamageMul=0.6`（边缘 480），`FpsPlayerController` 爆炸结算改用配置常量，中心/边缘伤害均大幅提高。

验证：手雷炸僵尸出现 480~800 的金色伤害数字；高速填装满级后 HUD 备弹随开火逐发减少、归零后无法开火；补满「备弹补充」后显示“无限”且不再减少。

### 8. 士气 HUD / 僵尸 G 技能 HUD（2026-12-09 追加）

- **士气确实存在**：`BiochemicalMatchBase.MoraleBonusMul`（每少 1 名人类 +10%，无上限），玩家射击与佣兵伤害都乘该倍率。
- **士气 HUD**：顶部比分板下方常驻显示“士气 110% · 伤害 ×1.10”，≥110% 时橙红高亮，方便直接看到增伤数值。
- **僵尸 G 技能 HUD**：左下 HP 上方新增技能图标块（`FpsHudPanel.BuildZombieGSkillBlock/UpdateZombieGSkillHud`）：
  - 就绪：金色图标显示 `G` + 技能名（进化级/母体=狂暴疾行，终结者=钢铁壁垒）。
  - 冷却：灰色图标显示剩余整秒，状态文字“冷却中”。
  - 生效：绿色图标显示增益剩余整秒，状态文字“生效中”。
  - 普通级僵尸（无 G 技能）与人类形态自动隐藏。

验证：人类形态看不到 G 技能块；感染成进化级/母体后左下出现“狂暴疾行 G”，按 G 后图标变灰并逐秒倒数 15→0，生效 5 秒内变绿倒数；击杀人类使士气 >100% 时顶部文字变为橙红并显示对应伤害倍率。

### 9. 佣兵动作扩展：开枪 / 换弹 / 下蹲 / 跳跃（2026-12-31 追加）

> 模型解析、回退掩码、状态名契约与验证方法见 `Docs/模型规范及导入指南.md` §4，本节只记改动与验收。

- **多混合动画解析**：`DawnMdlReader.TryGetAnimatedValue` 增加 `blend` 参数。`numblends > 1` 的序列在 `animindex` 处连续存放 `numblends` 份「每骨骼 12 字节偏移表」，第 k 份基址 = `animindex + k * numbones * 12`，表内偏移相对本表基址。`ref_shoot_*` 等 9 blend 是瞄准朝向采样，取 **blend 4（正前方）**。
- **分部位回退**：`ComputeFramePose` / `CreateClip` 增加 `blend`、`forceFallbackMask`（`FallbackArms=1`、`FallbackLegs=2`、`FallbackRoot=4`）。
  - `Walk` / `Jump` 手臂强制取 `idle1`（HD 模型的 walk 手臂通道≈0，即 rest T-pose，不是缺通道）；
  - `ref_*` / `crouch_shoot` / `crouch_reload` 的腿 + 根骨强制取 `idle1` / `crouch_idle`（否则换弹片段腿抽筋、根骨高度不一致）。
- **Arch 状态机扩展**（`Person-Loco.controller`，默认 `Idle`，保留 `Walk` 浮点参数）：新增 `CrouchIdle`（`crouch_idle`）、`CrouchWalk`（`crouchrun`）、`Shoot`（`ref_shoot_ak47` blend 4）、`Reload`（`ref_reload_ak47`）、`CrouchShoot`、`CrouchReload`；原 `Idle / Walk / Jump` 保留。各片段裁切参数见指南 §4.3。
- **MercAIController 动作驱动**：
  - 开枪：`FireAt` 中 `ConsumeShot()` 后写 `_shotSerial++`、`_shotAnimUntil = Time.time + 0.17f`；`UpdateBodyAnimation` 在窗口内切 `Shoot` / `CrouchShoot`（每次新射击重置片段）。
  - 换弹：`ActiveGun.IsReloading` 时切 `Reload` / `CrouchReload`，`_anim.speed = clamp(3 / ReloadTime, 0.8, 2.2)` 对齐换弹计时；移动中让位给 `Walk` / `CrouchWalk`。
  - 下蹲：目标可见且（正在换弹 或 当前静止）→ 蹲姿（`_crouchHoldUntil` 滞回 1.1s），一旦移动立即解除；蹲姿待机/行走用 `CrouchIdle` / `CrouchWalk`。
  - 跳跃：沿用 `BeginHop` 的 `Jump`，新增 `_anim.speed = 2f`（2.0s 片段压缩覆盖 0.45s 起跳）；落地由 `UpdateHop` 清 `_animState` 自动切回。
  - 所有状态切换前 `HasState` 校验，老预制体回退 `Idle` / `Walk`。

| 修改 | 文件 |
|---|---|
| 多混合读取 + blend 参数 | `Assets/Editor/DawnMdlReader.cs` |
| 回退掩码 / 9 个佣兵片段 / 控制器 | `Assets/Editor/DawnMdlImporter.cs`（BuildPerson） |
| 佣兵状态驱动 | `Assets/Scripts/Gameplay/FPS/MercAIController.cs`（UpdateBodyAnimation / BeginHop / FireAt） |
| 生成资源 | `Assets/Resources/dawn/Characters/{Arch.prefab,Person-Loco.controller}`、`Assets/Stories/Dawn/Art/Models/Arch/Animations/*.anim` |

### 验证要点

1. 离线姿态图（Temp/poses）：Idle 持枪站姿；Walk 迈步且双臂持枪（非 T-pose）；CrouchIdle / CrouchWalk 屈膝降低；Reload / CrouchReload 在 0.6s 处低头看枪、左手下探；Jump 0.2s 蓄力、0.9s 腾空收腿。
2. 骨架数值：CrouchReload 骨盆高度与 CrouchIdle 一致（≈ -0.83）、脚部一致（≈ -0.39）；Shoot 头/手较 Idle 前倾抬枪。
3. 实机（在佣兵旁用 `SpawnZombieAt` 生成僵尸 16~20s）：Animator 状态覆盖 `Shoot / CrouchShoot / CrouchIdle / CrouchWalk / CrouchReload / Jump / Walk / Idle`；实机截图可见佣兵瞄准开火、下蹲持枪。
4. Console 0 error / 0 exception。
