using System;
using Dawn.Core;
using Dawn.Player;
using Dawn.Story;
using Dawn.UI;
using UnityEngine;

namespace Dawn.Scene
{
	public class EvidencePickup : MonoBehaviour, IInteractable
	{
		[Header("证物配置")]
		[Tooltip("证物唯一 ID —— 对应 story.json evidences[].id")]
		public string evidenceId;

		[Tooltip("证物标题 —— 笔记列表/纸张弹窗标题显示")]
		public string title;

		[Tooltip("证物正文 —— 纸张弹窗展示的内容（由 story.json 注入）")]
		public string body;

		[Tooltip("拾取后设置的 flag ID —— requireFlags/GoalNode 用它判断收集进度")]
		public string flagId;

		[Header("视觉")]
		[Tooltip("已收集后压暗到的颜色倍率 —— 物件变暗标记'已看过'")]
		[Range(0.2f, 1f)]
		public float collectedDarken = 0.45f;

		private bool _collected;

		private Renderer[] _renderers;

		private DocumentPanel _docPanel;

		private float _docPanelFindTime;

		private Action _unsubDocClosed;

		private static EvidencePickup _pendingCollect;

		private void Start()
		{
			_renderers = GetComponentsInChildren<Renderer>();
		}

		private void OnDestroy()
		{
			_unsubDocClosed?.Invoke();
		}

		public string GetInteractPrompt()
		{
			if (!string.IsNullOrEmpty(title))
			{
				return "查看 " + title;
			}
			return evidenceId;
		}

		public bool CanInteract()
		{
			if (!_collected)
			{
				return !DocumentPanel.IsOpen;
			}
			return false;
		}

		public void Interact(GameObject interactor)
		{
			if (_collected || DocumentPanel.IsOpen)
			{
				return;
			}
			if (_docPanel == null)
			{
				if (Time.unscaledTime < _docPanelFindTime)
				{
					return;
				}
				_docPanelFindTime = Time.unscaledTime + 0.5f;
				_docPanel = UnityEngine.Object.FindObjectOfType<DocumentPanel>();
				if (_docPanel == null)
				{
					Debug.LogError("[EvidencePickup] 找不到 DocumentPanel —— UIManager 未初始化？");
					return;
				}
			}
			_pendingCollect = this;
			EnsureDocClosedHook();
			EventBus.Publish(new OnDialogueStartEvent
			{
				speakerName = title,
				text = body,
				duration = 0f,
				style = "document"
			});
			Debug.Log("[EvidencePickup] 打开证物 '" + evidenceId + "'");
		}

		private void EnsureDocClosedHook()
		{
			if (_unsubDocClosed == null)
			{
				_unsubDocClosed = EventBus.Subscribe<OnDocumentClosedEvent>(OnDocClosed);
			}
		}

		private void OnDocClosed(OnDocumentClosedEvent e)
		{
			_unsubDocClosed?.Invoke();
			_unsubDocClosed = null;
			if (!(_pendingCollect != this))
			{
				_pendingCollect = null;
				EventBus.Publish(new OnNodeEndEvent
				{
					nodeType = NodeType.Dialogue
				});
				Collect();
			}
		}

		private void Collect()
		{
			if (_collected)
			{
				return;
			}
			_collected = true;
			if (!string.IsNullOrEmpty(flagId))
			{
				StoryFlags.Instance?.SetFlag(flagId);
			}
			EventBus.Publish(new OnPlayerTriggerEvent
			{
				triggerId = evidenceId
			});
			EventBus.Publish(new OnEvidenceCollectedEvent
			{
				evidenceId = evidenceId,
				title = title
			});
			if (_renderers != null)
			{
				Renderer[] renderers = _renderers;
				foreach (Renderer renderer in renderers)
				{
					Material[] materials = renderer.materials;
					Material[] array = materials;
					foreach (Material material in array)
					{
						if (material.HasProperty("_BaseColor"))
						{
							Color color = material.GetColor("_BaseColor");
							material.SetColor("_BaseColor", color * collectedDarken);
						}
						else if (material.HasProperty("_Color"))
						{
							Color color2 = material.GetColor("_Color");
							material.SetColor("_Color", color2 * collectedDarken);
						}
					}
					renderer.materials = materials;
				}
			}
			Debug.Log("[EvidencePickup] 证物已收集 '" + evidenceId + "'（flag: " + flagId + "）✓");
		}
	}
}
