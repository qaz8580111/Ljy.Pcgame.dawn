using UnityEngine;

namespace Dawn.Core
{
	[CreateAssetMenu(fileName = "GameConfig", menuName = "曙光/Game Config")]
	public class GameConfig : ScriptableObject
	{
		[Header("路径配置")]
		[Tooltip("小说 JSON 数据存放路径（相对于 Resources/ 或 StreamingAssets/）")]
		public string novelsFolder = "Novels";

		[Tooltip("默认入口小说 ID —— 没有选择时加载这一本")]
		public string defaultNovelId = "demo_story";

		[Header("视角设置")]
		[Tooltip("游戏开始时默认视角")]
		public ViewMode defaultViewMode;

		[Tooltip("是否允许玩家按 V 键切换第一/第三人称")]
		public bool allowViewSwitch = true;

		[Header("叙事设置")]
		[Tooltip("对话文字打字速度（字符/秒）")]
		public float dialogueTypingSpeed = 30f;

		[Tooltip("旁白文字打字速度（字符/秒）")]
		public float narrationTypingSpeed = 20f;

		[Tooltip("按交互键自动跳过打字直接显示完整文字")]
		public bool allowSkipTyping = true;

		[Header("交互设置")]
		[Tooltip("玩家可交互的最大距离")]
		public float interactDistance = 3f;

		[Tooltip("交互检测使用的 Layer —— 只有在这个 Layer 上的物体才能被交互")]
		public LayerMask interactLayer = -1;

		private static GameConfig _instance;

		public static GameConfig Instance
		{
			get
			{
				if (_instance == null)
				{
					_instance = Resources.Load<GameConfig>("GameConfig");
					if (_instance == null)
					{
						_instance = ScriptableObject.CreateInstance<GameConfig>();
						Debug.Log("[GameConfig] Resources/GameConfig 不存在 —— 使用运行时默认配置（正常 fallback）");
					}
				}
				return _instance;
			}
		}
	}
}
