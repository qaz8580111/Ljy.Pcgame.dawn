using Dawn.Core;
using UnityEngine;

namespace Dawn.Scene
{
	public class SceneBootstrap : MonoBehaviour
	{
		[Tooltip("场景可选名称 —— 留空则用 GameObject 名")]
		public string sceneId;

		[Tooltip("进入场景时显示的过场旁白 —— 留空不显示")]
		public string entryNarration;

		[Tooltip("旁白显示时长（秒）")]
		public float narrationDuration = 2f;

		public void InitializeScene()
		{
			if (!string.IsNullOrEmpty(entryNarration))
			{
				EventBus.Publish(new OnNarrationEvent
				{
					text = entryNarration,
					duration = narrationDuration,
					isClosing = false
				});
			}
			SceneTriggerable[] array = Object.FindObjectsOfType<SceneTriggerable>();
			SceneTriggerable[] array2 = array;
			for (int i = 0; i < array2.Length; i++)
			{
				array2[i].Activate();
			}
			Debug.Log($"[SceneBootstrap] 初始化场景: {sceneId ?? base.gameObject.name}，激活了 {array.Length} 个触发器");
		}
	}
}
