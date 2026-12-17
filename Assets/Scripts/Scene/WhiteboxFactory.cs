/**
 * WhiteboxFactory.cs
 * ------------------------------------------------------
 * 白模工厂 —— 基础框架的"资源复用层"
 *
 * 对应架构文档：Docs/通用/故事包架构规范.md 第二节
 * "基础资源只在 Assets/Base 维护一份，故事通过基础框架的生成接口复用"
 *
 * 所有故事包的场景生成器（如 NightShiftSceneBuilder）都从这里拿：
 *   - 管线自适应材质（避免玫红色）
 *   - 玩家生成（CharacterController + 相机 + 输入绑定 —— 与 Demo 同款配置）
 *   - 交互触发区（SphereCollider + SceneTriggerable）
 *   - 基础几何体（箱子/平面）
 *
 * 为什么用静态工厂而不是预制体：
 *   1. 白模阶段零美术资源，代码生成最快
 *   2. 所有故事共享同一套生成逻辑，改一处全部生效
 *   3. 未来接入美术资源时，只需把工厂内部实现换成 Prefab 加载，故事代码不用动
 */

using UnityEngine;
using Dawn.Scene;
using Dawn.Player;
using Dawn.Core;

namespace Dawn.Scene
{
    public static class WhiteboxFactory
    {
        // ================================================================
        // 材质 —— 管线自适应（修复玫红色问题）
        // ================================================================

        /// <summary>
        /// 创建管线自适应的纯色材质
        /// URP 激活 → URP/Lit；内置管线 → Standard。两种情况都不会玫红
        /// </summary>
        public static Material MakeMaterial(Color color)
        {
            bool urpActive = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            Shader shader = Shader.Find(urpActive ? "Universal Render Pipeline/Lit" : "Standard");
            var mat = new Material(shader);
            mat.color = color;
            // 团结引擎的 Shader 类没有 HasProperty，用 Material.HasProperty
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", 0.1f);
            return mat;
        }

