using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Dawn.Gameplay.FPS
{
	public static class BioZClimbPointScanner
	{
		public static int Scan(Bounds mapBounds, float groundY)
		{
			BioZClimbPoints.Clear();
			List<Vector3> list = new List<Vector3>(24);
			int layerMask = ~LayerMask.GetMask("MinimapHidden", "ViewModel");
			Vector3 min = mapBounds.min;
			Vector3 max = mapBounds.max;
			for (float num = min.x + 3f; num < max.x - 3f; num += 5f)
			{
				if (list.Count >= 24)
				{
					break;
				}
				for (float num2 = min.z + 3f; num2 < max.z - 3f; num2 += 5f)
				{
					if (list.Count >= 24)
					{
						break;
					}
					if (!NavMesh.SamplePosition(new Vector3(num, groundY + 0.3f, num2), out var hit, 1.5f, -1))
					{
						continue;
					}
					Vector3 position = hit.position;
					bool flag = false;
					for (int i = 0; i < list.Count; i++)
					{
						if (Vector3.Distance(list[i], position) < 4f)
						{
							flag = true;
							break;
						}
					}
					if (flag)
					{
						continue;
					}
					for (int j = 0; j < 4; j++)
					{
						Vector3 vector = j switch
						{
							2 => Vector3.right, 
							1 => Vector3.back, 
							0 => Vector3.forward, 
							_ => Vector3.left, 
						};
						if (Physics.Raycast(position + Vector3.up * 1f, vector, out var hitInfo, 3f, layerMask, QueryTriggerInteraction.Ignore) && !(Vector3.Dot(hitInfo.normal, -vector) < 0.7f) && Physics.Raycast(hitInfo.point + hitInfo.normal * 0.5f + Vector3.up * 4.5f, Vector3.down, out var hitInfo2, 5.5f, layerMask, QueryTriggerInteraction.Ignore) && !(hitInfo2.normal.y < 0.7f))
						{
							float num3 = hitInfo2.point.y - position.y;
							if (!(num3 < 1.2f) && !(num3 > 3.5f) && (NavMesh.SamplePosition(hitInfo2.point + Vector3.up * 0.3f, out var _, 1.2f, -1) || !(hitInfo2.distance <= 0.01f)))
							{
								list.Add(position);
								break;
							}
						}
					}
				}
			}
			BioZClimbPoints.RegisterRange(list);
			Debug.Log($"[BioZ] 跳跃点扫描完成：{list.Count} 个（bounds {mapBounds.size.x:0}×{mapBounds.size.z:0}m，groundY={groundY:0.0}）");
			return list.Count;
		}
	}
}
