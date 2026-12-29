using System;
using System.Collections;
using System.Collections.Generic;
using Dawn.Core;
using Dawn.Gameplay.FPS;
using Dawn.Scene;
using Dawn.UI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Dawn.Stories.Dawn
{
	public static class DawnIndustrialSceneBuilder
	{
		private const string DustScenePath = "Assets/Stories/Dawn/Maps/Dust/Scenes/de_dust.unity";

		private static int _carryHumanWins;

		private static int _carryZombieWins;

		private static IEnumerator RoundRebuildEnumerator(string sceneId)
		{
			BiochemicalMatchBase biochemicalMatchBase = UnityEngine.Object.FindObjectOfType<BiochemicalMatchBase>();
			if (biochemicalMatchBase != null)
			{
				_carryHumanWins = biochemicalMatchBase.humanRoundWins;
				_carryZombieWins = biochemicalMatchBase.zombieRoundWins;
			}
			yield return new WaitForSeconds(2.5f);
			EventBus.Publish(new OnSceneLoadRequestEvent
			{
				sceneName = sceneId,
				suppressLoadingScreen = true
			});
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		public static void Register()
		{
			global::Dawn.Scene.SceneManager.RegisterProceduralScene("Dawn_Dust", (Func<GameObject, IEnumerator>)BuildMapCoroutine);
			FpsRoomConfig.MapOption[] maps = FpsRoomConfig.Maps;
			for (int i = 0; i < maps.Length; i++)
			{
				FpsRoomConfig.MapOption mapOption = maps[i];
				string id = mapOption.sceneId;
				if (!(id == "Dawn_Dust") && FpsRoomConfig.IsMapAvailable(id))
				{
					string path = FpsRoomConfig.GoldSrcScenePath(id);
					global::Dawn.Scene.SceneManager.RegisterProceduralScene(id, (GameObject root) => BuildMapCoroutine(root, id, path));
				}
			}
		}

		private static IEnumerator BuildMapCoroutine(GameObject root)
		{
			return BuildMapCoroutine(root, "Dawn_Dust", "Assets/Stories/Dawn/Maps/Dust/Scenes/de_dust.unity");
		}

		private static bool IsMapScenePath(string path)
		{
			if (path == "Assets/Stories/Dawn/Maps/Dust/Scenes/de_dust.unity")
			{
				return true;
			}
			FpsRoomConfig.MapOption[] maps = FpsRoomConfig.Maps;
			for (int i = 0; i < maps.Length; i++)
			{
				FpsRoomConfig.MapOption mapOption = maps[i];
				if (mapOption.sceneId != "Dawn_Dust" && path == FpsRoomConfig.GoldSrcScenePath(mapOption.sceneId))
				{
					return true;
				}
			}
			return false;
		}

		private static IEnumerator BuildMapCoroutine(GameObject root, string sceneId, string additivePath)
		{
			DroppedWeapon.ClearAll();
			UnityEngine.SceneManagement.Scene scene = root.scene;
			if (IsMapScenePath(scene.path))
			{
				for (int j = 0; j < UnityEngine.SceneManagement.SceneManager.sceneCount; j++)
				{
					UnityEngine.SceneManagement.Scene sceneAt = UnityEngine.SceneManagement.SceneManager.GetSceneAt(j);
					if (sceneAt.isLoaded && !IsMapScenePath(sceneAt.path))
					{
						scene = sceneAt;
						break;
					}
				}
				if (scene == root.scene)
				{
					scene = UnityEngine.SceneManagement.SceneManager.CreateScene("DawnMapRuntime");
				}
				UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
				UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
			}
			for (int i = UnityEngine.SceneManagement.SceneManager.sceneCount - 1; i >= 0; i--)
			{
				UnityEngine.SceneManagement.Scene sceneAt2 = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
				if (sceneAt2.isLoaded && IsMapScenePath(sceneAt2.path))
				{
					Debug.LogWarning("[DawnIndustrialSceneBuilder] 卸载旧地图场景 '" + sceneAt2.path + "'（防几何/碰撞体叠加）");
					yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(sceneAt2);
				}
			}
			AsyncOperation asyncOperation;
			try
			{
				asyncOperation = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(additivePath, LoadSceneMode.Additive);
			}
			catch (Exception ex)
			{
				Debug.LogError("[DawnIndustrialSceneBuilder] LoadSceneAsync 抛异常: " + ex.Message);
				yield break;
			}
			if (asyncOperation == null)
			{
				Debug.LogError("[DawnIndustrialSceneBuilder] ❌ 场景 '" + additivePath + "' 加载失败（不在 BuildSettings 或路径错误）");
				yield break;
			}
			asyncOperation.allowSceneActivation = true;
			yield return asyncOperation;
			yield return null;
			UnityEngine.SceneManagement.Scene sceneByPath = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(additivePath);
			if (!sceneByPath.IsValid())
			{
				Debug.LogError("[DawnIndustrialSceneBuilder] ❌ 场景加载后 Scene 无效");
				yield break;
			}
			Material mapSkybox = null;
			if (sceneId != "Dawn_Dust")
			{
				UnityEngine.SceneManagement.Scene activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
				if (UnityEngine.SceneManagement.SceneManager.SetActiveScene(sceneByPath))
				{
					mapSkybox = RenderSettings.skybox;
					UnityEngine.SceneManagement.SceneManager.SetActiveScene(activeScene);
				}
			}
			GameObject[] rootGameObjects = sceneByPath.GetRootGameObjects();
			if (rootGameObjects.Length == 0)
			{
				Debug.LogError("[DawnIndustrialSceneBuilder] ❌ 加载到的地图场景根节点为 0（疑似残留空实例）—— 该份几何不会随回合重建销毁，将导致碰撞体叠加/空气墙");
			}
			GameObject[] array = rootGameObjects;
			for (int k = 0; k < array.Length; k++)
			{
				array[k].transform.SetParent(root.transform, worldPositionStays: false);
			}
			Debug.Log($"[DawnIndustrialSceneBuilder] {sceneByPath.name} Additive 加载成功 —— {rootGameObjects.Length} 根节点已合并");
			SafeStep("Shader替换", delegate
			{
				int num2 = FixBuiltInShaders(root);
				bool flag = GraphicsSettings.currentRenderPipeline != null;
				Debug.Log(string.Format("[DawnIndustrialSceneBuilder] Shader 校正: {0} 个材质已调整（当前管线: {1}）", num2, flag ? "SRP/URP" : "Built-in"));
			});
			Bounds bounds = new Bounds(Vector3.zero, new Vector3(60f, 10f, 60f));
			SafeStep("Bounds计算", delegate
			{
				bounds = ComputeBounds(root);
			});
			SafeStep("防坠挡墙", delegate
			{
				BuildFallWalls(root, bounds);
			});
			_ = bounds.max;
			float num = Mathf.Max(bounds.size.x, bounds.size.z);
			if (num > 500f || num < 10f)
			{
				Debug.LogWarning($"[DawnIndustrialSceneBuilder] ⚠ 地图尺寸 {bounds.size.x:0}×{bounds.size.y:0}×{bounds.size.z:0}m " + "超出合理区间（10~500m）—— 疑似模型缩放错误，检查 ModelImporter globalScale");
			}
			Physics.SyncTransforms();
			float groundY = ProbeGroundY(bounds) + 0.1f;
			Debug.Log($"[DawnIndustrialSceneBuilder] \ud83d\udd11 关键锚点 groundY={groundY:0.0}m " + $"bounds.min.y={bounds.min.y:0.0}m bounds.max.y={bounds.max.y:0.0}m");
			Vector3 vector = new Vector3(bounds.center.x, bounds.max.y + 20f, bounds.center.z);
			Physics.Raycast(vector, Vector3.down, out var hitInfo, bounds.size.y + 40f, ~LayerMask.GetMask("MinimapHidden"));
			Debug.Log($"[DawnIndustrialSceneBuilder] \ud83d\udd0d 中心射线诊断: from={vector} " + "→ hit=" + ((hitInfo.collider != null) ? (hitInfo.collider.name + " y=" + hitInfo.point.y.ToString("0.0")) : "NOTHING (无碰撞体!)"));
			SafeStep("NavMesh 烘焙", delegate
			{
				groundY = MapNavMeshBaker.Bake(root, groundY, sceneId != "Dawn_Dust", sceneId) ?? groundY;
			});
			bool roundRebuild = _carryHumanWins > 0 || _carryZombieWins > 0;
			SafeStep("僵尸模型预热", delegate
			{
				if (roundRebuild)
				{
					ZombieEnemy.Prewarm();
				}
				else
				{
					ZombieEnemy.PrewarmBodyPool(6, 2);
				}
				ZSupplyCrate.Prewarm();
			});
			SafeStep("生化Z 跳跃点扫描", delegate
			{
				BioZClimbPointScanner.Scan(bounds, groundY);
			});
			Vector3[] mercSpawns = MapNavMeshBaker.GetMainIslandSpawnPoints(8, groundY, 9f) ?? ComputeMercSpawns(bounds, groundY);
			Vector3[] zombieSpawns = MapNavMeshBaker.GetMainIslandSpawnPoints(6, groundY, 7f) ?? ComputeZombieSpawns(bounds, groundY);
			Vector3[] crateSpawns = ComputeCrateSpawns(bounds, groundY);
			float playerYaw = 0f;
			if (sceneId != "Dawn_Dust")
			{
				Transform[] componentsInChildren = root.GetComponentsInChildren<Transform>(includeInactive: true);
				foreach (Transform transform in componentsInChildren)
				{
					if (!(transform.parent == null) && !(transform.parent.name != "GoldSrcSpawns") && MapNavMeshBaker.TryValidateSpawnPoint(transform.position, groundY, out var valid))
					{
						Vector3 vector2 = valid - transform.position;
						if (!(vector2.x * vector2.x + vector2.z * vector2.z > 2.25f))
						{
							mercSpawns[0] = valid;
							playerYaw = transform.eulerAngles.y;
							break;
						}
					}
				}
				for (int l = 0; l < mercSpawns.Length; l++)
				{
					if (!MapNavMeshBaker.TryValidateSpawnPoint(mercSpawns[l], groundY, out var valid2))
					{
						Debug.LogError("[DawnIndustrialSceneBuilder] " + sceneId + " 无可用的主连通区出生点，取消生成玩家。");
						yield break;
					}
					mercSpawns[l] = valid2;
				}
			}
			else
			{
				for (int m = 0; m < mercSpawns.Length; m++)
				{
					mercSpawns[m] = MapNavMeshBaker.ValidateSpawnPoint(mercSpawns[m], groundY);
				}
			}
			bool playerCreated = false;
			FpsPlayerController prewarmPlayer = null;
			SafeStep("玩家+MatchController创建", delegate
			{
				FpsPlayerController fpsPlayerController = (prewarmPlayer = DawnShipSceneBuilder.CreateFpsPlayer(root, mercSpawns[0], playerYaw, groundY));
				if (mapSkybox != null)
				{
					Camera componentInChildren = fpsPlayerController.GetComponentInChildren<Camera>(includeInactive: true);
					if (componentInChildren != null)
					{
						componentInChildren.clearFlags = CameraClearFlags.Skybox;
						componentInChildren.gameObject.AddComponent<Skybox>().material = mapSkybox;
					}
				}
				fpsPlayerController.groundY = groundY;
				float y = fpsPlayerController.transform.position.y;
				if (Mathf.Abs(y - groundY) > 2f)
				{
					Debug.LogWarning($"[出生自检] ⚠\ufe0f 玩家 y={y:0.0} 与主地面 groundY={groundY:0.0} 相差 " + $"{Mathf.Abs(y - groundY):0.0}m —— 出生点不在主地面层！");
				}
				else
				{
					Debug.Log($"[出生自检] ✅ 玩家 y={y:0.0} ≈ 主地面 groundY={groundY:0.0}");
				}
				fpsPlayerController.gameObject.AddComponent<FallGuard>().Init(bounds, groundY);
				BiochemicalMatchBase biochemicalMatchBase = BiochemicalMatchBase.Create(FpsRoomConfig.CurrentMode, root.transform);
				biochemicalMatchBase.Setup(fpsPlayerController, mercSpawns, crateSpawns, bounds, groundY, () => RoundRebuildEnumerator(sceneId));
				biochemicalMatchBase.ApplyRoomSettings(FpsRoomConfig.Rounds, FpsRoomConfig.WarmupDuration, FpsRoomConfig.BattleDuration, FpsRoomConfig.AiCount, FpsRoomConfig.MotherCount, FpsRoomConfig.ProfileId);
				if (_carryHumanWins > 0 || _carryZombieWins > 0)
				{
					biochemicalMatchBase.RestoreSeriesState(_carryHumanWins, _carryZombieWins, _carryHumanWins + _carryZombieWins + 1);
				}
				BiochemicalMatchBase.OnSeriesOver = delegate
				{
					_carryHumanWins = 0;
					_carryZombieWins = 0;
				};
				fpsPlayerController.BindMatch(biochemicalMatchBase);
				biochemicalMatchBase.StartMatch();
				playerCreated = true;
			});
			if (!playerCreated)
			{
				Debug.LogError("[DawnIndustrialSceneBuilder] ❌ 玩家创建失败 —— 本次无法进行对战，请把上方'XX步骤失败'日志发给开发者");
			}
			if (playerCreated)
			{
				yield return CombatPrewarmRoutine(prewarmPlayer);
			}
			SafeStep("SceneBootstrap", delegate
			{
				GameObject gameObject = new GameObject("SceneBootstrap");
				gameObject.transform.SetParent(root.transform, worldPositionStays: false);
				SceneBootstrap sceneBootstrap = gameObject.AddComponent<SceneBootstrap>();
				sceneBootstrap.sceneId = sceneId;
				sceneBootstrap.InitializeScene();
			});
			root.AddComponent<DawnBuiltMarker>();
			Debug.Log($"[DawnIndustrialSceneBuilder] ✅ 构建完成 —— 玩家就位={playerCreated}, " + $"佣兵×{mercSpawns.Length}, 僵尸×{zombieSpawns.Length}, Z箱×{crateSpawns.Length}, " + $"地图 {bounds.size.x:F0}×{bounds.size.z:F0}m");
		}

		private static void SafeStep(string stepName, Action step)
		{
			try
			{
				step();
			}
			catch (Exception ex)
			{
				Debug.LogError("[DawnIndustrialSceneBuilder] '" + stepName + "' 步骤失败（已跳过继续构建）: " + ex.Message + "\n" + ex.StackTrace);
			}
		}

		private static IEnumerator CombatPrewarmRoutine(FpsPlayerController player)
		{
			Camera main = Camera.main;
			if (!(main == null) && !(player == null))
			{
				Vector3 viewPos = main.transform.position + main.transform.rotation * new Vector3(0f, -0.2f, 2.6f);
				Quaternion viewRot = Quaternion.LookRotation(-main.transform.forward, Vector3.up);
				yield return FpsPlayerController.PrewarmPrimaryViewmodelsRoutine(main);
				yield return player.PrewarmBuiltViewmodelsRoutine();
				yield return ZombieEnemy.PrewarmRenderRoutine(viewPos, viewRot);
				yield return ZombieFx.PrewarmRoutine(viewPos);
				yield return FpsDamagePopup.PrewarmRoutine(viewPos + Vector3.up * 0.5f);
				yield return BioZLoadoutPanel.PrewarmRoutine(player);
				yield return BioZSkillHub.PrewarmRoutine(player.Progression);
				if (UIManager.Instance != null)
				{
					yield return UIManager.Instance.PrewarmHudPanelRoutine<FpsScoreboardPanel>();
				}
				Debug.Log("[DawnIndustrialSceneBuilder] ✅ 战斗资源预热完成（武器/僵尸/特效/UI 首次渲染已提前到加载期）");
			}
		}

		private static int FixBuiltInShaders(GameObject root)
		{
			bool flag = GraphicsSettings.currentRenderPipeline != null;
			Shader shader = null;
			if (flag)
			{
				shader = Shader.Find("Universal Render Pipeline/Lit");
				if (shader == null)
				{
					shader = Shader.Find("Universal Render Pipeline/Simple Lit");
				}
				if (shader == null)
				{
					Shader[] array = Resources.FindObjectsOfTypeAll<Shader>();
					foreach (Shader shader2 in array)
					{
						if (shader2 != null && shader2.name == "Universal Render Pipeline/Lit")
						{
							shader = shader2;
							break;
						}
					}
				}
			}
			else
			{
				shader = Shader.Find("Standard");
				if (shader == null)
				{
					Shader[] array = Resources.FindObjectsOfTypeAll<Shader>();
					foreach (Shader shader3 in array)
					{
						if (shader3 != null && shader3.name == "Standard")
						{
							shader = shader3;
							break;
						}
					}
				}
			}
			if (shader == null)
			{
				Debug.LogWarning($"[DawnIndustrialSceneBuilder] 找不到目标 shader（isSRP={flag}）—— 保留原 shader");
				return 0;
			}
			int num = 0;
			HashSet<Material> hashSet = new HashSet<Material>();
			Renderer[] componentsInChildren = root.GetComponentsInChildren<Renderer>(includeInactive: true);
			foreach (Renderer renderer in componentsInChildren)
			{
				Material[] sharedMaterials = renderer.sharedMaterials;
				if (sharedMaterials == null)
				{
					continue;
				}
				bool flag2 = false;
				foreach (Material material in sharedMaterials)
				{
					if (material == null || hashSet.Contains(material))
					{
						continue;
					}
					hashSet.Add(material);
					try
					{
						Shader shader4 = material.shader;
						bool num2 = shader4 == null || string.IsNullOrEmpty(shader4.name) || shader4.name.Contains("Error");
						bool flag3 = false;
						if (!num2)
						{
							flag3 = ((!flag) ? shader4.name.StartsWith("Universal Render Pipeline") : (!shader4.name.StartsWith("Universal Render Pipeline")));
						}
						if (!num2 && !flag3)
						{
							continue;
						}
						Texture texture = null;
						Color value = Color.white;
						float value2 = 0.5f;
						if (material.HasProperty("_MainTex"))
						{
							Texture texture2 = material.GetTexture("_MainTex");
							if (texture2 != null)
							{
								texture = texture2;
							}
						}
						if (material.HasProperty("_BaseMap"))
						{
							Texture texture3 = material.GetTexture("_BaseMap");
							if (texture3 != null)
							{
								texture = texture3;
							}
						}
						if (material.HasProperty("_Color"))
						{
							value = material.GetColor("_Color");
						}
						else if (material.HasProperty("_BaseColor"))
						{
							value = material.GetColor("_BaseColor");
						}
						if (material.HasProperty("_Glossiness"))
						{
							value2 = material.GetFloat("_Glossiness");
						}
						else if (material.HasProperty("_Smoothness"))
						{
							value2 = material.GetFloat("_Smoothness");
						}
						material.shader = shader;
						if (flag)
						{
							if (texture != null && material.HasProperty("_BaseMap"))
							{
								material.SetTexture("_BaseMap", texture);
							}
							if (material.HasProperty("_BaseColor"))
							{
								material.SetColor("_BaseColor", value);
							}
							if (material.HasProperty("_Smoothness"))
							{
								material.SetFloat("_Smoothness", value2);
							}
						}
						else
						{
							if (texture != null && material.HasProperty("_MainTex"))
							{
								material.SetTexture("_MainTex", texture);
							}
							if (material.HasProperty("_Color"))
							{
								material.SetColor("_Color", value);
							}
							if (material.HasProperty("_Glossiness"))
							{
								material.SetFloat("_Glossiness", value2);
							}
						}
						num++;
						flag2 = true;
					}
					catch (Exception ex)
					{
						Debug.LogWarning("[DawnIndustrialSceneBuilder] 材质 '" + material.name + "' 替换失败，跳过: " + ex.Message);
					}
				}
				if (flag2)
				{
					renderer.sharedMaterials = sharedMaterials;
				}
			}
			return num;
		}

		private static void BuildFallWalls(GameObject root, Bounds b)
		{
			float num = 0.5f;
			float y = b.size.y + 20f;
			float y2 = (b.min.y + b.max.y) * 0.5f;
			MakeWall(root, "FallWall_North", new Vector3(b.center.x, y2, b.min.z - num * 0.5f), new Vector3(b.size.x + num * 2f, y, num));
			MakeWall(root, "FallWall_South", new Vector3(b.center.x, y2, b.max.z + num * 0.5f), new Vector3(b.size.x + num * 2f, y, num));
			MakeWall(root, "FallWall_West", new Vector3(b.min.x - num * 0.5f, y2, b.center.z), new Vector3(num, y, b.size.z + num * 2f));
			MakeWall(root, "FallWall_East", new Vector3(b.max.x + num * 0.5f, y2, b.center.z), new Vector3(num, y, b.size.z + num * 2f));
			MakeWall(root, "FallFloor", new Vector3(b.center.x, b.min.y - 5f, b.center.z), new Vector3(b.size.x + num * 4f, 1f, b.size.z + num * 4f));
			Debug.Log($"[DawnIndustrialSceneBuilder] 防坠挡墙 ×4 + 接底板 已就位（bounds {b.size.x:0}×{b.size.z:0}m）");
		}

		private static void MakeWall(GameObject root, string name, Vector3 center, Vector3 size)
		{
			GameObject gameObject = new GameObject(name);
			gameObject.transform.SetParent(root.transform, worldPositionStays: false);
			gameObject.transform.position = center;
			gameObject.AddComponent<BoxCollider>().size = size;
			gameObject.layer = LayerMask.NameToLayer("MinimapHidden");
		}

		private static Bounds ComputeBounds(GameObject root)
		{
			Renderer[] componentsInChildren = root.GetComponentsInChildren<Renderer>(includeInactive: true);
			if (componentsInChildren.Length == 0)
			{
				return new Bounds(Vector3.zero, new Vector3(60f, 10f, 60f));
			}
			Bounds result = default(Bounds);
			bool flag = false;
			Renderer[] array = componentsInChildren;
			foreach (Renderer renderer in array)
			{
				if (!IsSkyOrWater(renderer))
				{
					if (!flag)
					{
						result = renderer.bounds;
						flag = true;
					}
					else
					{
						result.Encapsulate(renderer.bounds);
					}
				}
			}
			if (!flag)
			{
				return new Bounds(Vector3.zero, new Vector3(60f, 10f, 60f));
			}
			return result;
		}

		private static bool IsSkyOrWater(Renderer r)
		{
			Material[] sharedMaterials = r.sharedMaterials;
			if (sharedMaterials == null || sharedMaterials.Length == 0)
			{
				return false;
			}
			bool result = false;
			Material[] array = sharedMaterials;
			foreach (Material material in array)
			{
				if (material == null)
				{
					continue;
				}
				result = true;
				string text = material.name.ToLowerInvariant();
				if (text.Contains("sky") || text.Contains("water"))
				{
					continue;
				}
				Texture mainTexture = material.mainTexture;
				if (mainTexture != null)
				{
					string text2 = mainTexture.name.ToLowerInvariant();
					if (text2.Contains("sky") || text2.Contains("water"))
					{
						continue;
					}
				}
				return false;
			}
			return result;
		}

		private static float ProbeGroundY(Bounds b)
		{
			int num = 5;
			float num2 = b.max.y + 12f;
			float maxDistance = num2 - b.min.y + 5f;
			int layerMask = ~LayerMask.GetMask("MinimapHidden");
			List<float> list = new List<float>(num * num);
			for (int i = 0; i < num; i++)
			{
				for (int j = 0; j < num; j++)
				{
					RaycastHit[] array = Physics.RaycastAll(new Vector3(b.min.x + b.size.x * ((float)i + 0.5f) / (float)num, num2, b.min.z + b.size.z * ((float)j + 0.5f) / (float)num), Vector3.down, maxDistance, layerMask, QueryTriggerInteraction.Ignore);
					List<float> list2 = new List<float>(array.Length);
					RaycastHit[] array2 = array;
					for (int k = 0; k < array2.Length; k++)
					{
						RaycastHit raycastHit = array2[k];
						if (raycastHit.normal.y > 0.7f)
						{
							list2.Add(raycastHit.point.y);
						}
					}
					if (list2.Count <= 0)
					{
						continue;
					}
					float num3 = list2[0];
					for (int l = 1; l < list2.Count; l++)
					{
						if (list2[l] < num3)
						{
							num3 = list2[l];
						}
					}
					list.Add(num3);
				}
			}
			if (list.Count < 3)
			{
				return b.min.y + 0.5f;
			}
			list.Sort();
			float num4 = list[list.Count / 2];
			Debug.Log($"[ProbeGroundY] 探针={num * num} 有效射线={list.Count} " + $"groundY={num4:0.0}（每射线最低命中中位数）" + " 每列最低值=[" + string.Join(",", list) + "]");
			if (num4 > b.max.y - 2f)
			{
				Debug.LogWarning($"[ProbeGroundY] ⚠\ufe0f groundY={num4:0.0} 贴近包围盒顶 {b.max.y:0.0} —— " + "疑似选中屋顶/结构顶而非主地板，出生点将浮空，请把此行反馈给开发者");
			}
			return num4;
		}

		private static Vector3[] ScatterSpawns(Bounds b, float groundY, int count)
		{
			List<Vector3> list = new List<Vector3>(count);
			int num = 0;
			while (list.Count < count && num++ < count * 40)
			{
				if (!TryValidateSpawn(b.center + new Vector3(UnityEngine.Random.Range(-0.4f, 0.4f) * b.size.x, 0f, UnityEngine.Random.Range(-0.4f, 0.4f) * b.size.z), groundY, out var valid))
				{
					continue;
				}
				bool flag = false;
				foreach (Vector3 item in list)
				{
					if (Vector3.Distance(item, valid) < 4f)
					{
						flag = true;
						break;
					}
				}
				if (!flag)
				{
					list.Add(valid);
				}
			}
			num = 0;
			while (list.Count < count && num++ < 200)
			{
				if (TryValidateSpawn(b.center + new Vector3(UnityEngine.Random.Range(-10f, 10f), 0f, UnityEngine.Random.Range(-10f, 10f)), groundY, out var valid2))
				{
					list.Add(valid2);
				}
			}
			if (list.Count == 0)
			{
				Vector3 vector = new Vector3(b.center.x, groundY, b.center.z);
				RaycastHit[] array = Physics.RaycastAll(vector + Vector3.up * 25f, Vector3.down, 60f, ~LayerMask.GetMask("MinimapHidden"), QueryTriggerInteraction.Ignore);
				float num2 = float.NaN;
				float num3 = float.MaxValue;
				RaycastHit[] array2 = array;
				for (int i = 0; i < array2.Length; i++)
				{
					RaycastHit raycastHit = array2[i];
					if (!(raycastHit.normal.y < 0.7f))
					{
						float num4 = Mathf.Abs(raycastHit.point.y - groundY);
						if (!(num4 > 2.5f) && num4 < num3)
						{
							num3 = num4;
							num2 = raycastHit.point.y;
						}
					}
				}
				if (!float.IsNaN(num2))
				{
					vector = new Vector3(vector.x, num2 + 0.1f, vector.z);
				}
				list.Add(vector);
				Debug.LogWarning($"[ScatterSpawns] 无合法散布点 —— 保底使用地图中心 {vector}");
			}
			return list.ToArray();
		}

		private static bool TryValidateSpawn(Vector3 cand, float groundY, out Vector3 valid)
		{
			valid = default(Vector3);
			float y = Mathf.Max(cand.y, groundY) + 25f;
			int layerMask = ~LayerMask.GetMask("MinimapHidden");
			RaycastHit[] array = Physics.RaycastAll(new Vector3(cand.x, y, cand.z), Vector3.down, 60f, layerMask, QueryTriggerInteraction.Ignore);
			float num = float.NaN;
			float num2 = float.MaxValue;
			RaycastHit[] array2 = array;
			for (int i = 0; i < array2.Length; i++)
			{
				RaycastHit raycastHit = array2[i];
				if (!(raycastHit.normal.y < 0.7f))
				{
					float num3 = Mathf.Abs(raycastHit.point.y - groundY);
					if (!(num3 > 2.5f) && num3 < num2)
					{
						num2 = num3;
						num = raycastHit.point.y;
					}
				}
			}
			if (float.IsNaN(num))
			{
				return false;
			}
			Vector3 snapped = new Vector3(cand.x, num + 0.1f, cand.z);
			if (MapNavMeshBaker.IsReady && !BotPerception.SampleNavPoint(snapped, out snapped))
			{
				return false;
			}
			valid = snapped;
			return true;
		}

		private static Vector3[] ComputeMercSpawns(Bounds b, float safeY)
		{
			return ScatterSpawns(b, safeY, 8);
		}

		private static Vector3[] ComputeZombieSpawns(Bounds b, float safeY)
		{
			return ScatterSpawns(b, safeY, 6);
		}

		private static Vector3[] ComputeCrateSpawns(Bounds b, float safeY)
		{
			Vector3[] array = new Vector3[3];
			int num = 0;
			Vector3[] mainIslandSpawnPoints = MapNavMeshBaker.GetMainIslandSpawnPoints(3, safeY, 9f);
			if (mainIslandSpawnPoints != null)
			{
				for (int i = 0; i < mainIslandSpawnPoints.Length; i++)
				{
					if (num >= 3)
					{
						break;
					}
					array[num++] = mainIslandSpawnPoints[i];
				}
			}
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			while (num < 3)
			{
				Vector3 vector = new Vector3(b.center.x + UnityEngine.Random.Range((0f - b.size.x) * 0.25f, b.size.x * 0.25f), safeY + 5f, b.center.z + UnityEngine.Random.Range((0f - b.size.z) * 0.25f, b.size.z * 0.25f));
				if (Physics.Raycast(vector, Vector3.down, out var hitInfo, 60f, layerMask, QueryTriggerInteraction.Ignore))
				{
					vector = hitInfo.point;
				}
				else
				{
					vector.y = safeY;
				}
				array[num++] = vector;
			}
			return array;
		}
	}
}
