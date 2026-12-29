using Dawn.Scene;
using UnityEngine;
using UnityEngine.AI;

namespace Dawn.Gameplay.FPS
{
	internal static class ZSupplyCrate
	{
		private const string CratePrefabPath = "DawnMap/Boxes/Wooden_box_v1/Wooden_box_v1_LD1";

		private const float TargetSpan = 1.05f;

		private static GameObject _prefab;

		private static bool _prefabTried;

		private static GameObject Prefab
		{
			get
			{
				if (!_prefabTried)
				{
					_prefabTried = true;
					_prefab = Resources.Load<GameObject>("DawnMap/Boxes/Wooden_box_v1/Wooden_box_v1_LD1");
					if (_prefab == null)
					{
						Debug.LogWarning("[ZSupplyCrate] 木箱模型缺失: Resources/DawnMap/Boxes/Wooden_box_v1/Wooden_box_v1_LD1 —— 回退白盒立方体");
					}
				}
				return _prefab;
			}
		}

		public static void Prewarm()
		{
			_ = Prefab;
		}

		public static Vector3 SnapToGround(Vector3 p)
		{
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			RaycastHit[] array = Physics.RaycastAll(p + Vector3.up * 3f, Vector3.down, 30f, layerMask, QueryTriggerInteraction.Ignore);
			float num = float.MaxValue;
			Vector3 result = p;
			bool flag = false;
			for (int i = 0; i < array.Length; i++)
			{
				if (!BotPerception.IsCharacterCollider(array[i].collider) && array[i].distance < num)
				{
					num = array[i].distance;
					result = array[i].point;
					flag = true;
				}
			}
			if (flag)
			{
				return result;
			}
			if (!MapNavMeshBaker.IsReady)
			{
				return p;
			}
			return MapNavMeshBaker.WarpToNavMesh(p);
		}

		public static GameObject Create(Transform parent, Vector3 worldPos)
		{
			GameObject gameObject = new GameObject("Z_Crate");
			gameObject.transform.SetParent(parent, worldPositionStays: false);
			gameObject.transform.position = worldPos;
			gameObject.transform.rotation = Quaternion.identity;
			if (MapNavMeshBaker.IsReady)
			{
				NavMeshObstacle navMeshObstacle = gameObject.AddComponent<NavMeshObstacle>();
				navMeshObstacle.shape = NavMeshObstacleShape.Box;
				navMeshObstacle.center = new Vector3(0f, 0.5f, 0f);
				navMeshObstacle.size = new Vector3(1.1f, 1f, 1.1f);
				navMeshObstacle.carving = true;
				navMeshObstacle.carveOnlyStationary = true;
			}
			GameObject gameObject2 = null;
			if (Prefab != null)
			{
				gameObject2 = Object.Instantiate(Prefab, gameObject.transform);
				gameObject2.name = "Model";
				gameObject2.transform.localPosition = Vector3.zero;
				gameObject2.transform.localRotation = Quaternion.identity;
				gameObject2.transform.localScale = Vector3.one;
				Collider[] componentsInChildren = gameObject2.GetComponentsInChildren<Collider>(includeInactive: true);
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					Object.Destroy(componentsInChildren[i]);
				}
				FitModelToGround(gameObject2);
			}
			else
			{
				gameObject2 = WhiteboxFactory.CreateBox(gameObject, "Model", PrimitiveType.Cube, new Vector3(0f, 0.45f, 0f), new Vector3(0.9f, 0.9f, 0.9f), new Color(0.42f, 0.28f, 0.15f));
				Collider[] componentsInChildren = gameObject2.GetComponentsInChildren<Collider>(includeInactive: true);
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					Object.Destroy(componentsInChildren[i]);
				}
			}
			return gameObject;
		}

		public static string GrantRandomReward(FpsPlayerController player, bool allowSkillPoints)
		{
			if (player == null)
			{
				return null;
			}
			int num = Random.Range(0, 100);
			if (num < 40)
			{
				player.RefillAllAmmo();
				return "弹药补给（全部补满）";
			}
			if (num < 65)
			{
				player.AddThrowableAmmo((ThrowableKind)Random.Range(0, 4), 2);
				return "投掷物 ×2";
			}
			if (num < 95)
			{
				player.SwapPrimary(FpsWeaponFactory.CreateRandomPrimary(player.PrimaryWeaponName), dropOld: true);
				return "随机主武器";
			}
			player.RefillAllAmmo();
			return "弹药补给（全部补满）";
		}

		private static void FitModelToGround(GameObject model)
		{
			Renderer[] componentsInChildren = model.GetComponentsInChildren<Renderer>(includeInactive: true);
			if (componentsInChildren.Length != 0)
			{
				Bounds bounds = componentsInChildren[0].bounds;
				for (int i = 1; i < componentsInChildren.Length; i++)
				{
					bounds.Encapsulate(componentsInChildren[i].bounds);
				}
				float num = Mathf.Max(bounds.size.x, bounds.size.z);
				if (num > 0.0001f)
				{
					model.transform.localScale *= 1.05f / num;
				}
				bounds = MeasureBounds(componentsInChildren);
				Transform parent = model.transform.parent;
				model.transform.position += new Vector3(parent.position.x - bounds.center.x, parent.position.y - bounds.min.y, parent.position.z - bounds.center.z);
			}
		}

		private static Bounds MeasureBounds(Renderer[] rs)
		{
			Bounds bounds = rs[0].bounds;
			for (int i = 1; i < rs.Length; i++)
			{
				if (rs[i] != null)
				{
					bounds.Encapsulate(rs[i].bounds);
				}
			}
			return bounds;
		}
	}
}
