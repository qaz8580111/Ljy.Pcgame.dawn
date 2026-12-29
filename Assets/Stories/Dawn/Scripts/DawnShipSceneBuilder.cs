using Dawn.Gameplay.FPS;
using UnityEngine;

namespace Dawn.Stories.Dawn
{
	public static class DawnShipSceneBuilder
	{
		private const float SpawnGroundTolerance = 0.8f;

		public static FpsPlayerController CreateFpsPlayer(GameObject root, Vector3 spawnPos, float yaw, float groundY = float.NaN)
		{
			spawnPos = SnapSpawnToGround(spawnPos, groundY);
			spawnPos = EnsureSpawnClear(spawnPos, groundY);
			GameObject gameObject = new GameObject("Player");
			gameObject.tag = "Player";
			gameObject.transform.SetParent(root.transform, worldPositionStays: false);
			gameObject.transform.position = spawnPos;
			gameObject.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
			CharacterController characterController = gameObject.AddComponent<CharacterController>();
			characterController.height = 1.8f;
			characterController.radius = 0.42f;
			characterController.center = new Vector3(0f, 0.9f, 0f);
			characterController.slopeLimit = 52f;
			characterController.stepOffset = 0.6f;
			ForceCcToGround(characterController, gameObject.transform.position);
			GameObject gameObject2 = new GameObject("HeadAnchor");
			gameObject2.transform.SetParent(gameObject.transform, worldPositionStays: false);
			gameObject2.transform.localPosition = new Vector3(0f, 1.65f, 0f);
			Camera main = Camera.main;
			GameObject gameObject3;
			if (main != null)
			{
				gameObject3 = main.gameObject;
				gameObject3.transform.SetParent(gameObject2.transform, worldPositionStays: false);
				gameObject3.transform.localPosition = Vector3.zero;
				gameObject3.transform.localRotation = Quaternion.identity;
				Debug.Log("[DawnShipSceneBuilder] 复用 Camera.main 作为第一人称相机");
			}
			else
			{
				gameObject3 = new GameObject("FpsCamera");
				gameObject3.transform.SetParent(gameObject2.transform, worldPositionStays: false);
				gameObject3.AddComponent<Camera>();
				gameObject3.tag = "MainCamera";
				gameObject3.AddComponent<AudioListener>();
				Debug.Log("[DawnShipSceneBuilder] 无既有相机 —— 新建 FPS 相机");
			}
			Camera component = gameObject3.GetComponent<Camera>();
			if (component != null)
			{
				component.clearFlags = CameraClearFlags.Skybox;
				component.fieldOfView = 70f;
				component.nearClipPlane = 0.05f;
			}
			FpsPlayerController fpsPlayerController = gameObject.AddComponent<FpsPlayerController>();
			fpsPlayerController.Initialize(null);
			Debug.Log($"[DawnShipSceneBuilder] FPS 玩家已生成 @ ({spawnPos.x:0.0},{spawnPos.y:0.0},{spawnPos.z:0.0})");
			return fpsPlayerController;
		}

		private static Vector3 SnapSpawnToGround(Vector3 p, float groundY)
		{
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			if (Physics.Raycast(p + Vector3.up * 1f, Vector3.down, out var hitInfo, 10f, layerMask, QueryTriggerInteraction.Ignore))
			{
				if (hitInfo.normal.y > 0.55f)
				{
					if (!float.IsNaN(groundY) && Mathf.Abs(hitInfo.point.y - groundY) > 0.8f)
					{
						Debug.LogWarning($"[SnapSpawn] 命中 '{hitInfo.collider.name}' y={hitInfo.point.y:0.0} " + $"偏离主地面 groundY={groundY:0.0}（箱顶/上层/夹层）—— 不贴地，保持原值");
						return p;
					}
					Vector3 result = new Vector3(p.x, hitInfo.point.y + 0.05f, p.z);
					Debug.Log($"[SnapSpawn] 命中 {hitInfo.collider.name} (y={hitInfo.point.y:0.0}, normal.y={hitInfo.normal.y:0.00}) " + $"→ 出生点 {p.y:0.0} → {result.y:0.0}");
					return result;
				}
				Debug.LogWarning($"[SnapSpawn] 命中但 normal.y={hitInfo.normal.y:0.00}（过斜） —— 起点 p={p}, collider={hitInfo.collider.name}");
			}
			else
			{
				Debug.LogWarning($"[SnapSpawn] ❌ Raycast 落空 —— 起点 p=({p.x:0.0},{p.y:0.0},{p.z:0.0}) " + "地面可能无碰撞体，由 FallGuard 兜底");
			}
			return p;
		}

		private static Vector3 EnsureSpawnClear(Vector3 p, float groundY)
		{
			int mask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			bool flag = Blocked(p, mask);
			bool flag2 = !float.IsNaN(groundY) && Mathf.Abs(p.y - groundY) > 0.8f;
			if (!flag && !flag2)
			{
				return p;
			}
			Debug.LogWarning($"[Spawn] 出生点 ({p.x:0.0},{p.y:0.0},{p.z:0.0}) " + (flag ? "胶囊与物体重叠" : "不在主地面层") + " → 走出生校验链重定位");
			Vector3 result = MapNavMeshBaker.ValidateSpawnPoint(p, groundY);
			Debug.Log($"[Spawn] 重定位结果 ({result.x:0.0},{result.y:0.0},{result.z:0.0})");
			return result;
		}

		private static bool Blocked(Vector3 feet, int mask)
		{
			return Physics.CheckCapsule(feet + Vector3.up * 0.47f, feet + Vector3.up * 1.35f, 0.42f, mask, QueryTriggerInteraction.Ignore);
		}

		private static void ForceCcToGround(CharacterController cc, Vector3 origin)
		{
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			Vector3 position = origin;
			cc.enabled = false;
			Physics.SyncTransforms();
			Vector3 vector = origin + Vector3.up * 2f;
			if (Physics.Raycast(vector, Vector3.down, out var hitInfo, 12f, layerMask, QueryTriggerInteraction.Ignore))
			{
				if (hitInfo.normal.y > 0.55f)
				{
					position = new Vector3(origin.x, hitInfo.point.y, origin.z);
					Debug.Log($"[ForceCcToGround] 命中 {hitInfo.collider.name} y={hitInfo.point.y:0.0} " + $"normal.y={hitInfo.normal.y:0.00} → transform.y: {origin.y:0.0} → {position.y:0.0}");
				}
				else
				{
					Debug.LogWarning($"[ForceCcToGround] 命中但 normal.y={hitInfo.normal.y:0.00}（过斜），" + $"collider={hitInfo.collider.name} @ y={hitInfo.point.y:0.0}");
				}
			}
			else
			{
				Debug.LogWarning("[ForceCcToGround] ❌ Raycast 完全落空 —— " + $"起点 {vector}，射程 50m，mask 排除 MinimapHidden/ViewModel");
			}
			cc.transform.position = position;
			Physics.SyncTransforms();
			cc.enabled = true;
			cc.Move(new Vector3(0f, -0.2f, 0f));
			Debug.Log($"[ForceCcToGround] 最终结果: pos=({cc.transform.position.x:0.0}, " + $"{cc.transform.position.y:0.0}, {cc.transform.position.z:0.0}) " + $"isGrounded={cc.isGrounded}");
		}
	}
}
