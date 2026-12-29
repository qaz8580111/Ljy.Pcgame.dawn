using System;
using Dawn.Core;
using Dawn.Player;
using Dawn.Story;
using UnityEngine;

namespace Dawn.Scene
{
	[RequireComponent(typeof(Collider))]
	public class SceneTriggerable : MonoBehaviour, IInteractable
	{
		public enum TriggerType
		{
			OnEnter,
			OnInteract,
			OnDistance
		}

		[Header("触发器配置")]
		[Tooltip("触发器唯一 ID —— 必须和小说 JSON 里的 triggerId 完全一致")]
		public string triggerId;

		[Tooltip("激活时显示的提示文字（比如 '靠近门'）—— 留空不显示")]
		public string hintText;

		[Tooltip("触发方式")]
		public TriggerType triggerType;

		[Tooltip("触发一次后是否自动禁用 —— 避免玩家重复触发")]
		public bool oneShot = true;

		[Header("自由探索互动（可选）")]
		[Tooltip("自动激活 —— 不等剧情指令，场景加载即可交互（用于非阻塞的探索互动点）")]
		public bool autoActivate;

		[Tooltip("探索互动文案 —— 设置后按 E 直接显示这段旁白（不经过剧情引擎，可重复触发）")]
		public string flavorText;

		private bool _isActive;

		private bool _isTriggered;

		private bool _activated;

		private int _lastFireFrame = -1;

		private float _flavorCooldownUntil;

		private Collider _collider;

		private Transform _player;

		private Action _unsubActivate;

		private Action _unsubInteractEvt;

		private void Awake()
		{
			_collider = GetComponent<Collider>();
			if (_collider == null)
			{
				_collider = base.gameObject.AddComponent<SphereCollider>();
				((SphereCollider)_collider).radius = 2.5f;
			}
			_collider.isTrigger = true;
			base.enabled = false;
		}

		private void OnDestroy()
		{
			_unsubActivate?.Invoke();
			_unsubInteractEvt?.Invoke();
		}

		public void Activate()
		{
			if (!_activated)
			{
				_activated = true;
				_unsubActivate = EventBus.Subscribe<OnTriggerActivationEvent>(OnActivationRequested);
				if (triggerType == TriggerType.OnInteract)
				{
					_unsubInteractEvt = EventBus.Subscribe<OnPlayerInteractEvent>(OnPlayerInteract);
				}
				if (autoActivate)
				{
					_isActive = true;
					base.enabled = true;
					_player = GameObject.FindWithTag("Player")?.transform;
					Debug.Log("[SceneTriggerable] 探索互动 '" + triggerId + "' 已自动激活");
				}
				else
				{
					Debug.Log("[SceneTriggerable] 触发器 '" + triggerId + "' 已就绪，等待剧情激活");
				}
			}
		}

		private void OnActivationRequested(OnTriggerActivationEvent e)
		{
			if (!(e.triggerId == triggerId))
			{
				return;
			}
			_isActive = true;
			base.enabled = true;
			_player = GameObject.FindWithTag("Player")?.transform;
			if (!string.IsNullOrEmpty(hintText))
			{
				EventBus.Publish(new OnNarrationEvent
				{
					text = hintText,
					duration = 6f
				});
			}
			if (triggerType == TriggerType.OnEnter && _player != null)
			{
				float num = Vector3.Distance(base.transform.position, _player.position);
				float num2 = (_collider as SphereCollider)?.radius ?? 1.5f;
				if (num <= num2)
				{
					Debug.Log("[SceneTriggerable] '" + triggerId + "' 激活时玩家已在区内 —— 立即触发");
					Fire();
					return;
				}
			}
			Debug.Log("[SceneTriggerable] 触发器 '" + triggerId + "' 已激活，开始监听玩家");
		}

		private void OnPlayerInteract(OnPlayerInteractEvent e)
		{
			if (!_isActive || (_isTriggered && oneShot))
			{
				return;
			}
			if (_player == null)
			{
				_player = GameObject.FindWithTag("Player")?.transform;
			}
			if (!(_player == null))
			{
				float num = Vector3.Distance(base.transform.position, _player.position);
				float num2 = (_collider as SphereCollider)?.radius ?? 2f;
				if (num <= num2)
				{
					Fire();
				}
			}
		}

		private void OnTriggerEnter(Collider other)
		{
			if (_isActive && (!_isTriggered || !oneShot) && other.CompareTag("Player") && triggerType == TriggerType.OnEnter)
			{
				Fire();
			}
		}

		private void Update()
		{
			if (_isActive && (!_isTriggered || !oneShot) && triggerType == TriggerType.OnDistance && _player != null)
			{
				float num = Vector3.Distance(base.transform.position, _player.position);
				float num2 = (_collider as SphereCollider)?.radius ?? 2f;
				if (num <= num2)
				{
					Fire();
				}
			}
		}

		private void Fire()
		{
			if ((_isTriggered && oneShot) || _lastFireFrame == Time.frameCount)
			{
				return;
			}
			_lastFireFrame = Time.frameCount;
			_isTriggered = true;
			if (!string.IsNullOrEmpty(flavorText))
			{
				float num = Mathf.Max(3f, (float)flavorText.Length / 30f + 1.5f);
				_flavorCooldownUntil = Time.time + num + 0.3f;
				EventBus.Publish(new OnNarrationEvent
				{
					text = flavorText,
					duration = num
				});
				Debug.Log($"[SceneTriggerable] 探索互动 '{triggerId}' 显示文案 {num:F1}s ✓");
				return;
			}
			EventBus.Publish(new OnPlayerTriggerEvent
			{
				triggerId = triggerId
			});
			Debug.Log("[SceneTriggerable] 触发器 '" + triggerId + "' 已触发 ✓");
			if (oneShot)
			{
				_isActive = false;
				base.enabled = false;
				_activated = false;
				_unsubActivate?.Invoke();
				_unsubActivate = null;
				_unsubInteractEvt?.Invoke();
				_unsubInteractEvt = null;
			}
		}

		public void ResetTriggerState()
		{
			_isTriggered = false;
			_isActive = false;
			_activated = false;
			_unsubActivate?.Invoke();
			_unsubActivate = null;
			_unsubInteractEvt?.Invoke();
			_unsubInteractEvt = null;
		}

		public string GetInteractPrompt()
		{
			return (string.IsNullOrEmpty(hintText) ? triggerId : hintText).Replace(" [E]", "").Replace("[E] ", "");
		}

		public bool CanInteract()
		{
			if (!_isActive)
			{
				return false;
			}
			if (oneShot && _isTriggered)
			{
				return false;
			}
			if (Time.time < _flavorCooldownUntil)
			{
				return false;
			}
			return true;
		}

		public void Interact(GameObject player)
		{
			if (triggerType == TriggerType.OnInteract)
			{
				Fire();
			}
		}
	}
}
