using Dawn.Scene;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public class BioZSpore : MonoBehaviour
	{
		private static BioZSpore _active;

		private Transform _host;

		private FpsPlayerController _hostPc;

		private float _attachedAt;

		private float _dotTimer;

		private int _lastStage = -1;

		private Renderer _visual;

		public static void Attach(Transform host)
		{
			if (host == null)
			{
				return;
			}
			FpsPlayerController component = host.GetComponent<FpsPlayerController>();
			if (!(component == null) && !component.IsDead && !component.IsZombieForm)
			{
				if (_active != null)
				{
					Object.Destroy(_active.gameObject);
				}
				BioZSpore bioZSpore = new GameObject("BioZSpore").AddComponent<BioZSpore>();
				bioZSpore._host = host;
				bioZSpore._hostPc = component;
				bioZSpore._attachedAt = Time.time;
				_active = bioZSpore;
				Debug.Log("[BioZ] \ud83e\udda0 生化孢子已附着 —— 20s 内不解决挂孢僵尸将被毒气反噬");
			}
		}

		private void OnDestroy()
		{
			if (_active == this)
			{
				_active = null;
			}
		}

		private void Update()
		{
			if (_hostPc == null || _host == null || _hostPc.IsDead || _hostPc.IsZombieForm)
			{
				Object.Destroy(base.gameObject);
				return;
			}
			Vector3 vector = _host.position + Vector3.up * 2.2f;
			base.transform.position = vector;
			float num = Time.time - _attachedAt;
			int num2 = ((!(num < 10f)) ? ((num < 20f) ? 1 : 2) : 0);
			if (num2 != _lastStage)
			{
				_lastStage = num2;
				if (_visual != null)
				{
					_visual.material.color = num2 switch
					{
						1 => new Color(0.95f, 0.8f, 0.2f), 
						0 => new Color(0.4f, 0.9f, 0.35f), 
						_ => new Color(0.95f, 0.3f, 0.25f), 
					};
				}
			}
			if (num2 == 2)
			{
				_hostPc.TakeDamage(80f, vector);
				_hostPc.ApplyInputInvert(4f);
				ZombieFx.Blood(vector, Vector3.up, 10);
				Debug.Log("[BioZ] \ud83d\udca8 孢子爆裂！毒气致输入反转 4s");
				Object.Destroy(base.gameObject);
				return;
			}
			_dotTimer += Time.deltaTime;
			if (_dotTimer >= 1f)
			{
				_dotTimer -= 1f;
				float dmg = ((num2 == 0) ? 4f : 8f);
				_hostPc.TakeDamage(dmg, vector);
			}
		}

		private void Awake()
		{
			GameObject gameObject = WhiteboxFactory.CreateBox(base.gameObject, "Spore", PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.35f, new Color(0.4f, 0.9f, 0.35f), emissive: true, 1.2f);
			if (gameObject == null)
			{
				return;
			}
			Collider component = gameObject.GetComponent<Collider>();
			if (component != null)
			{
				Object.Destroy(component);
			}
			_visual = gameObject.GetComponent<Renderer>();
			int num = LayerMask.NameToLayer("MinimapHidden");
			if (num >= 0)
			{
				Transform[] componentsInChildren = gameObject.GetComponentsInChildren<Transform>(includeInactive: true);
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					componentsInChildren[i].gameObject.layer = num;
				}
			}
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
		}
	}
}
