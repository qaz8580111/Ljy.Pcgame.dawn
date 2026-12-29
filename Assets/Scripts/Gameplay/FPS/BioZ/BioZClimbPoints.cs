using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public static class BioZClimbPoints
	{
		private static readonly List<Vector3> _points = new List<Vector3>(32);

		public static IReadOnlyList<Vector3> Points => _points;

		public static int Count => _points.Count;

		public static void Register(Vector3 pos)
		{
			_points.Add(pos);
		}

		public static void RegisterRange(IEnumerable<Vector3> pts)
		{
			_points.AddRange(pts);
		}

		public static void Clear()
		{
			_points.Clear();
		}

		public static Vector3? Nearest(Vector3 from, float maxDist)
		{
			Vector3 value = Vector3.zero;
			float num = maxDist;
			bool flag = false;
			for (int i = 0; i < _points.Count; i++)
			{
				float num2 = Vector3.Distance(from, _points[i]);
				if (num2 < num)
				{
					num = num2;
					value = _points[i];
					flag = true;
				}
			}
			if (!flag)
			{
				return null;
			}
			return value;
		}
	}
}
