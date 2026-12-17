/**
 * ZombieFx.cs
 * ------------------------------------------------------
 * 僵尸专用轻量特效 —— 受击血雾 / 母体践踏扬尘
 *
 * 为什么用运行时粒子系统而不是美术资源：
 *   命中反馈只需要"红色飞溅"和"地面扬尘"两点，引一套粒子贴图/预制体
 *   不如一个共享材质 + 程序化圆点贴图省事，也不会让新僵尸模型依赖额外资产。
 *   全局只建一次（DontDestroyOnLoad），所有僵尸共享，手动 Emit 控制数量。
 */

using System.Collections;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    public static class ZombieFx
    {
        private static ParticleSystem _ps;
        private static ParticleSystem _psRise;   // 【2026-12-04】无重力上升粒子系统（火焰/蒸汽专用）
        private static Texture2D _dot;

        /// <summary>受击血雾 —— point 命中点，normal 命中面法线（决定飞溅主方向）</summary>
        public static void Blood(Vector3 point, Vector3 normal, int count = 8, float scale = 1f)
        {
            Ensure();
            if (_ps == null) return;

            Vector3 n = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
            for (int i = 0; i < count; i++)
            {
                var p = new ParticleSystem.EmitParams
                {
                    position = point + Random.insideUnitSphere * 0.05f,
                    velocity = (n * 0.7f + Random.insideUnitSphere * 0.9f).normalized
                               * Random.Range(1.6f, 3.6f),
                    startLifetime = Random.Range(0.3f, 0.55f),
                    startSize = Random.Range(0.05f, 0.11f) * scale,
                    startColor = new Color(0.5f, 0.03f, 0.02f, 1f)
                };
                _ps.Emit(p, 1);
            }
        }

        /// <summary>母体践踏 —— 沿地面向外的扬尘环（2026-12-11 粒子量与亮度上调，践踏要一眼看见）</summary>
        public static void Stomp(Vector3 center, int count = 90)
        {
            Ensure();
            if (_ps == null) return;

            for (int i = 0; i < count; i++)
            {
                float ang = i * Mathf.PI * 2f / count + Random.Range(-0.05f, 0.05f);
                Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                var p = new ParticleSystem.EmitParams
                {
                    position = center + dir * 0.35f + Vector3.up * 0.08f,
                    velocity = dir * Random.Range(5.5f, 9f) + Vector3.up * Random.Range(0.5f, 1.4f),
                    startLifetime = Random.Range(0.35f, 0.6f),
                    startSize = Random.Range(0.2f, 0.38f),
                    // 偏暖红而非灰棕 —— 与普通爆炸尘土区分，明确"这是母体的践踏"
                    startColor = new Color(0.72f, 0.40f, 0.22f, 0.92f)
                };
                _ps.Emit(p, 1);
            }
        }

        /// <summary>
        /// 【2026-12-11 技能可见化】技能触发爆发 —— 脚下向上外喷的叠加材质粒子。
        /// 进化级 / 母体的 G 加速、母体狂暴、践踏都用它，保证没有专属美术资源也能一眼看出"它放技能了"。
        /// color 传档位识别色：进化=紫、母体=金、狂暴/践踏=红。
        /// </summary>
        public static void SkillBurst(Vector3 center, Color color, int count = 20, float scale = 1f)
        {
            Ensure();
            if (_psRise == null) return;

            count = Mathf.Max(1, count);
            for (int i = 0; i < count; i++)
            {
                float ang = i * Mathf.PI * 2f / count + Random.Range(-0.15f, 0.15f);
                Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                var p = new ParticleSystem.EmitParams
                {
                    position = center + dir * 0.28f * scale + Vector3.up * 0.2f,
                    velocity = dir * Random.Range(1.6f, 3.4f) * scale
                               + Vector3.up * Random.Range(1.8f, 3.6f) * scale,
                    startLifetime = Random.Range(0.32f, 0.55f),
                    startSize = Random.Range(0.10f, 0.22f) * scale,
                    startColor = color
                };
                _psRise.Emit(p, 1);
            }
        }

        /// <summary>
        /// 【2026-12-04 投掷物改制】程序化爆炸特效 —— 火光球 + 上飘烟 + 地面尘环。
        /// 替代旧版"血雾冒充爆炸"：手雷/燃烧瓶炸点观感为橙色火团快速膨胀、
        /// 灰烟滞留上飘、地面向外卷起尘环。scale=1 为手雷标准当量。
        /// </summary>
        public static void Explosion(Vector3 center, float scale = 1f)
        {
            Ensure();
            if (_ps == null) return;

            // 火光：橙黄粒子球，偏上快速喷发（爆炸主体，一瞬即逝）
            for (int i = 0; i < 28; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.8f + 0.3f;   // 压向半球偏上
                var p = new ParticleSystem.EmitParams
                {
                    position = center + Random.insideUnitSphere * 0.12f * scale,
                    velocity = dir.normalized * Random.Range(3.5f, 8f) * scale,
                    startLifetime = Random.Range(0.15f, 0.35f),
                    startSize = Random.Range(0.22f, 0.5f) * scale,
                    startColor = new Color(1f, Random.Range(0.45f, 0.65f), 0.06f, 1f)
                };
                _ps.Emit(p, 1);
            }

            // 烟：深灰慢速上飘，滞留感
            for (int i = 0; i < 14; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) + 0.4f;
                var p = new ParticleSystem.EmitParams
                {
                    position = center + Random.insideUnitSphere * 0.2f * scale,
                    velocity = dir.normalized * Random.Range(1f, 2.6f) * scale,
                    startLifetime = Random.Range(0.6f, 1.1f),
                    startSize = Random.Range(0.3f, 0.6f) * scale,
                    startColor = new Color(0.24f, 0.22f, 0.2f, 0.75f)
                };
                _ps.Emit(p, 1);
            }

            // 地面尘环：贴地向外的冲击波尘土
            Stomp(center, Mathf.RoundToInt(44f * scale));
        }

        /// <summary>
        /// 【2026-12-04 区域持续动画】火焰舔舐粒子 —— 区域内持续上升的火苗/蒸汽。
        /// 燃烧瓶火焰区（橙）/疫苗绿烟（绿）/烟幕灰汽每结算 tick 调用一次。
        /// 走专用无重力系统 _psRise：主系统 gravityModifier=1.4 是为血雾设计的，
        /// 火苗上升 0.2s 就被拽落 = 观感"没有燃烧动画"的根因。
        /// </summary>
        public static void Flame(Vector3 center, float radius, Color c, int count = 10)
        {
            Ensure();
            if (_psRise == null) return;

            for (int i = 0; i < count; i++)
            {
                Vector2 r = Random.insideUnitCircle * radius;
                var p = new ParticleSystem.EmitParams
                {
                    position = center + new Vector3(r.x, 0.15f, r.y),
                    velocity = new Vector3(Random.Range(-0.3f, 0.3f),
                                           Random.Range(2.0f, 3.8f),
                                           Random.Range(-0.3f, 0.3f)),
                    startLifetime = Random.Range(0.55f, 1.0f),
                    startSize = Random.Range(0.3f, 0.7f),   // 放大一档 —— 大面积区域上也能看清
                    startColor = c
                };
                _psRise.Emit(p, 1);
            }
        }

        /// <summary>
        /// 【2026-12-06 卡顿优化】首次创建/首次渲染预热 —— Ensure 会建两套 ParticleSystem +
        /// Shader.Find + new Material + 程序化 32×32 贴图，第一次血雾/践踏/火焰（感染爆发）
        /// 才执行会造成尖峰。加载遮罩期间先建好并各 Emit 一帧，再 Clear 掉预热粒子。
        /// </summary>
        public static IEnumerator PrewarmRoutine(Vector3 position)
        {
            Ensure();
            if (_ps == null) yield break;

            Blood(position, Vector3.up, 2, 0.5f);
            Flame(position, 0.25f, new Color(1f, 0.55f, 0.15f, 1f), 2);
            yield return null;
            yield return null;
            if (_ps != null) _ps.Clear();
            if (_psRise != null) _psRise.Clear();
        }

        private static void Ensure()
        {
            if (_ps != null) return;

            var go = new GameObject("[ZombieFx]");
            Object.DontDestroyOnLoad(go);

            _ps = go.AddComponent<ParticleSystem>();
            var main = _ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 0.45f;
            main.startSpeed = 0f;
            main.startSize = 0.09f;
            main.gravityModifier = 1.4f;
            main.maxParticles = 600;

            var emission = _ps.emission;
            emission.enabled = false;   // 全部走手动 Emit，不自动喷

            var shape = _ps.shape;
            shape.enabled = false;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.material = CreateMaterial();

            _ps.Play();   // 只有 Play 状态粒子才会推进模拟

            // 【2026-12-04】上升粒子系统 —— 无重力（火苗/蒸汽持续上升不被拽落），
            // 与主系统同材质同贴图，挂在同一节点下共享剔除与生命周期
            var riseGo = new GameObject("[ZombieFx_Rise]");
            riseGo.transform.SetParent(go.transform, worldPositionStays: false);
            _psRise = riseGo.AddComponent<ParticleSystem>();
            var rMain = _psRise.main;
            rMain.playOnAwake = false;
            rMain.simulationSpace = ParticleSystemSimulationSpace.World;
            rMain.startLifetime = 0.7f;
            rMain.startSpeed = 0f;
            rMain.startSize = 0.2f;
            rMain.gravityModifier = 0f;          // 关键差异：火苗持续上升
            rMain.maxParticles = 500;
            var rEmission = _psRise.emission;
            rEmission.enabled = false;
            var rShape = _psRise.shape;
            rShape.enabled = false;
            var rRenderer = riseGo.GetComponent<ParticleSystemRenderer>();
            rRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            // 【2026-12-04】火焰/蒸汽用叠加混合（Additive）—— 橙红叠亮观感像火，
            // 半透明 Alpha Blended 在亮背景上会被"漂白"而看不见
            rRenderer.material = CreateFireMaterial();
            _psRise.Play();
        }

        /// <summary>叠加混合粒子材质 —— 火焰/蒸汽专用（Alpha Blended 亮背景不可见）</summary>
        private static Material CreateFireMaterial()
        {
            // 【2026-12-05 修"爆炸/火焰看不到"】按当前渲染管线选 shader：
            // URP 下 Legacy/Particles 不会被正确绘制（常表现为完全不可见），
            // 必须优先用 URP 的 Particles/Unlit，否则手雷爆炸、燃烧瓶火苗都像"没播动画"。
            Shader shader = null;
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null)
            {
                shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            }
            if (shader == null) shader = Shader.Find("Legacy Shaders/Particles/Additive");
            if (shader == null) shader = Shader.Find("Particles/Additive");
            if (shader == null) return CreateMaterial();
            var mat = new Material(shader);
            var tex = DotTexture();
            mat.mainTexture = tex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_TintColor")) mat.SetColor("_TintColor", Color.white);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            return mat;
        }

        private static Material CreateMaterial()
        {
            Shader shader = null;
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null)
            {
                shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            }
            // Built-in 管线下的老牌粒子着色器；缺失时退 Sprites/Default 保底显示
            if (shader == null) shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");

            var mat = new Material(shader);
            var tex = DotTexture();
            mat.mainTexture = tex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_TintColor")) mat.SetColor("_TintColor", Color.white);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            return mat;
        }

        /// <summary>程序化柔边圆点 —— 免去外部粒子贴图依赖</summary>
        private static Texture2D DotTexture()
        {
            if (_dot != null) return _dot;

            const int size = 32;
            _dot = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    a *= a;
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            _dot.SetPixels32(px);
            _dot.Apply();
            return _dot;
        }
    }
}
