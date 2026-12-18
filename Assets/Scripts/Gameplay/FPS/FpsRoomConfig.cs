/**
 * FpsRoomConfig.cs
 * ------------------------------------------------------
 * 【2026-11】FPS 房间配置（单机版，无联网）
 *
 * 房间界面（FpsRoomPanel）选择的对局参数，静态暂存；
 * 场景构建器（DawnIndustrialSceneBuilder）在 Setup 之后、StartMatch 之前读到并应用。
 *
 * 扩展方式：
 *   · 新增地图 → Maps 数组加一项 + 注册对应程序化场景构建器
 *   · 新增模式 → Modes 加一项（当前只有生化Z）
 */

namespace Dawn.Gameplay.FPS
{
    public static class FpsRoomConfig
    {
        public struct MapOption
        {
            public string sceneId;
            public string name;

            public MapOption(string id, string n) { sceneId = id; name = n; }
        }

        public const string DustSceneId = "Dawn_Dust";
        private const int DefaultMapIndex = 0;

        public static readonly MapOption[] Maps =
        {
            new MapOption(DustSceneId, "沙漠"),
            new MapOption("cf_area13", "13号地区"),
            new MapOption("cs_assault_1337", "72街仓库"),
            new MapOption("cs_italy", "意大利小镇"),
        };

        /// <summary>按实际加载的场景 ID 查询显示名；未配置的场景沿用原名。</summary>
        public static string GetMapDisplayName(string sceneId)
        {
            foreach (var map in Maps)
            {
                if (map.sceneId == sceneId) return map.name;
            }
            return sceneId;
        }

        public static bool IsCompetitiveMode(string mode) => mode == BiochemicalMatchBase.ModeCompetitive;

        public static string GoldSrcScenePath(string sceneId)
            => $"Assets/Stories/Dawn/Maps/GoldSrc/{sceneId}/{sceneId}.unity";

        public static bool IsMapAvailable(string sceneId)
            => sceneId == DustSceneId || UnityEngine.SceneManagement.SceneUtility.GetBuildIndexByScenePath(GoldSrcScenePath(sceneId)) >= 0;

        /// <summary>仅列出当前构建包含的地图；本地导入的地图不会随源码分发。</summary>
        public static int[] AllowedMapIndices(string mode)
        {
            var indices = new System.Collections.Generic.List<int>(Maps.Length);
            for (int i = 0; i < Maps.Length; i++)
            {
                if (IsMapAvailable(Maps[i].sceneId)) indices.Add(i);
            }
            return indices.ToArray();
        }

        public static string[] AllowedMapNames(string mode)
        {
            int[] indices = AllowedMapIndices(mode);
            var names = new string[indices.Length];
            for (int i = 0; i < indices.Length; i++) names[i] = Maps[indices[i]].name;
            return names;
        }

        /// <summary>当前地图在当前模式允许列表中的序号（下拉框显示用）。</summary>
        public static int CurrentAllowedMapSlot
        {
            get
            {
                int[] indices = AllowedMapIndices(CurrentMode);
                int current = CurrentMapIndex;
                for (int i = 0; i < indices.Length; i++)
                    if (indices[i] == current) return i;
                return 0;
            }
        }

        /// <summary>下拉框选中“过滤后的序号”时写回全局 MapIndex。</summary>
        public static void SelectAllowedMap(string mode, int filteredIndex)
        {
            int[] indices = AllowedMapIndices(mode);
            if (indices.Length == 0) { MapIndex = 0; return; }
            MapIndex = indices[ClampIdx(filteredIndex, indices.Length)];
        }

        /// <summary>切换模式后把地图选择纠正到该模式允许的范围内。</summary>
        public static void NormalizeMapSelectionForMode()
        {
            MapIndex = CurrentMapIndex;
        }

        private static int CurrentMapIndex
        {
            get
            {
                if (MapIndex < 0 || MapIndex >= Maps.Length || !IsMapAvailable(Maps[MapIndex].sceneId)) return DefaultMapIndex;
                return MapIndex;
            }
        }

