using System;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace Dawn.Gameplay.FPS
{
	public static class MapNavMeshBaker
	{
		private struct PipeSpan
		{
			public string sceneId;

			public Vector3 endA;

			public Vector3 endB;

			public PipeSpan(string s, Vector3 a, Vector3 b)
			{
				sceneId = s;
				endA = a;
				endB = b;
			}
		}

		private const float SpawnGroundTolerance = 0.8f;

		private static NavMeshSurface _surface;

		private static readonly List<GameObject> _ladderLinks = new List<GameObject>();

		private static readonly List<GameObject> _thickenColliders = new List<GameObject>();

		private static readonly PipeSpan[] PipeSpans = new PipeSpan[1]
		{
			new PipeSpan("cs_assault_1337", new Vector3(0f, 10.5f, 41.2f), new Vector3(0f, 8.5f, 70.5f))
		};

		private static readonly List<Collider> _disabledPipeWalls = new List<Collider>();

		private static readonly List<GameObject> _pipeFills = new List<GameObject>();

		private static Vector3[] _nv;

		private static int[] _nt;

		private static int[] _triIsland;

		private static int _mainTriCount;

		private static int _totalTriCount;

		private static readonly Dictionary<long, List<int>> _triGrid = new Dictionary<long, List<int>>();

		private const float IslandCellSize = 8f;

		private static readonly Collider[] _spawnBuf = new Collider[32];

		private const float RoofProbeStartHeight = 1.6f;

		private const float RoofProbeHeight = 6f;

		private const float RoofProbeRadius = 0.12f;

		private static readonly Collider[] _roofBuf = new Collider[8];

		public static bool IsReady { get; private set; }

		internal static bool UsesGoldSrcSpawnProbes { get; private set; }

		private static void ClearLadderLinks()
		{
			for (int i = 0; i < _ladderLinks.Count; i++)
			{
				if (_ladderLinks[i] != null)
				{
					UnityEngine.Object.DestroyImmediate(_ladderLinks[i]);
				}
			}
			_ladderLinks.Clear();
		}

		private static bool FindNavNear(Vector3 p, float maxYDelta, NavMeshQueryFilter filter, out Vector3 found)
		{
			found = Vector3.zero;
			for (int i = 0; i <= 6; i++)
			{
				float num = (float)i * 0.5f;
				int num2 = ((i == 0) ? 1 : 8);
				for (int j = 0; j < num2; j++)
				{
					float f = (float)j * 45f * (MathF.PI / 180f);
					if (NavMesh.SamplePosition(p + new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f)) * num, out var hit, 1.2f, filter) && Mathf.Abs(hit.position.y - p.y) <= maxYDelta)
					{
						found = hit.position;
						return true;
					}
				}
			}
			return false;
		}

		private static int BuildLadderLinks(GameObject mapRoot)
		{
			NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
			navMeshQueryFilter.agentTypeID = 0;
			navMeshQueryFilter.areaMask = -1;
			NavMeshQueryFilter filter = navMeshQueryFilter;
			BspLadderVolume[] componentsInChildren = mapRoot.GetComponentsInChildren<BspLadderVolume>(includeInactive: true);
			int num = 0;
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				BspLadderVolume bspLadderVolume = componentsInChildren[i];
				if (!(bspLadderVolume == null))
				{
					float num2 = bspLadderVolume.size.y * 0.5f;
					float num3 = bspLadderVolume.size.x * 0.5f + 0.54f;
					Vector3 p = bspLadderVolume.transform.TransformPoint(new Vector3(num3, 0f - num2 - bspLadderVolume.bottomExtension, 0f));
					Vector3 a = bspLadderVolume.transform.TransformPoint(new Vector3(num3, num2 + 0.15f, 0f));
					Vector3 vector = bspLadderVolume.transform.TransformPoint(new Vector3(0f - num3 - 0.15f, num2 + 0.15f, 0f));
					if (FindNavNear(p, 1.5f, filter, out var found) && FindNavNear(vector, 1.5f, filter, out var found2) && !(Vector3.Distance(found2, vector) > 3f) && !(found.y >= a.y - 0.25f) && !(Vector3.Distance(a, vector) > 3f))
					{
						GameObject gameObject = new GameObject("LadderNavLink_" + i);
						gameObject.transform.SetParent(mapRoot.transform, worldPositionStays: false);
						gameObject.transform.localPosition = Vector3.zero;
						gameObject.transform.localRotation = Quaternion.identity;
						gameObject.transform.localScale = Vector3.one;
						NavMeshLink navMeshLink = gameObject.AddComponent<NavMeshLink>();
						navMeshLink.startPoint = gameObject.transform.InverseTransformPoint(found);
						navMeshLink.endPoint = gameObject.transform.InverseTransformPoint(found2);
						navMeshLink.bidirectional = true;
						navMeshLink.width = Mathf.Max(1f, bspLadderVolume.size.z + 0.4f);
						navMeshLink.agentTypeID = 0;
						navMeshLink.area = NavMesh.GetAreaFromName("Jump");
						_ladderLinks.Add(gameObject);
						num++;
					}
				}
			}
			Debug.Log($"[MapNavMeshBaker] 梯子 NavMeshLink: {num}/{componentsInChildren.Length} 把可用");
			return num;
		}

		private static void ClearThickenColliders()
		{
			for (int i = 0; i < _thickenColliders.Count; i++)
			{
				if (_thickenColliders[i] != null)
				{
					UnityEngine.Object.DestroyImmediate(_thickenColliders[i]);
				}
			}
			_thickenColliders.Clear();
		}

		private static int ThickenThinFloors(GameObject mapRoot)
		{
			int num = 0;
			MeshCollider[] componentsInChildren = mapRoot.GetComponentsInChildren<MeshCollider>(includeInactive: true);
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				MeshCollider meshCollider = componentsInChildren[i];
				if (meshCollider == null || meshCollider.convex)
				{
					continue;
				}
				Bounds bounds = meshCollider.bounds;
				if (bounds.size.y >= 0.05f || bounds.size.x < 1f || bounds.size.z < 1f)
				{
					continue;
				}
				bool flag = false;
				BoxCollider[] components = meshCollider.GetComponents<BoxCollider>();
				for (int j = 0; j < components.Length; j++)
				{
					if (Mathf.Abs(components[j].bounds.center.y - bounds.center.y) < 0.1f)
					{
						flag = true;
						break;
					}
				}
				if (!flag)
				{
					GameObject gameObject = new GameObject("ThinFloorSolid_" + i);
					gameObject.transform.SetParent(meshCollider.transform, worldPositionStays: false);
					gameObject.transform.localPosition = Vector3.zero;
					gameObject.transform.localRotation = Quaternion.identity;
					gameObject.transform.localScale = Vector3.one;
					BoxCollider boxCollider = gameObject.AddComponent<BoxCollider>();
					Vector3 vector2 = (boxCollider.center = meshCollider.transform.worldToLocalMatrix.MultiplyPoint(bounds.center));
					boxCollider.size = new Vector3(bounds.size.x, 0.12f, bounds.size.z);
					_thickenColliders.Add(gameObject);
					num++;
				}
			}
			return num;
		}

		private static void RestorePipeWalls()
		{
			for (int i = 0; i < _disabledPipeWalls.Count; i++)
			{
				if (_disabledPipeWalls[i] != null)
				{
					_disabledPipeWalls[i].enabled = true;
				}
			}
			_disabledPipeWalls.Clear();
		}

		private static int DisablePipeGhostWalls(GameObject mapRoot, string sceneId)
		{
			if (string.IsNullOrEmpty(sceneId))
			{
				return 0;
			}
			bool flag = false;
			for (int i = 0; i < PipeSpans.Length; i++)
			{
				if (PipeSpans[i].sceneId == sceneId)
				{
					flag = true;
					break;
				}
			}
			if (!flag)
			{
				return 0;
			}
			int num = 0;
			BoxCollider[] componentsInChildren = mapRoot.GetComponentsInChildren<BoxCollider>(includeInactive: true);
			foreach (BoxCollider boxCollider in componentsInChildren)
			{
				if (boxCollider == null || !boxCollider.enabled || !boxCollider.name.StartsWith("Wall_", StringComparison.Ordinal) || boxCollider.GetComponentsInChildren<Renderer>(includeInactive: true).Length != 0)
				{
					continue;
				}
				Bounds bounds = boxCollider.bounds;
				bool flag2 = false;
				for (int k = 0; k < PipeSpans.Length; k++)
				{
					PipeSpan pipeSpan = PipeSpans[k];
					if (pipeSpan.sceneId != sceneId)
					{
						continue;
					}
					Vector3 vector = Vector3.Min(pipeSpan.endA, pipeSpan.endB);
					Vector3 vector2 = Vector3.Max(pipeSpan.endA, pipeSpan.endB);
					if (!(bounds.center.z < vector.z - 1f) && !(bounds.center.z > vector2.z + 1f) && !(bounds.max.y < Mathf.Min(vector.y, vector2.y) - 0.5f) && !(bounds.min.y > Mathf.Max(vector.y, vector2.y) + 4f))
					{
						if (bounds.size.z < 0.12f && bounds.min.x <= 0.3f && bounds.max.x >= -0.3f)
						{
							flag2 = true;
						}
						if (flag2)
						{
							break;
						}
					}
				}
				if (flag2)
				{
					boxCollider.enabled = false;
					_disabledPipeWalls.Add(boxCollider);
					num++;
				}
			}
			if (num > 0)
			{
				Debug.Log($"[MapNavMeshBaker] 管道幽灵墙清除: {num} 面");
			}
			return num;
		}

		private static void ClearPipeFills()
		{
			for (int i = 0; i < _pipeFills.Count; i++)
			{
				if (_pipeFills[i] != null)
				{
					UnityEngine.Object.DestroyImmediate(_pipeFills[i]);
				}
			}
			_pipeFills.Clear();
		}

		private static int FillPipeFloorGaps(GameObject mapRoot, string sceneId)
		{
			if (sceneId != "cs_assault_1337")
			{
				return 0;
			}
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			float num = -1f;
			int num2 = 0;
			for (float num3 = 54.5f; num3 <= 59.5f; num3 += 0.4f)
			{
				RaycastHit hitInfo;
				bool flag = Physics.Raycast(new Vector3(0f, 14f, num3), Vector3.down, out hitInfo, 4f, layerMask, QueryTriggerInteraction.Ignore) && hitInfo.normal.y > 0.7f && 13f - hitInfo.point.y > 0.8f;
				if (flag && num < 0f)
				{
					num = num3;
				}
				if ((!flag || num3 + 0.4f > 59.5f) && num >= 0f)
				{
					float num4 = (flag ? (num3 + 0.4f) : num3);
					GameObject gameObject = new GameObject("PipeFloorFill_" + num2);
					gameObject.transform.SetParent(mapRoot.transform, worldPositionStays: false);
					float z = (num + num4) * 0.5f;
					float z2 = Mathf.Max(0.5f, num4 - num + 0.2f);
					gameObject.transform.localPosition = new Vector3(0f, 11.5f, z);
					gameObject.transform.localRotation = Quaternion.identity;
					gameObject.transform.localScale = Vector3.one;
					gameObject.AddComponent<BoxCollider>().size = new Vector3(1.5f, 3f, z2);
					_pipeFills.Add(gameObject);
					Debug.Log($"[MapNavMeshBaker] 管道地板坑填平: z={num:0.0}~{num4:0.0} top={13f:0.0}");
					num2++;
					num = -1f;
				}
			}
			return num2;
		}

		private static int BuildPipeLinks(GameObject mapRoot, string sceneId)
		{
			int num = 0;
			NavMeshQueryFilter navMeshQueryFilter = default(NavMeshQueryFilter);
			navMeshQueryFilter.agentTypeID = 0;
			navMeshQueryFilter.areaMask = -1;
			NavMeshQueryFilter filter = navMeshQueryFilter;
			for (int i = 0; i < PipeSpans.Length; i++)
			{
				PipeSpan pipeSpan = PipeSpans[i];
				if ((string.IsNullOrEmpty(pipeSpan.sceneId) || !(pipeSpan.sceneId != sceneId)) && NavMesh.SamplePosition(pipeSpan.endA, out var hit, 2f, filter) && NavMesh.SamplePosition(pipeSpan.endB, out var hit2, 2f, filter) && !(Mathf.Abs(hit.position.y - pipeSpan.endA.y) > 1.2f) && !(Mathf.Abs(hit2.position.y - pipeSpan.endB.y) > 1.2f))
				{
					GameObject gameObject = new GameObject("PipeNavLink_" + i);
					gameObject.transform.SetParent(mapRoot.transform, worldPositionStays: false);
					gameObject.transform.localPosition = Vector3.zero;
					gameObject.transform.localRotation = Quaternion.identity;
					gameObject.transform.localScale = Vector3.one;
					NavMeshLink navMeshLink = gameObject.AddComponent<NavMeshLink>();
					navMeshLink.startPoint = gameObject.transform.InverseTransformPoint(hit.position);
					navMeshLink.endPoint = gameObject.transform.InverseTransformPoint(hit2.position);
					navMeshLink.bidirectional = true;
					navMeshLink.width = 1f;
					navMeshLink.agentTypeID = 0;
					navMeshLink.area = NavMesh.GetAreaFromName("Jump");
					_ladderLinks.Add(gameObject);
					num++;
				}
			}
			return num;
		}

		public static float? Bake(GameObject mapRoot, float? groundY = null, bool useGoldSrcSpawnProbes = false, string sceneId = null)
		{
			UsesGoldSrcSpawnProbes = useGoldSrcSpawnProbes;
			IsReady = false;
			ClearLadderLinks();
			ClearThickenColliders();
			ClearPipeFills();
			RestorePipeWalls();
			if (mapRoot == null)
			{
				Debug.LogWarning("[MapNavMeshBaker] mapRoot 为空 —— 跳过烘焙，BOT 走直线降级");
				return groundY;
			}
			try
			{
				if (_surface != null && _surface.gameObject == mapRoot)
				{
					UnityEngine.Object.DestroyImmediate(_surface);
				}
				_surface = mapRoot.AddComponent<NavMeshSurface>();
				_surface.collectObjects = CollectObjects.Children;
				_surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
				_surface.layerMask = ~LayerMask.GetMask("MinimapHidden");
				_surface.BuildNavMesh();
				BuildLadderLinks(mapRoot);
				BuildPipeLinks(mapRoot, sceneId);
				int num = 0;
				Collider[] componentsInChildren = mapRoot.GetComponentsInChildren<Collider>(includeInactive: false);
				if (componentsInChildren.Length != 0)
				{
					Bounds bounds = componentsInChildren[0].bounds;
					Collider[] array = componentsInChildren;
					foreach (Collider collider in array)
					{
						bounds.Encapsulate(collider.bounds);
					}
					float num2 = (groundY.HasValue ? groundY.Value : (bounds.min.y + 1f));
					Vector3[] array2 = new Vector3[5]
					{
						new Vector3(bounds.center.x, num2, bounds.center.z),
						new Vector3(bounds.center.x - bounds.extents.x * 0.5f, num2, bounds.center.z),
						new Vector3(bounds.center.x + bounds.extents.x * 0.5f, num2, bounds.center.z),
						new Vector3(bounds.center.x, num2, bounds.center.z - bounds.extents.z * 0.5f),
						new Vector3(bounds.center.x, num2, bounds.center.z + bounds.extents.z * 0.5f)
					};
					for (int i = 0; i < array2.Length; i++)
					{
						if (NavMesh.SamplePosition(array2[i], out var hit, 12f, -1) && Mathf.Abs(hit.position.y - num2) < 3f)
						{
							num++;
						}
					}
				}
				IsReady = num >= 3;
				if (IsReady || useGoldSrcSpawnProbes)
				{
					BuildIslandData();
				}
				List<Vector3> samples;
				if (!IsReady && useGoldSrcSpawnProbes && groundY.HasValue && _triIsland != null && (float)_mainTriCount >= (float)_totalTriCount * 0.05f)
				{
					samples = new List<Vector3>();
					Transform[] componentsInChildren2 = mapRoot.GetComponentsInChildren<Transform>(includeInactive: true);
					foreach (Transform transform in componentsInChildren2)
					{
						if (!(transform.parent == null) && !(transform.parent.name != "GoldSrcSpawns") && NavMesh.SamplePosition(transform.position, out var sample, 2f, -1) && !(sample.position.y > transform.position.y + 0.35f) && IsOnMainIsland(sample.position) && !samples.Exists((Vector3 point) => (point - sample.position).sqrMagnitude < 1f))
						{
							samples.Add(sample.position);
						}
					}
					float num3 = groundY.Value;
					int num4 = CountLayer(num3);
					if (num4 < 3)
					{
						foreach (Vector3 item in samples)
						{
							int num5 = CountLayer(item.y);
							if (num5 > num4)
							{
								num3 = item.y;
								num4 = num5;
							}
						}
					}
					IsReady = num4 >= 3;
					if (IsReady)
					{
						groundY = num3;
					}
					Debug.Log($"[MapNavMeshBaker] GoldSrc 主岛出生探针: {num4}/{samples.Count} 地面锚点={groundY:F3}");
				}
				Debug.Log("[MapNavMeshBaker] " + (IsReady ? "✅ NavMesh 烘焙完成" : "⚠\ufe0f 地面层网面不足") + " " + string.Format("(probeY={0} 命中 {1}/5) —— BOT 寻路{2}", groundY.HasValue ? "anchor" : "auto", num, IsReady ? "启用" : "降级直线移动"));
				return groundY;
				int CountLayer(float y)
				{
					return samples.FindAll((Vector3 point) => Mathf.Abs(point.y - y) <= 0.8f).Count;
				}
			}
			catch (Exception ex)
			{
				Debug.LogError("[MapNavMeshBaker] 烘焙异常（BOT 将降级直线移动）: " + ex.Message);
				IsReady = false;
				return groundY;
			}
		}

		public static Vector3 WarpToNavMesh(Vector3 pos)
		{
			if (!IsReady)
			{
				return pos;
			}
			if (NavMesh.SamplePosition(pos, out var hit, 2f, -1))
			{
				return hit.position;
			}
			if (NavMesh.SamplePosition(pos + Vector3.down * 1.5f, out var hit2, 3f, -1))
			{
				return hit2.position;
			}
			return pos;
		}

		private static int FindRoot(int[] parent, int x)
		{
			while (parent[x] != x)
			{
				parent[x] = parent[parent[x]];
				x = parent[x];
			}
			return x;
		}

		private static long CellKey(int cx, int cz)
		{
			return ((long)cx << 32) ^ (uint)cz;
		}

		private static void BuildIslandData()
		{
			try
			{
				NavMeshTriangulation navMeshTriangulation = NavMesh.CalculateTriangulation();
				_nv = navMeshTriangulation.vertices;
				_nt = navMeshTriangulation.indices;
				int num = (_totalTriCount = _nt.Length / 3);
				if (num == 0)
				{
					_triIsland = null;
					return;
				}
				int[] array = new int[num];
				for (int i = 0; i < num; i++)
				{
					array[i] = i;
				}
				Dictionary<Vector3Int, int> vertIds = new Dictionary<Vector3Int, int>(4096);
				int[] array2 = new int[num * 3];
				for (int j = 0; j < num * 3; j++)
				{
					array2[j] = NextVid(_nv[_nt[j]]);
				}
				Dictionary<long, int> dictionary = new Dictionary<long, int>(num * 3);
				for (int k = 0; k < num; k++)
				{
					for (int l = 0; l < 3; l++)
					{
						int num2 = array2[k * 3 + l];
						int num3 = array2[k * 3 + (l + 1) % 3];
						long key = ((num2 < num3) ? (((long)num2 << 32) | (uint)num3) : (((long)num3 << 32) | (uint)num2));
						if (dictionary.TryGetValue(key, out var value))
						{
							int num4 = FindRoot(array, k);
							int num5 = FindRoot(array, value);
							if (num4 != num5)
							{
								array[num5] = num4;
							}
						}
						else
						{
							dictionary[key] = k;
						}
					}
				}
				Dictionary<int, int> dictionary2 = new Dictionary<int, int>();
				for (int m = 0; m < num; m++)
				{
					int key2 = FindRoot(array, m);
					dictionary2.TryGetValue(key2, out var value2);
					dictionary2[key2] = value2 + 1;
				}
				int num6 = -1;
				int num7 = -1;
				foreach (KeyValuePair<int, int> item in dictionary2)
				{
					if (item.Value > num7)
					{
						num7 = item.Value;
						num6 = item.Key;
					}
				}
				_triIsland = new int[num];
				for (int n = 0; n < num; n++)
				{
					_triIsland[n] = ((FindRoot(array, n) != num6) ? 1 : 0);
				}
				_mainTriCount = num7;
				_triGrid.Clear();
				for (int num8 = 0; num8 < num; num8++)
				{
					Vector3 vector = _nv[_nt[num8 * 3]];
					Vector3 vector2 = _nv[_nt[num8 * 3 + 1]];
					Vector3 vector3 = _nv[_nt[num8 * 3 + 2]];
					Vector3 vector4 = (vector + vector2 + vector3) / 3f;
					long key3 = CellKey(Mathf.FloorToInt(vector4.x / 8f), Mathf.FloorToInt(vector4.z / 8f));
					if (!_triGrid.TryGetValue(key3, out var value3))
					{
						value3 = new List<int>(16);
						_triGrid[key3] = value3;
					}
					value3.Add(num8);
				}
				Debug.Log($"[MapNavMeshBaker] NavMesh 连通岛: 三角 {num}，主岛 {num7} 个" + $"（{(float)num7 * 100f / (float)Mathf.Max(1, num):0}%）—— 封闭房间/孤岛不再作为出生点");
				int NextVid(Vector3 p)
				{
					Vector3Int key4 = new Vector3Int(Mathf.RoundToInt(p.x / 0.05f), Mathf.RoundToInt(p.y / 0.05f), Mathf.RoundToInt(p.z / 0.05f));
					if (!vertIds.TryGetValue(key4, out var value4))
					{
						value4 = vertIds.Count;
						vertIds[key4] = value4;
					}
					return value4;
				}
			}
			catch (Exception ex)
			{
				_triIsland = null;
				Debug.LogWarning("[MapNavMeshBaker] NavMesh 连通岛分析失败（跳过封闭空间检查）: " + ex.Message);
			}
		}

		public static Vector3[] GetMainIslandSpawnPoints(int count, float groundY, float minSpacing = 8f)
		{
			if (_triIsland == null || _totalTriCount == 0)
			{
				return null;
			}
			if ((float)_mainTriCount < (float)_totalTriCount * 0.3f)
			{
				Debug.LogWarning($"[MapNavMeshBaker] ⚠ 主岛仅占 {_mainTriCount}/{_totalTriCount}，" + "不用于出生点采样（NavMesh 可能被墙体碰撞缺失切碎）");
				return null;
			}
			List<Vector3> list = new List<Vector3>(_mainTriCount);
			for (int i = 0; i < _triIsland.Length; i++)
			{
				if (_triIsland[i] == 0)
				{
					Vector3 vector = _nv[_nt[i * 3]];
					Vector3 vector2 = _nv[_nt[i * 3 + 1]];
					Vector3 vector3 = _nv[_nt[i * 3 + 2]];
					Vector3 item = (vector + vector2 + vector3) / 3f;
					if (!(Mathf.Abs(item.y - groundY) > 0.8f) && !(Mathf.Min(Vector3.Distance(vector, vector2), Mathf.Min(Vector3.Distance(vector2, vector3), Vector3.Distance(vector3, vector))) < 0.8f))
					{
						list.Add(item);
					}
				}
			}
			if (list.Count == 0)
			{
				return null;
			}
			for (int num = list.Count - 1; num > 0; num--)
			{
				int index = UnityEngine.Random.Range(0, num + 1);
				Vector3 value = list[num];
				list[num] = list[index];
				list[index] = value;
			}
			int wallMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			List<Vector3> list2 = new List<Vector3>(count);
			float num2 = minSpacing;
			for (int j = 0; j < 2; j++)
			{
				if (list2.Count >= count)
				{
					break;
				}
				for (int k = 0; k < list.Count; k++)
				{
					if (list2.Count >= count)
					{
						break;
					}
					Vector3 vector4 = list[k];
					bool flag = true;
					for (int l = 0; l < list2.Count; l++)
					{
						if ((list2[l] - vector4).sqrMagnitude < num2 * num2)
						{
							flag = false;
							break;
						}
					}
					if (flag && HasRoofAbove(vector4, wallMask))
					{
						flag = false;
					}
					if (flag)
					{
						list2.Add(vector4);
					}
				}
				num2 *= 0.6f;
			}
			if (list2.Count == 0)
			{
				return null;
			}
			for (int m = 0; m < list2.Count; m++)
			{
				list2[m] = new Vector3(list2[m].x, list2[m].y + 0.05f, list2[m].z);
			}
			Debug.Log($"[MapNavMeshBaker] 主岛采样出生点 {list2.Count}/{count} 个（间距 {minSpacing:0}m 起）");
			return list2.ToArray();
		}

		public static bool IsOnMainIsland(Vector3 pos)
		{
			if (_triIsland == null || _totalTriCount == 0)
			{
				return true;
			}
			if ((float)_mainTriCount < (float)_totalTriCount * 0.05f)
			{
				return true;
			}
			int num = Mathf.FloorToInt(pos.x / 8f);
			int num2 = Mathf.FloorToInt(pos.z / 8f);
			int num3 = -1;
			float num4 = float.MaxValue;
			for (int i = -1; i <= 1; i++)
			{
				for (int j = -1; j <= 1; j++)
				{
					if (!_triGrid.TryGetValue(CellKey(num + i, num2 + j), out var value))
					{
						continue;
					}
					for (int k = 0; k < value.Count; k++)
					{
						int num5 = value[k];
						Vector3 vector = _nv[_nt[num5 * 3]];
						Vector3 vector2 = _nv[_nt[num5 * 3 + 1]];
						Vector3 vector3 = _nv[_nt[num5 * 3 + 2]];
						if (!(Mathf.Abs((vector.y + vector2.y + vector3.y) / 3f - pos.y) > 3f))
						{
							if (PointInTriangleXZ(pos, vector, vector2, vector3))
							{
								return _triIsland[num5] == 0;
							}
							Vector3 vector4 = (vector + vector2 + vector3) / 3f;
							float num6 = (vector4.x - pos.x) * (vector4.x - pos.x) + (vector4.z - pos.z) * (vector4.z - pos.z);
							if (num6 < num4)
							{
								num4 = num6;
								num3 = num5;
							}
						}
					}
				}
			}
			if (num3 >= 0 && num4 <= 4f)
			{
				return _triIsland[num3] == 0;
			}
			return false;
		}

		private static bool CapsuleBlocked(Vector3 a, Vector3 b, float radius, int mask)
		{
			int num = Physics.OverlapCapsuleNonAlloc(a, b, radius, _spawnBuf, mask, QueryTriggerInteraction.Ignore);
			for (int i = 0; i < num; i++)
			{
				Collider collider = _spawnBuf[i];
				if (!(collider == null) && !BotPerception.IsCharacterCollider(collider))
				{
					return true;
				}
			}
			return false;
		}

		private static bool HasEscapeRoute(Vector3 ground, int wallMask)
		{
			return CountOpenDirections(ground, wallMask, 2.2f) >= 2;
		}

		private static int CountOpenDirections(Vector3 ground, int wallMask, float dist)
		{
			Vector3 vector = ground + Vector3.up * 0.55f;
			int num = 0;
			for (int i = 0; i < 8; i++)
			{
				float f = (float)i * 45f * (MathF.PI / 180f);
				Vector3 vector2 = new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f));
				if (!CapsuleBlocked(vector, vector + vector2 * dist, 0.38f, wallMask))
				{
					num++;
				}
			}
			return num;
		}

		private static bool IsEnclosedSpot(Vector3 ground, int wallMask)
		{
			Vector3 origin = ground + Vector3.up * 1f;
			int num = 0;
			for (int i = 0; i < 8; i++)
			{
				float f = (float)i * 45f * (MathF.PI / 180f);
				Vector3 direction = new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f));
				if (Physics.Raycast(origin, direction, 3.2f, wallMask, QueryTriggerInteraction.Ignore))
				{
					num++;
				}
			}
			return num >= 7;
		}

		private static bool HasRoofAbove(Vector3 ground, int wallMask)
		{
			Vector3 vector = ground + Vector3.up * 1.6f;
			Vector3 point = vector + Vector3.up * 6f;
			int num = Physics.OverlapCapsuleNonAlloc(vector, point, 0.12f, _roofBuf, wallMask, QueryTriggerInteraction.Ignore);
			for (int i = 0; i < num; i++)
			{
				Collider collider = _roofBuf[i];
				if (collider != null && collider.bounds.max.y > vector.y + 0.4f)
				{
					return true;
				}
			}
			return false;
		}

		private static bool PointInTriangleXZ(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
		{
			float num = (p.x - b.x) * (a.z - b.z) - (a.x - b.x) * (p.z - b.z);
			float num2 = (p.x - c.x) * (b.z - c.z) - (b.x - c.x) * (p.z - c.z);
			float num3 = (p.x - a.x) * (c.z - a.z) - (c.x - a.x) * (p.z - a.z);
			bool flag = num < -0.0001f || num2 < -0.0001f || num3 < -0.0001f;
			bool flag2 = num > 0.0001f || num2 > 0.0001f || num3 > 0.0001f;
			return !(flag && flag2);
		}

		public static Vector3 ValidateSpawnPoint(Vector3 candidate, float groundY = float.NaN)
		{
			if (TryFindValidatedSpawnPoint(candidate, groundY, out var valid))
			{
				return valid;
			}
			Debug.LogError($"[MapNavMeshBaker] 出生点 ({candidate.x:0.0},{candidate.z:0.0}) " + "螺旋 + 主岛全局扫描均找不到合法点 —— 保持原值（FallGuard 兜底）");
			return candidate;
		}

		public static bool TryValidateSpawnPoint(Vector3 candidate, float groundY, out Vector3 valid)
		{
			if (!IsReady || _triIsland == null || _totalTriCount == 0)
			{
				valid = default(Vector3);
				return false;
			}
			return TryFindValidatedSpawnPoint(candidate, groundY, out valid);
		}

		private static bool TryFindValidatedSpawnPoint(Vector3 candidate, float groundY, out Vector3 valid)
		{
			int wallMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			for (int i = 0; i <= 20; i++)
			{
				float num = (float)i * 1.5f;
				int num2 = ((i == 0) ? 1 : 8);
				for (int j = 0; j < num2; j++)
				{
					float f = (float)j * 45f * (MathF.PI / 180f);
					if (TryStandPointNear((i == 0) ? candidate : (candidate + new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f)) * num), wallMask, groundY, out valid))
					{
						return true;
					}
				}
			}
			if (TryFindMainIslandStandPoint(wallMask, groundY, out valid))
			{
				Debug.LogWarning($"[MapNavMeshBaker] 出生点 ({candidate.x:0.0},{candidate.z:0.0}) 30m 内无合法点 " + $"→ 启用主岛全局兜底点 ({valid.x:0.0},{valid.y:0.0},{valid.z:0.0})");
				return true;
			}
			return false;
		}

		private static bool TryFindMainIslandStandPoint(int wallMask, float groundY, out Vector3 valid)
		{
			valid = default(Vector3);
			if (_triIsland == null || _totalTriCount == 0)
			{
				return false;
			}
			bool flag = false;
			float num = float.NegativeInfinity;
			Vector3 vector = default(Vector3);
			int num2 = Mathf.Max(1, _triIsland.Length / 400);
			for (int i = 0; i < _triIsland.Length; i += num2)
			{
				if (_triIsland[i] != 0)
				{
					continue;
				}
				Vector3 vector2 = _nv[_nt[i * 3]];
				Vector3 vector3 = _nv[_nt[i * 3 + 1]];
				Vector3 vector4 = _nv[_nt[i * 3 + 2]];
				Vector3 probe = (vector2 + vector3 + vector4) / 3f;
				if ((float.IsNaN(groundY) || !(Mathf.Abs(probe.y - groundY) > 0.8f)) && TryStandPointNear(probe, wallMask, groundY, out var valid2))
				{
					float num3 = (float)CountOpenDirections(valid2, wallMask, 4f) * 10f - Mathf.Abs(valid2.y - (float.IsNaN(groundY) ? valid2.y : groundY));
					if (num3 > num)
					{
						num = num3;
						vector = valid2;
						flag = true;
					}
				}
			}
			if (flag)
			{
				valid = vector;
			}
			return flag;
		}

		private static bool TryStandPointNear(Vector3 probe, int wallMask, float groundY, out Vector3 valid)
		{
			Vector3 vector;
			if (IsReady)
			{
				if (!NavMesh.SamplePosition(probe, out var hit, 2f, -1))
				{
					valid = default(Vector3);
					return false;
				}
				if (Vector3.Distance(new Vector3(probe.x, hit.position.y, probe.z), hit.position) > 2.5f || hit.position.y > probe.y + 0.35f || hit.position.y < probe.y - 2.5f)
				{
					valid = default(Vector3);
					return false;
				}
				vector = hit.position;
				if (!IsOnMainIsland(vector))
				{
					valid = default(Vector3);
					return false;
				}
			}
			else
			{
				if (!Physics.Raycast(probe + Vector3.up * 1f, Vector3.down, out var hitInfo, 3f, wallMask, QueryTriggerInteraction.Ignore) || hitInfo.normal.y < 0.7f)
				{
					valid = default(Vector3);
					return false;
				}
				vector = hitInfo.point;
			}
			if (!float.IsNaN(groundY) && Mathf.Abs(vector.y - groundY) > 0.8f)
			{
				valid = default(Vector3);
				return false;
			}
			if (CapsuleBlocked(vector + Vector3.up * 0.45f, vector + Vector3.up * 1.35f, 0.42f, wallMask))
			{
				valid = default(Vector3);
				return false;
			}
			if (!HasEscapeRoute(vector, wallMask))
			{
				valid = default(Vector3);
				return false;
			}
			if (IsEnclosedSpot(vector, wallMask))
			{
				valid = default(Vector3);
				return false;
			}
			if (HasRoofAbove(vector, wallMask))
			{
				valid = default(Vector3);
				return false;
			}
			valid = vector + Vector3.up * 0.05f;
			return true;
		}
	}
}
