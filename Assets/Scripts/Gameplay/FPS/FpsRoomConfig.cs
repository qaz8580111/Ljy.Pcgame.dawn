using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dawn.Gameplay.FPS
{
	public static class FpsRoomConfig
	{
		public struct MapOption
		{
			public string sceneId;

			public string name;

			public MapOption(string id, string n)
			{
				sceneId = id;
				name = n;
			}
		}

		public const string DustSceneId = "Dawn_Dust";

		private const int DefaultMapIndex = 0;

		public static readonly MapOption[] Maps = new MapOption[4]
		{
			new MapOption("Dawn_Dust", "沙漠"),
			new MapOption("cf_area13", "13号地区"),
			new MapOption("cs_assault_1337", "72街仓库"),
			new MapOption("cs_italy", "意大利小镇")
		};

		public static readonly string[] Modes = new string[3] { "生化Z", "终结者模式", "竞技模式" };

		public static readonly int[] RoundChoices = new int[5] { 7, 9, 11, 13, 17 };

		public static readonly float[] BattleChoices = new float[4] { 120f, 180f, 240f, 300f };

		public static readonly float[] WarmupChoices = new float[4] { 10f, 20f, 30f, 45f };

		public static readonly int[] BotChoices = new int[6] { 4, 8, 12, 16, 20, 24 };

		public static readonly string[] ProfileIds = new string[3] { "dawn_rookie", "default", "dawn_elite" };

		public static readonly string[] ProfileNames = new string[3] { "简单", "普通", "困难" };

		public static int MapIndex = 0;

		public static int ModeIndex = 0;

		public static int RoundIndex = 1;

		public static int BattleIndex = 1;

		public static int WarmupIndex = 1;

		public static int BotIndex = 3;

		public static int ProfileIndex = 1;

		public static bool AddBots = true;

		public static bool FactionRandom = false;

		public static int CurrentAllowedMapSlot
		{
			get
			{
				int[] array = AllowedMapIndices(CurrentMode);
				int currentMapIndex = CurrentMapIndex;
				for (int i = 0; i < array.Length; i++)
				{
					if (array[i] == currentMapIndex)
					{
						return i;
					}
				}
				return 0;
			}
		}

		private static int CurrentMapIndex
		{
			get
			{
				if (MapIndex < 0 || MapIndex >= Maps.Length || !IsMapAvailable(Maps[MapIndex].sceneId))
				{
					return 0;
				}
				return MapIndex;
			}
		}

		public static MapOption CurrentMap => Maps[CurrentMapIndex];

		public static string CurrentMode => Modes[ClampIdx(ModeIndex, Modes.Length)];

		public static int Rounds => RoundChoices[ClampIdx(RoundIndex, RoundChoices.Length)];

		public static float BattleDuration => BattleChoices[ClampIdx(BattleIndex, BattleChoices.Length)];

		public static float WarmupDuration => WarmupChoices[ClampIdx(WarmupIndex, WarmupChoices.Length)];

		public static string ProfileId => ProfileIds[ClampIdx(ProfileIndex, ProfileIds.Length)];

		public static string ProfileName => ProfileNames[ClampIdx(ProfileIndex, ProfileNames.Length)];

		public static int BotCount
		{
			get
			{
				if (!AddBots)
				{
					return 0;
				}
				return BotChoices[ClampIdx(BotIndex, BotChoices.Length)];
			}
		}

		public static int AiCount
		{
			get
			{
				if (!AddBots)
				{
					return 0;
				}
				return Mathf.Max(0, BotCount - 1);
			}
		}

		public static int MotherCount
		{
			get
			{
				if (!AddBots)
				{
					return 0;
				}
				return Mathf.Clamp((AiCount + 4) / 8, 1, 4);
			}
		}

		public static string GetMapDisplayName(string sceneId)
		{
			MapOption[] maps = Maps;
			for (int i = 0; i < maps.Length; i++)
			{
				MapOption mapOption = maps[i];
				if (mapOption.sceneId == sceneId)
				{
					return mapOption.name;
				}
			}
			return sceneId;
		}

		public static bool IsCompetitiveMode(string mode)
		{
			return mode == "竞技模式";
		}

		public static string GoldSrcScenePath(string sceneId)
		{
			return "Assets/Stories/Dawn/Maps/GoldSrc/" + sceneId + "/" + sceneId + ".unity";
		}

		public static bool IsMapAvailable(string sceneId)
		{
			if (!(sceneId == "Dawn_Dust"))
			{
				return SceneUtility.GetBuildIndexByScenePath(GoldSrcScenePath(sceneId)) >= 0;
			}
			return true;
		}

		public static int[] AllowedMapIndices(string mode)
		{
			List<int> list = new List<int>(Maps.Length);
			for (int i = 0; i < Maps.Length; i++)
			{
				if (IsMapAvailable(Maps[i].sceneId))
				{
					list.Add(i);
				}
			}
			return list.ToArray();
		}

		public static string[] AllowedMapNames(string mode)
		{
			int[] array = AllowedMapIndices(mode);
			string[] array2 = new string[array.Length];
			for (int i = 0; i < array.Length; i++)
			{
				array2[i] = Maps[array[i]].name;
			}
			return array2;
		}

		public static void SelectAllowedMap(string mode, int filteredIndex)
		{
			int[] array = AllowedMapIndices(mode);
			if (array.Length == 0)
			{
				MapIndex = 0;
			}
			else
			{
				MapIndex = array[ClampIdx(filteredIndex, array.Length)];
			}
		}

		public static void NormalizeMapSelectionForMode()
		{
			MapIndex = CurrentMapIndex;
		}

		public static string ResolveSceneOverride(string configuredScene)
		{
			if (string.IsNullOrEmpty(configuredScene) || !configuredScene.StartsWith("Dawn_"))
			{
				return null;
			}
			return CurrentMap.sceneId;
		}

		public static int ClampIdx(int i, int len)
		{
			if (len > 0)
			{
				return Mathf.Clamp(i, 0, len - 1);
			}
			return 0;
		}
	}
}
