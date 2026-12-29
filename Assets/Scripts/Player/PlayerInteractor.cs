using System;
using Dawn.Core;
using UnityEngine;

namespace Dawn.Player
{
	public class PlayerInteractor : MonoBehaviour
	{
		[Header("交互检测")]
		[Tooltip("最大交互距离 —— 从 GameConfig 读取")]
		public float interactDistance = 3f;

		[Tooltip("射线/SphereCast 半径")]
		public float castRadius = 0.3f;

		[Tooltip("交互检测 Layer —— 只有这些层上的对象才被检测")]
		public LayerMask interactLayer = -1;

		[Tooltip("面对判定半角（度）—— 视线未直接命中时，视线方向与此夹角内的对象仍算'面对'。8° ≈ 容忍准星轻微偏移，但背对/看别处绝无提示")]
		public float facingAngle = 8f;

		private IInteractable _target;

		private Camera _cam;

		private Transform _head;

		private Action _unsubInteract;

		public IInteractable CurrentTarget => _target;

		private void Start()
		{
			_cam = Camera.main;
			_head = base.transform.Find("HeadAnchor") ?? base.transform;
			interactDistance = GameConfig.Instance.interactDistance;
			interactLayer = GameConfig.Instance.interactLayer;
			_unsubInteract = EventBus.Subscribe<OnPlayerInteractEvent>(delegate
			{
				TryInteract();
			});
		}

		private void OnDestroy()
		{
			_unsubInteract?.Invoke();
		}

		private void Update()
		{
			UpdateTarget();
		}

		private void UpdateTarget()
		{
			IInteractable target = null;
			float num = float.MaxValue;
			if (_cam == null)
			{
				_target = null;
				return;
			}
			Vector3 position = _cam.transform.position;
			Vector3 forward = _cam.transform.forward;
			if (Physics.Raycast(position, forward, out var hitInfo, interactDistance, interactLayer, QueryTriggerInteraction.Collide))
			{
				IInteractable componentInParent = hitInfo.collider.GetComponentInParent<IInteractable>();
				if (componentInParent != null && componentInParent.CanInteract())
				{
					_target = componentInParent;
					return;
				}
			}
			Collider[] array = Physics.OverlapSphere(_head.position, interactDistance, interactLayer, QueryTriggerInteraction.Collide);
			foreach (Collider collider in array)
			{
				IInteractable componentInParent2 = collider.GetComponentInParent<IInteractable>();
				if (componentInParent2 != null && componentInParent2.CanInteract())
				{
					Vector3 to = collider.transform.position - position;
					float num2 = Vector3.Angle(forward, to);
					if (!(num2 > facingAngle) && num2 < num)
					{
						target = componentInParent2;
						num = num2;
					}
				}
			}
			_target = target;
		}

		private void TryInteract()
		{
			if (_target != null && _target.CanInteract())
			{
				Debug.Log("[PlayerInteractor] 交互: " + _target.GetType().Name);
				_target.Interact(base.gameObject);
			}
		}

		private void OnDrawGizmosSelected()
		{
			Gizmos.color = Color.yellow;
			Gizmos.DrawWireSphere(base.transform.position, interactDistance);
		}
	}
}