        /// <summary>
        /// 地图选择消费入口 —— StoryManager 发布场景请求前调用：
        /// 《曙光》FPS 故事的场景名由房间界面选的地图覆盖（故事 json 里只写默认图）。
        /// 只覆盖 Dawn_* 前缀（= FPS 生化模式专属场景），冒险模式场景名不受影响。
        /// </summary>
        public static string ResolveSceneOverride(string configuredScene)
        {
            if (string.IsNullOrEmpty(configuredScene) || !configuredScene.StartsWith("Dawn_"))
                return null;
            return CurrentMap.sceneId;
        }

        /// <summary>可选模式（2026-12-16 新增竞技模式）—— 与 BiochemicalMatchBase 静态工厂对账</summary>
        public static readonly string[] Modes =
        {
            BiochemicalMatchBase.ModeBioZ,
            BiochemicalMatchBase.ModeTerminator,
            BiochemicalMatchBase.ModeCompetitive,
        };

        /// <summary>赛制：先赢满多少回合夺冠</summary>
        public static readonly int[] RoundChoices = { 7, 9, 11, 13, 17 };

        /// <summary>每回合时间（秒）</summary>
        public static readonly float[] BattleChoices = { 120f, 180f, 240f, 300f };

        /// <summary>感染倒计时/热身（秒）</summary>
        public static readonly float[] WarmupChoices = { 10f, 20f, 30f, 45f };

        /// <summary>BOT 数量档位（不含玩家）</summary>
        public static readonly int[] BotChoices = { 4, 8, 12, 16, 20, 24 };

        /// <summary>难度：id 传给 BotProfile.Get（default 会回落 Veteran）</summary>
        public static readonly string[] ProfileIds = { "dawn_rookie", "default", "dawn_elite" };
        public static readonly string[] ProfileNames = { "简单", "普通", "困难" };

        // ---- 当前选择（房间界面写入；默认值保持与原体验一致）----
        public static int MapIndex = DefaultMapIndex;
        public static int ModeIndex = 0;
        public static int RoundIndex = 1;    // 9 回合
        public static int BattleIndex = 1;   // 180 秒
        public static int WarmupIndex = 1;   // 20 秒
        public static int BotIndex = 3;      // 16 个
        public static int ProfileIndex = 1;  // 普通
        public static bool AddBots = true;
        public static bool FactionRandom = false;   // false=人类；true=随机（当前仍以人类开局）

        // ---- 规范化读取 ----
        public static MapOption CurrentMap => Maps[CurrentMapIndex];
        public static string CurrentMode => Modes[ClampIdx(ModeIndex, Modes.Length)];
        public static int Rounds => RoundChoices[ClampIdx(RoundIndex, RoundChoices.Length)];
        public static float BattleDuration => BattleChoices[ClampIdx(BattleIndex, BattleChoices.Length)];
        public static float WarmupDuration => WarmupChoices[ClampIdx(WarmupIndex, WarmupChoices.Length)];
        public static string ProfileId => ProfileIds[ClampIdx(ProfileIndex, ProfileIds.Length)];
        public static string ProfileName => ProfileNames[ClampIdx(ProfileIndex, ProfileNames.Length)];
        public static int BotCount => AddBots ? BotChoices[ClampIdx(BotIndex, BotChoices.Length)] : 0;

        /// <summary>实际 AI 佣兵数（0 = 不添加 BOT，只有玩家）</summary>
        public static int AiCount => BotCount;

        /// <summary>母体数量：约 BOT 数的 1/8，最多 4；无 BOT 时为 0</summary>
        public static int MotherCount => AddBots ? UnityEngine.Mathf.Clamp((BotCount + 4) / 8, 1, 4) : 0;

        public static int ClampIdx(int i, int len) => len <= 0 ? 0 : UnityEngine.Mathf.Clamp(i, 0, len - 1);
    }
}
