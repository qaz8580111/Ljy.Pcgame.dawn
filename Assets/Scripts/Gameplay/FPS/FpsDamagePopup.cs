/**
 * FpsDamagePopup.cs
 * ------------------------------------------------------
 * 【2026-12-02 用户需求】命中伤害飘字 —— 击中僵尸后在其命中点上方弹出数值，
 * 上浮 + 淡出 ~0.9s 后自动销毁。
 * 【2026-12-14 用户需求】普通=白小字 / 暴击=红大字 / 持续=黄中字；
 * 只显示本地玩家自己造成的伤害，BOT/其他来源不弹字。
 *
 * 实现取舍：
 *   · 用 TextMesh（世界空间文字）而不是 Canvas/UI —— 无需 EventSystem、无 Canvas 重建开销，
 *     20+ 僵尸高频命中时更轻；字体用内置 LegacyRuntime.ttf（项目中已在多处使用）。
 *   · 每次命中生成一个独立 GameObject（不挂到僵尸身上）—— 僵尸被打死后飘字仍能自然播完。
 *   · 摄像机 billboard，永远面向玩家。
 */

using System.Collections;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    public class FpsDamagePopup : MonoBehaviour
    {
        /// <summary>【2026-12-14 用户需求】伤害飘字类型：普通白小字 / 暴击红大字 / 持续黄中字</summary>
        public enum DamageKind { Normal, Critical, OverTime }

        private const float Life = 0.9f;
        private const float Rise = 1.1f;
        private const int MaxPool = 32;   // 【2026-12-05】飘字对象池上限

        private TextMesh _text;
        private float _bornAt;
        private float _life = Life;   // 【2026-12-11】本条存活时长：技能名标签比伤害数字停留更久
        private Vector3 _startPos;
        private Color _baseColor;

        // ---- 【2026-12-05 优化】对象池 + 字体/相机缓存 ----
        // 旧版每次高伤害命中 new GameObject + Resources.GetBuiltinResource + 每帧 Camera.main，
        // 尸潮密集命中时分配与查找开销可观。现在复用飘字对象，字体与相机各缓存一份。
        private static readonly System.Collections.Generic.List<FpsDamagePopup> _pool =
            new System.Collections.Generic.List<FpsDamagePopup>(MaxPool);
        private static Font _cachedFont;
        private static Camera _cachedCam;

        private static Font PopupFont
        {
            get
            {
                if (_cachedFont == null) _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return _cachedFont;
            }
        }

        private static Camera PopupCamera
        {
            get
            {
                if (_cachedCam == null) _cachedCam = Camera.main;
                return _cachedCam;
            }
        }

        /// <summary>在命中点生成一条伤害飘字（worldPos 为射线命中点）。
        /// 【2026-12-14 用户需求】普通伤害=白色小字；暴击（爆头）=红色大字（沿用原样式）；
        /// 持续伤害（火区/疫苗雾/光环 tick）=黄色中字。
        /// 调用方只应为"本地玩家造成的伤害"调用本方法 —— 别人的伤害不显示在玩家屏幕上。</summary>
        public static FpsDamagePopup Spawn(Vector3 worldPos, float amount, DamageKind kind)
        {
            if (amount <= 0.01f) return null;

            FpsDamagePopup p = Rent(out GameObject go, out TextMesh t);

            go.transform.position = worldPos + Vector3.up * 0.25f;
            t.text = Mathf.RoundToInt(amount).ToString();
            t.font = PopupFont;
            switch (kind)
            {
                case DamageKind.Critical:
                    t.fontSize = 96;
                    t.characterSize = 0.064f;
                    t.color = new Color(0.82f, 0.12f, 0.04f, 1f);   // 原暴击深红橙，保持不变
                    break;
                case DamageKind.OverTime:
                    t.fontSize = 76;
                    t.characterSize = 0.054f;
                    t.color = new Color(1f, 0.78f, 0.12f, 1f);
                    break;
                default:
                    t.fontSize = 56;
                    t.characterSize = 0.040f;
                    t.color = Color.white;
                    break;
            }
            t.anchor = TextAnchor.MiddleCenter;
            t.alignment = TextAlignment.Center;
            t.fontStyle = FontStyle.Bold;

            p._bornAt = Time.time;
            p._life = Life;
            p._startPos = go.transform.position;
            p._baseColor = t.color;
            return p;
        }

        /// <summary>
        /// 【2026-12-11 技能可见化】技能名飘字（狂暴疾行 / 狂暴 / 践踏）——
        /// 与伤害数字共用对象池、字体与相机缓存，不额外建材质；停留时间略长于伤害数字。
        /// </summary>
        public static FpsDamagePopup SpawnLabel(Vector3 worldPos, string text, Color color, float charSize = 0.042f)
        {
            if (string.IsNullOrEmpty(text)) return null;

            FpsDamagePopup p = Rent(out GameObject go, out TextMesh t);

            go.transform.position = worldPos;
            t.text = text;
            t.font = PopupFont;
            t.fontSize = 72;
            t.characterSize = charSize;
            t.color = color;
            t.anchor = TextAnchor.MiddleCenter;
            t.alignment = TextAlignment.Center;
            t.fontStyle = FontStyle.Bold;

            p._bornAt = Time.time;
            p._life = 1.2f;
            p._startPos = go.transform.position;
            p._baseColor = color;
            return p;
        }

        /// <summary>从对象池取一条飘字（无可用则新建并绑定 TextMesh）—— Spawn/SpawnLabel 共用</summary>
        private static FpsDamagePopup Rent(out GameObject go, out TextMesh t)
        {
            FpsDamagePopup p = null;
            for (int i = _pool.Count - 1; i >= 0; i--)
            {
                if (_pool[i] == null) { _pool.RemoveAt(i); continue; }   // 场景卸载销毁的槽位
                p = _pool[i];
                _pool.RemoveAt(i);
                break;
            }

            if (p != null)
            {
                go = p.gameObject;
                t = p._text;
                go.SetActive(true);
                return p;
            }

            go = new GameObject("DmgPopup");
            t = go.AddComponent<TextMesh>();
            var mp = go.GetComponent<MeshRenderer>();
            if (mp != null) mp.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            p = go.AddComponent<FpsDamagePopup>();
            p._text = t;
            return p;
        }

        /// <summary>
        /// 【2026-12-06 卡顿优化】首次渲染预热 —— 生成一条飘字渲染 1 帧后隐藏回池，
        /// 把 TextMesh 字体图集生成 + 材质 Shader 首次编译提前到加载遮罩期间。
        /// </summary>
        public static IEnumerator PrewarmRoutine(Vector3 position)
        {
            // 【2026-12-14】三种字号各预热一条：普通（56）/ 暴击（96）/ 持续（76）
            FpsDamagePopup normal = Spawn(position, 120f, DamageKind.Normal);
            FpsDamagePopup crit = Spawn(position, 120f, DamageKind.Critical);
            FpsDamagePopup dot = Spawn(position, 120f, DamageKind.OverTime);
            // 【2026-12-11】技能名标签的中文字形也要进字体图集，否则首次放技能才建图集 = 卡一下
            FpsDamagePopup label = SpawnLabel(position, "狂暴疾行践踏", Color.white);
            if (normal != null) normal._text.text = "0123456789";
            if (crit != null) crit._text.text = "0123456789";
            if (dot != null) dot._text.text = "0123456789";
            yield return null;

            RecyclePrewarmed(normal);
            RecyclePrewarmed(crit);
            RecyclePrewarmed(dot);
            if (label != null)
            {
                label.gameObject.SetActive(false);
                if (!_pool.Contains(label) && _pool.Count < MaxPool) _pool.Add(label);
            }
        }

        private static void RecyclePrewarmed(FpsDamagePopup p)
        {
            if (p == null) return;
            p.gameObject.SetActive(false);
            if (!_pool.Contains(p) && _pool.Count < MaxPool) _pool.Add(p);
        }

        private void Update()
        {
            float k = (Time.time - _bornAt) / Mathf.Max(0.01f, _life);
            if (k >= 1f)
            {
                // 回收而不是销毁 —— 下次高伤害命中直接复用
                if (_pool.Count < MaxPool)
                {
                    gameObject.SetActive(false);
                    _pool.Add(this);
                }
                else
                {
                    Destroy(gameObject);
                }
                return;
            }
            // 上浮（先快后慢）+ 末段淡出
            transform.position = _startPos + Vector3.up * (Rise * Mathf.Sqrt(k));
            Camera cam = PopupCamera;
            if (cam != null)
            {
                transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, Vector3.up);
            }
            if (_text != null)
            {
                Color c = _baseColor;
                c.a = 1f - Mathf.Clamp01((k - 0.55f) / 0.45f);
                _text.color = c;
            }
        }
    }
}