        /// <summary>
        /// 创建自发光材质 —— 屏幕画面/手机光/走廊灯条用（不受环境光照影响，恐怖氛围的核心）
        /// </summary>
        public static Material MakeEmissiveMaterial(Color color, float intensity = 1.5f)
        {
            var mat = MakeMaterial(color);
            // 两种管线都优先尝试 _EmissionColor（URP/Lit 和 Standard 都有）
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * intensity);
            }
            return mat;
        }

        // ================================================================
        // 基础几何体
        // ================================================================

        /// <summary>
        /// 创建基础几何体并设为指定颜色 —— 场景白模的砖块
        /// parent 传场景容器 GameObject（内部转 Transform）
        /// </summary>
        public static GameObject CreateBox(GameObject parent, string name, PrimitiveType type,
            Vector3 localPos, Vector3 scale, Color color, bool emissive = false, float emissiveIntensity = 1.5f)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.material = emissive
                    ? MakeEmissiveMaterial(color, emissiveIntensity)
                    : MakeMaterial(color);
            }
            return go;
        }

        /// <summary>
        /// 创建基础几何体并套用现成材质 —— 美术升级后的房间壳/墙裙/装饰件用。
        /// 材质缺失（null）时回退到 color 纯色，保持白模可用。
        /// </summary>
        public static GameObject CreateBox(GameObject parent, string name, PrimitiveType type,
            Vector3 localPos, Vector3 scale, Material material, Color fallbackColor)
        {
            // 【2026-12-05 内存优化】旧实现先走 color 版（内部 new Material 并赋给
            // renderer.material），再用 sharedMaterial 覆盖 —— 临时材质变成无引用泄漏。
            // 这里直接建几何并按需赋材质：有现成材质就共享，没有才新建 fallback。
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<Renderer>();
            if (renderer != null)
                renderer.sharedMaterial = material != null ? material : MakeMaterial(fallbackColor);
            return go;
        }

        /// <summary>
        /// 创建基础几何体并套用现成材质 + 初始旋转（圆柱横放做窗帘杆/门把等）
        /// </summary>
        public static GameObject CreateBox(GameObject parent, string name, PrimitiveType type,
            Vector3 localPos, Vector3 scale, Vector3 localEuler, Material material, Color fallbackColor)
        {
            var go = CreateBox(parent, name, type, localPos, scale, material, fallbackColor);
            go.transform.localRotation = Quaternion.Euler(localEuler);
            return go;
        }

        // ================================================================
        // 触发区 —— 玩家走近 + 按 E 触发剧情
        // ================================================================

        /// <summary>
        /// 创建交互触发区 —— 默认 OnInteract（走近 + 按 E 触发，配合 "[E]" 提示文字）。
        /// 先加 Collider 再加 SceneTriggerable（AddComponent 立即执行 Awake，
        /// SceneTriggerable.Awake 里要 GetComponent<Collider>，顺序反了会空引用）
        /// </summary>
        public static GameObject CreateTriggerZone(GameObject parent, string triggerId,
            string hintText, Vector3 localPos, float radius = 2.0f,
            SceneTriggerable.TriggerType triggerType = SceneTriggerable.TriggerType.OnInteract,
            bool autoActivate = false, string flavorText = null)
        {
            var go = new GameObject($"Trigger_{triggerId}");
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = localPos;

            var collider = go.AddComponent<SphereCollider>();
            collider.isTrigger = true;
            collider.radius = radius;

            var trigger = go.AddComponent<SceneTriggerable>();
            trigger.triggerId = triggerId;
            trigger.hintText = hintText;
            trigger.triggerType = triggerType;
            trigger.autoActivate = autoActivate;
            trigger.flavorText = flavorText;
            trigger.oneShot = string.IsNullOrEmpty(flavorText);   // 探索互动可重复触发

            return go;
        }

        // ================================================================
        // 可收集证物 —— 自由探索解谜的核心交互物
        // ================================================================

        /// <summary>
        /// 创建可收集证物 —— 玩家面对它按 E 弹出纸张弹窗阅读，
        /// 关闭后写入 StoryFlags 并进 JournalPanel 笔记。
        ///
        /// 结构复用 CreateTriggerZone 的模式：SphereCollider（可被 Raycast 命中）
        /// + IInteractable 组件（PlayerInteractor 准星检测）。
        /// </summary>
        /// <param name="evidenceId">证物唯一 ID —— 对应 story.json evidences[].id</param>
        /// <param name="flagId">拾取后设置的 flag —— GoalNode/requireFlags 判断依据</param>
        public static GameObject CreateEvidencePickup(GameObject parent, string evidenceId,
            string title, string body, string flagId, Vector3 localPos, float radius = 1.6f)
        {
            var go = new GameObject($"Evidence_{evidenceId}");
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = localPos;

            // SphereCollider 作为"可交互体积" —— 视线 Raycast 命中它才算面对。
            // 必须是触发器（isTrigger=true）：实心碰撞体会变成直径 3.2m 的隐形墙
            // 挡死玩家移动（玩家甚至可能出生在球体内被持续推挤）。
            // Raycast/OverlapSphere 默认 queriesHitTriggers=true，触发器照样能被
            // 准星检测命中，交互功能不受影响（PlayerInteractor 已显式声明 Collide）。
            var collider = go.AddComponent<SphereCollider>();
            collider.isTrigger = true;
            collider.radius = radius;

            var pickup = go.AddComponent<EvidencePickup>();
            pickup.evidenceId = evidenceId;
            pickup.title = title;
            pickup.body = body;
            pickup.flagId = flagId;

            return go;
        }

        // ================================================================
        // 玩家 —— CharacterController + 相机 + 输入（与 Demo 同款）
        // ================================================================

        /// <summary>
        /// 在指定位置生成玩家 —— 完整配置：CharacterController + 占位模型 +
        /// 相机 + PlayerInput + PlayerController + PlayerInteractor
        ///
        /// 注意顺序：相机必须在 AddComponent<PlayerController> 之前创建，
        /// PlayerController.Awake 里 _mainCamera = Camera.main，相机后建会拿到 null
        /// </summary>
        public static GameObject CreatePlayer(GameObject parent, Vector3 spawnPos, float lookYaw = 0f)
        {
            // 已有玩家就跳过（场景切换后相机已销毁，必须重建）
            var existing = GameObject.FindWithTag("Player");

            // 1. 相机 —— 复用场景里已有的 Main Camera（Boot 场景自带一台 fallback），
            //    只在完全不存在时才新建。
            //    关键：如果新建而不复用，会出现两台 depth=0 的相机同时渲染，
            //    Boot 相机画的是空场景天空盒，会把程序化场景画面整个覆盖掉，
            //    表现为"进入故事后看到默认空场景、无任何报错"。
            Camera cam;
            GameObject camGo;
            bool camReused = Camera.main != null;
            if (camReused)
            {
                camGo = Camera.main.gameObject;
                cam = Camera.main;
            }
            else
            {
                camGo = new GameObject("MainCamera");
                camGo.tag = "MainCamera";
                cam = camGo.AddComponent<Camera>();
            }
            // 相机留在场景根部（不挂进 parent 容器）——容器销毁后下个场景还能继续复用
            camGo.transform.SetParent(null);
            // 统一渲染配置：纯色深色背景（恐怖氛围），60 度视场
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.02f, 0.04f);
            cam.fieldOfView = 60f;
            cam.depth = 0f;
            if (camGo.GetComponent<AudioListener>() == null)
                camGo.AddComponent<AudioListener>();
            Debug.Log($"[WhiteboxFactory] 玩家相机就位 pos={camGo.transform.position}（复用={camReused}）");

            // 2. 玩家本体
            var player = new GameObject("Player");
            player.tag = "Player";
            player.transform.SetParent(parent.transform, false);
            player.transform.position = spawnPos;
            player.transform.rotation = Quaternion.Euler(0, lookYaw, 0);

            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0, 0.9f, 0);

            // 占位模型（第一人称看不到自己 —— PlayerController 会隐藏）
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(player.transform, false);
            body.transform.localPosition = new Vector3(0, 0.9f, 0);
            body.transform.localScale = new Vector3(0.8f, 0.9f, 0.8f);
            var bodyMr = body.GetComponent<Renderer>();
            if (bodyMr != null) bodyMr.material = MakeMaterial(new Color(0.35f, 0.35f, 0.4f));

            // 头部锚点（第一人称相机位置）
            var head = new GameObject("HeadAnchor");
            head.transform.SetParent(player.transform, false);
            head.transform.localPosition = new Vector3(0, 1.65f, 0);

            // 相机枢轴（第三人称跟随）
            var pivot = new GameObject("CameraPivot");
            pivot.transform.SetParent(player.transform, false);
            pivot.transform.localPosition = new Vector3(0, 1.2f, 0);

            // PlayerInput —— 从 Resources 加载输入资产
            var playerInput = player.AddComponent<UnityEngine.InputSystem.PlayerInput>();
            var inputAsset = Resources.Load<UnityEngine.InputSystem.InputActionAsset>("Input/PlayerInputActions");
            if (inputAsset != null)
            {
                playerInput.actions = inputAsset;
                playerInput.defaultActionMap = "Player";
            }
            else
            {
                Debug.LogWarning("[WhiteboxFactory] Resources/Input/PlayerInputActions 未找到 —— PlayerController 内置默认输入方案兜底");
            }

            // PlayerController —— 移除旧实例的静态单例残留由其 Awake 自行覆盖
            if (existing != null) Object.Destroy(existing);
            var pc = player.AddComponent<PlayerController>();
            pc.thirdPersonDistance = 4.5f;

            // 交互器
            player.AddComponent<PlayerInteractor>();

            // 相机初始位 —— 按默认视角模式放置：
            //   第一人称 = 头部位置（室内小房间不会穿墙）
            //   第三人称 = 身后 4.5m + 2m 高（大房间用；小房间会穿墙，玩家转视角后由
            //              PlayerController 逐帧接管，这里是第一帧的兜底）
            bool firstPerson = GameConfig.Instance.defaultViewMode == ViewMode.FirstPerson;
            camGo.transform.position = firstPerson
                ? spawnPos + new Vector3(0, 1.65f, 0)
                : spawnPos + new Vector3(0, 2f, 4.5f);
            camGo.transform.rotation = Quaternion.Euler(8f, lookYaw, 0);

            return player;
        }

        // ================================================================
        // NPC —— 无脸人形（恐怖故事标配占位）
        // ================================================================

        /// <summary>
        /// 创建无脸 NPC —— 身体胶囊 + 光滑白脸（没有任何五官面片）
        /// 恐怖感来源：人形轮廓 + 完全空白的脸
        /// </summary>
        public static GameObject CreateFacelessNPC(GameObject parent, Vector3 localPos,
            Color bodyColor, string name = "FacelessNPC")
        {
            var npc = new GameObject(name);
            npc.transform.SetParent(parent.transform, false);
            npc.transform.position = localPos;

            // 身体 —— 消瘦比例（比玩家模型瘦长）
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(npc.transform, false);
            body.transform.localPosition = new Vector3(0, 0.85f, 0);
            body.transform.localScale = new Vector3(0.55f, 0.85f, 0.55f);
            var bodyMr = body.GetComponent<Renderer>();
            if (bodyMr != null) bodyMr.material = MakeMaterial(bodyColor);

            // 头部 —— 球体
            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Head";
            head.transform.SetParent(npc.transform, false);
            head.transform.localPosition = new Vector3(0, 1.62f, 0);
            head.transform.localScale = new Vector3(0.42f, 0.46f, 0.42f);
            var headMr = head.GetComponent<Renderer>();
            // 关键：脸 = 头部本身，惨白色 + 高平滑 —— 无五官，空白即恐怖
            if (headMr != null) headMr.material = MakeMaterial(new Color(0.92f, 0.92f, 0.88f));

            return npc;
        }
    }
}
