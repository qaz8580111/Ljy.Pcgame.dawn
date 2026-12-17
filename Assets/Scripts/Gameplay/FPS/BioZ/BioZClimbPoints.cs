/**
 * BioZClimbPoints.cs
 * ------------------------------------------------------
 * 跳跃点注册表（PRD v1.1 §3.2 "NavMesh + 跳跃点标记"）——
 * 场景构建器在低墙/平台边缘预计算"可上墙点位"注册进来，
 * 僵尸卡死时优先奔向最近的跳跃点翻越（CheckStuck 消费）。
 *
 * 为什么用静态表而不是组件：跳跃点是纯数据（一组世界坐标），
 * 跨场景重建生命周期由 Clear/Register 成对管理（构建器协程负责），
 * 避免为几十个 Vector3 建 GameObject。
 */

using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    public static class BioZClimbPoints
    {
        static readonly List<Vector3> _points = new List<Vector3>(32);

        public static IReadOnlyList<Vector3> Points => _points;
        public static int Count => _points.Count;

        /// <summary>场景构建器注册（重建场景前先 Clear）</summary>
        public static void Register(Vector3 pos) => _points.Add(pos);
        public static void RegisterRange(IEnumerable<Vector3> pts) => _points.AddRange(pts);
        public static void Clear() => _points.Clear();

        /// <summary>最近跳跃点（maxDist 内；无 = null）—— 僵尸卡死翻越决策调用</summary>
        public static Vector3? Nearest(Vector3 from, float maxDist)
        {
            Vector3 best = Vector3.zero;
            float bestD = maxDist;
            bool found = false;
            for (int i = 0; i < _points.Count; i++)
            {
                float d = Vector3.Distance(from, _points[i]);
                if (d < bestD) { bestD = d; best = _points[i]; found = true; }
            }
            return found ? best : (Vector3?)null;
        }
    }
}
