/**
 * BotTracerPool.cs
 * ------------------------------------------------------
 * BOT 曳光弹池 —— AI 佣兵开火时画一条 0.06s 的短光线（起点→弹道终点）。
 *
 * 为什么需要：16 个佣兵 BOT 在远处开火，玩家必须能看见"队友在战斗"，
 * 否则 BOT 就像背景板。CF/CS 等 FPS 的曳光弹就是这个作用 ——
 * 一条黄色细线 + 快速淡出，视觉成本低、信息量高。
 *
 * 实现：LineRenderer 槽位池（20 条），零素材依赖 ——
 * 材质用 Unlit/Color（Built-in 内置），线宽 0.02m，寿命到隐藏回收，
 * 满了 FIFO 覆盖最旧一条（与 MuzzleFxPool/ShellEjectPool 同套路）。
 */

using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    public static class BotTracerPool
    {
        private const int Capacity = 20;
        private const float LifeSeconds = 0.06f;   // 曳光弹只闪一瞬

        private class Slot
        {
            public LineRenderer line;
            public float expireAt;
        }

        private static Slot[] _slots;
        private static int _next;
        private static Transform _root;
        private static Material _mat;

        /// <summary>生成一条曳光弹（from→to）。root 为 null 时惰性建隐藏根节点</summary>
        public static void Spawn(Vector3 from, Vector3 to)
        {
            Ensure();

            // 找空槽；全满则 FIFO 覆盖最旧
            Slot slot = null;
            for (int i = 0; i < Capacity; i++)
            {
                int idx = (_next + i) % Capacity;
                if (_slots[idx].expireAt <= Time.time) { slot = _slots[idx]; _next = (idx + 1) % Capacity; break; }
            }
            if (slot == null)
            {
                slot = _slots[_next];
                _next = (_next + 1) % Capacity;
            }

            slot.line.positionCount = 2;
            slot.line.SetPosition(0, from);
            slot.line.SetPosition(1, to);
            slot.line.enabled = true;
            slot.expireAt = Time.time + LifeSeconds;

            // 到期自动关 —— 用协程太贵，槽位复用时旧线已被覆盖，
            // 只需保证"过期未关"的线在下帧被清：挂在根节点上的看门狗 Update 做
            if (_watchdog == null)
            {
                var go = new GameObject("TracerWatchdog");
                go.transform.SetParent(_root, false);
                _watchdog = go.AddComponent<Watchdog>();
            }
        }

        private static Watchdog _watchdog;

        private class Watchdog : MonoBehaviour
        {
            private void Update()
            {
                if (_slots == null) return;
                for (int i = 0; i < Capacity; i++)
                    if (_slots[i].line != null && _slots[i].line.enabled && _slots[i].expireAt <= Time.time)
                        _slots[i].line.enabled = false;
            }
        }

        /// <summary>【2026-12-05】预热 —— 构建期提前建池，避免战斗首秒初始化尖峰</summary>
        public static void Prewarm()
        {
            Ensure();
        }

        private static void Ensure()
        {
            if (_slots != null) return;

            _root = new GameObject("BotTracerPool").transform;
            Object.DontDestroyOnLoad(_root.gameObject);
            int hidden = LayerMask.NameToLayer("MinimapHidden");
            if (hidden >= 0) _root.gameObject.layer = hidden;

            bool urpActive = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            var shader = Shader.Find(urpActive ? "Universal Render Pipeline/Unlit" : "Unlit/Color");
            if (shader == null) shader = Shader.Find("Standard");
            _mat = new Material(shader);
            _mat.hideFlags = HideFlags.HideAndDontSave;
            if (_mat.HasProperty("_Color")) _mat.color = new Color(1f, 0.85f, 0.3f);

            _slots = new Slot[Capacity];
            for (int i = 0; i < Capacity; i++)
            {
                var go = new GameObject("Tracer_" + i);
                go.transform.SetParent(_root, false);
                if (hidden >= 0) go.layer = hidden;
                var lr = go.AddComponent<LineRenderer>();
                lr.material = _mat;
                lr.startWidth = 0.02f;
                lr.endWidth = 0.01f;
                lr.useWorldSpace = true;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.enabled = false;
                _slots[i] = new Slot { line = lr };
            }
        }
    }
}
