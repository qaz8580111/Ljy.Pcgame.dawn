using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public class DroppedWeapon : MonoBehaviour
	{
		public WeaponBase Weapon;

		public float SpawnedAt;

		public bool RequiresExitBeforePickup;

		private const int MaxDrops = 8;

		private const float PickupRadius = 1.5f;

		private const float ExitReleasePadding = 0.6f;

		private static readonly List<DroppedWeapon> _all = new List<DroppedWeapon>(8);

		private static readonly string[] NonWeaponPartNames = new string[8] { "hands", "Knife", "Grenade Body", "Safety Pin", "BSP_rig_Grenade_Body", "BSP_rig_Knife", "BSP_rig_Grenade_Safety_Pin", "SMOKE" };

		public static IReadOnlyList<DroppedWeapon> All => _all;

		public static int SlotOf(WeaponKind kind)
		{
			switch (kind)
			{
			case WeaponKind.Pistol:
				return 1;
			case WeaponKind.Rifle:
			case WeaponKind.Smg:
			case WeaponKind.Shotgun:
			case WeaponKind.Sniper:
			case WeaponKind.Lmg:
				return 0;
			default:
				return -1;
			}
		}

		public static DroppedWeapon Nearest(Vector3 from, float maxDist = 1.5f)
		{
			DroppedWeapon result = null;
			float num = maxDist * maxDist;
			for (int i = 0; i < _all.Count; i++)
			{
				DroppedWeapon droppedWeapon = _all[i];
				if (!(droppedWeapon == null) && droppedWeapon.Weapon != null)
				{
					Vector3 vector = droppedWeapon.transform.position - from;
					vector.y = 0f;
					if (vector.sqrMagnitude < num)
					{
						num = vector.sqrMagnitude;
						result = droppedWeapon;
					}
				}
			}
			return result;
		}

		public static DroppedWeapon NearestForSlot(Vector3 from, int slot, float maxDist = 1.5f)
		{
			DroppedWeapon result = null;
			float num = maxDist * maxDist;
			for (int i = 0; i < _all.Count; i++)
			{
				DroppedWeapon droppedWeapon = _all[i];
				if (!(droppedWeapon == null) && droppedWeapon.Weapon != null && !droppedWeapon.RequiresExitBeforePickup && SlotOf(droppedWeapon.Weapon.Kind) == slot)
				{
					Vector3 vector = droppedWeapon.transform.position - from;
					vector.y = 0f;
					if (vector.sqrMagnitude < num)
					{
						num = vector.sqrMagnitude;
						result = droppedWeapon;
					}
				}
			}
			return result;
		}

		public static void ReleaseExitLocks(Vector3 playerPos)
		{
			float num = 2.1f * 2.1f;
			for (int i = 0; i < _all.Count; i++)
			{
				DroppedWeapon droppedWeapon = _all[i];
				if (!(droppedWeapon == null) && droppedWeapon.RequiresExitBeforePickup)
				{
					Vector3 vector = droppedWeapon.transform.position - playerPos;
					vector.y = 0f;
					if (vector.sqrMagnitude > num)
					{
						droppedWeapon.RequiresExitBeforePickup = false;
					}
				}
			}
		}

		public static DroppedWeapon Drop(WeaponBase gun, Vector3 pos, Vector3 forward, bool requireExitBeforePickup = false)
		{
			if (gun == null)
			{
				return null;
			}
			GameObject gameObject = new GameObject("DroppedWeapon_" + gun.Name);
			gameObject.transform.position = pos;
			Vector3 vector = forward;
			vector.y = 0f;
			if (vector.sqrMagnitude < 0.001f)
			{
				vector = Vector3.forward;
			}
			gameObject.transform.rotation = Quaternion.LookRotation(vector.normalized);
			DroppedWeapon droppedWeapon = gameObject.AddComponent<DroppedWeapon>();
			droppedWeapon.Weapon = gun;
			droppedWeapon.SpawnedAt = Time.time;
			droppedWeapon.RequiresExitBeforePickup = requireExitBeforePickup;
			droppedWeapon.BuildModel(gun);
			int num = LayerMask.NameToLayer("MinimapHidden");
			if (num >= 0)
			{
				Transform[] componentsInChildren = gameObject.GetComponentsInChildren<Transform>(includeInactive: true);
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					componentsInChildren[i].gameObject.layer = num;
				}
			}
			_all.Add(droppedWeapon);
			while (_all.Count > 8)
			{
				DroppedWeapon droppedWeapon2 = _all[0];
				_all.RemoveAt(0);
				if (droppedWeapon2 != null)
				{
					UnityEngine.Object.Destroy(droppedWeapon2.gameObject);
				}
			}
			return droppedWeapon;
		}

		private void OnDestroy()
		{
			_all.Remove(this);
		}

		public static void ClearAll()
		{
			for (int num = _all.Count - 1; num >= 0; num--)
			{
				DroppedWeapon droppedWeapon = _all[num];
				if (droppedWeapon != null)
				{
					UnityEngine.Object.Destroy(droppedWeapon.gameObject);
				}
			}
			_all.Clear();
		}

		private void Update()
		{
			base.transform.Rotate(0f, 28f * Time.deltaTime, 0f, Space.World);
		}

		private void BuildModel(WeaponBase gun)
		{
			if (!TryBuildWeaponPrefab(gun))
			{
				BuildFallbackModel(gun.Kind);
			}
		}

		private bool TryBuildWeaponPrefab(WeaponBase gun)
		{
			GameObject gameObject = ((gun.Data != null) ? gun.Data.worldPrefab : null);
			string prefabPath = null;
			if (gun.Data != null && !string.IsNullOrEmpty(gun.Data.viewPrefabResourcePath))
			{
				prefabPath = gun.Data.viewPrefabResourcePath;
			}
			else
			{
				FpsPlayerController.ResolveWeaponAsset(gun.Kind, out prefabPath, out var _, out var _, out var _);
			}
			if (gameObject == null && !string.IsNullOrEmpty(prefabPath))
			{
				gameObject = Resources.Load<GameObject>(prefabPath);
			}
			if (gameObject == null)
			{
				return false;
			}
			GameObject obj = UnityEngine.Object.Instantiate(gameObject, base.transform);
			obj.name = "WeaponModel";
			obj.transform.localPosition = Vector3.zero;
			obj.transform.localRotation = Quaternion.identity;
			obj.transform.localScale = Vector3.one;
			StripNonWeaponParts(obj);
			RemoveRuntimeComponents(obj);
			PrepareWeaponRenderers(obj);
			Transform transform = new GameObject("WeaponPivot").transform;
			transform.SetParent(base.transform, worldPositionStays: false);
			obj.transform.SetParent(transform, worldPositionStays: true);
			if (!TryMeasureBounds(base.transform, transform, out var bounds))
			{
				UnityEngine.Object.Destroy(transform.gameObject);
				return false;
			}
			float x = bounds.size.x;
			float y = bounds.size.y;
			float z = bounds.size.z;
			if (y > x && y > z)
			{
				transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
			}
			else if (x > z)
			{
				transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
			}
			float a = Mathf.Max(x, Mathf.Max(y, z));
			float num = Mathf.Clamp(((gun.Data != null && gun.Data.dropModelLength > 0f) ? gun.Data.dropModelLength : TargetDropLength(gun.Kind)) / Mathf.Max(a, 0.001f), 0.01f, 1000f);
			transform.localScale = Vector3.one * num;
			if (TryMeasureBounds(base.transform, transform, out bounds))
			{
				transform.localPosition = new Vector3(0f - bounds.center.x, 0f - bounds.min.y + 0.02f, 0f - bounds.center.z);
			}
			return true;
		}

		private static float TargetDropLength(WeaponKind kind)
		{
			return kind switch
			{
				WeaponKind.Pistol => 0.26f, 
				WeaponKind.Smg => 0.68f, 
				WeaponKind.Shotgun => 0.85f, 
				WeaponKind.Sniper => 1.05f, 
				WeaponKind.Lmg => 1f, 
				_ => 0.85f, 
			};
		}

		private static void StripNonWeaponParts(GameObject model)
		{
			Transform[] componentsInChildren = model.GetComponentsInChildren<Transform>(includeInactive: true);
			foreach (Transform transform in componentsInChildren)
			{
				if (Array.IndexOf(NonWeaponPartNames, transform.name) >= 0)
				{
					Renderer[] componentsInChildren2 = transform.GetComponentsInChildren<Renderer>(includeInactive: true);
					for (int j = 0; j < componentsInChildren2.Length; j++)
					{
						componentsInChildren2[j].enabled = false;
					}
					ParticleSystem[] componentsInChildren3 = transform.GetComponentsInChildren<ParticleSystem>(includeInactive: true);
					for (int k = 0; k < componentsInChildren3.Length; k++)
					{
						componentsInChildren3[k].Stop(withChildren: true, ParticleSystemStopBehavior.StopEmittingAndClear);
					}
				}
			}
		}

		private static void RemoveRuntimeComponents(GameObject model)
		{
			Animator[] componentsInChildren = model.GetComponentsInChildren<Animator>(includeInactive: true);
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				componentsInChildren[i].enabled = false;
				UnityEngine.Object.Destroy(componentsInChildren[i]);
			}
			Camera[] componentsInChildren2 = model.GetComponentsInChildren<Camera>(includeInactive: true);
			for (int j = 0; j < componentsInChildren2.Length; j++)
			{
				componentsInChildren2[j].enabled = false;
				UnityEngine.Object.Destroy(componentsInChildren2[j]);
			}
			Light[] componentsInChildren3 = model.GetComponentsInChildren<Light>(includeInactive: true);
			for (int k = 0; k < componentsInChildren3.Length; k++)
			{
				componentsInChildren3[k].enabled = false;
				UnityEngine.Object.Destroy(componentsInChildren3[k]);
			}
			AudioListener[] componentsInChildren4 = model.GetComponentsInChildren<AudioListener>(includeInactive: true);
			for (int l = 0; l < componentsInChildren4.Length; l++)
			{
				UnityEngine.Object.Destroy(componentsInChildren4[l]);
			}
			AudioSource[] componentsInChildren5 = model.GetComponentsInChildren<AudioSource>(includeInactive: true);
			for (int m = 0; m < componentsInChildren5.Length; m++)
			{
				UnityEngine.Object.Destroy(componentsInChildren5[m]);
			}
			Rigidbody[] componentsInChildren6 = model.GetComponentsInChildren<Rigidbody>(includeInactive: true);
			for (int n = 0; n < componentsInChildren6.Length; n++)
			{
				UnityEngine.Object.Destroy(componentsInChildren6[n]);
			}
			Collider[] componentsInChildren7 = model.GetComponentsInChildren<Collider>(includeInactive: true);
			for (int num = 0; num < componentsInChildren7.Length; num++)
			{
				UnityEngine.Object.Destroy(componentsInChildren7[num]);
			}
			LODGroup[] componentsInChildren8 = model.GetComponentsInChildren<LODGroup>(includeInactive: true);
			for (int num2 = 0; num2 < componentsInChildren8.Length; num2++)
			{
				UnityEngine.Object.Destroy(componentsInChildren8[num2]);
			}
			MonoBehaviour[] componentsInChildren9 = model.GetComponentsInChildren<MonoBehaviour>(includeInactive: true);
			for (int num3 = 0; num3 < componentsInChildren9.Length; num3++)
			{
				if (!(componentsInChildren9[num3] == null))
				{
					componentsInChildren9[num3].enabled = false;
					UnityEngine.Object.Destroy(componentsInChildren9[num3]);
				}
			}
		}

		private static void PrepareWeaponRenderers(GameObject model)
		{
			Renderer[] componentsInChildren = model.GetComponentsInChildren<Renderer>(includeInactive: true);
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				SkinnedMeshRenderer skinnedMeshRenderer = componentsInChildren[i] as SkinnedMeshRenderer;
				if (skinnedMeshRenderer != null && skinnedMeshRenderer.enabled)
				{
					skinnedMeshRenderer.updateWhenOffscreen = true;
				}
			}
		}

		private static bool TryMeasureBounds(Transform space, Transform target, out Bounds bounds)
		{
			bool flag = false;
			Vector3 vector = Vector3.zero;
			Vector3 vector2 = Vector3.zero;
			Matrix4x4 worldToLocalMatrix = space.worldToLocalMatrix;
			Renderer[] componentsInChildren = target.GetComponentsInChildren<Renderer>(includeInactive: true);
			foreach (Renderer renderer in componentsInChildren)
			{
				if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
				{
					continue;
				}
				Bounds localBounds = renderer.localBounds;
				if (localBounds.size.sqrMagnitude < 1E-08f)
				{
					continue;
				}
				Matrix4x4 matrix4x = worldToLocalMatrix * renderer.transform.localToWorldMatrix;
				Vector3 min = localBounds.min;
				Vector3 max = localBounds.max;
				for (int j = 0; j < 8; j++)
				{
					Vector3 vector3 = new Vector3(((j & 1) == 0) ? min.x : max.x, ((j & 2) == 0) ? min.y : max.y, ((j & 4) == 0) ? min.z : max.z);
					vector3 = matrix4x.MultiplyPoint3x4(vector3);
					if (!flag)
					{
						vector = vector3;
						vector2 = vector3;
						flag = true;
					}
					else
					{
						vector = Vector3.Min(vector, vector3);
						vector2 = Vector3.Max(vector2, vector3);
					}
				}
			}
			bounds = default(Bounds);
			if (!flag)
			{
				return false;
			}
			bounds.SetMinMax(vector, vector2);
			return bounds.size.sqrMagnitude > 1E-08f;
		}

		private void BuildFallbackModel(WeaponKind kind)
		{
			Color c;
			float z;
			switch (kind)
			{
			case WeaponKind.Shotgun:
				c = new Color(0.72f, 0.45f, 0.22f);
				z = 0.72f;
				break;
			case WeaponKind.Sniper:
				c = new Color(0.3f, 0.48f, 0.72f);
				z = 0.9f;
				break;
			case WeaponKind.Smg:
				c = new Color(0.55f, 0.58f, 0.62f);
				z = 0.52f;
				break;
			case WeaponKind.Lmg:
				c = new Color(0.62f, 0.52f, 0.28f);
				z = 0.88f;
				break;
			default:
				c = new Color(0.42f, 0.46f, 0.4f);
				z = 0.7f;
				break;
			}
			GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
			obj.name = "Body";
			obj.transform.SetParent(base.transform, worldPositionStays: false);
			obj.transform.localPosition = new Vector3(0f, 0.07f, 0f);
			obj.transform.localScale = new Vector3(0.08f, 0.1f, z);
			PrepareRenderer(obj, c);
			GameObject obj2 = GameObject.CreatePrimitive(PrimitiveType.Cube);
			obj2.name = "Grip";
			obj2.transform.SetParent(base.transform, worldPositionStays: false);
			obj2.transform.localPosition = new Vector3(0f, 0.02f, -0.08f);
			obj2.transform.localScale = new Vector3(0.06f, 0.14f, 0.07f);
			PrepareRenderer(obj2, new Color(0.22f, 0.18f, 0.14f));
		}

		private static void PrepareRenderer(GameObject go, Color c)
		{
			Collider component = go.GetComponent<Collider>();
			if (component != null)
			{
				UnityEngine.Object.Destroy(component);
			}
			MeshRenderer component2 = go.GetComponent<MeshRenderer>();
			if (!(component2 == null))
			{
				Shader shader = Shader.Find("Standard");
				if (shader != null)
				{
					component2.material = new Material(shader);
				}
				component2.material.color = c;
			}
		}
	}
}
