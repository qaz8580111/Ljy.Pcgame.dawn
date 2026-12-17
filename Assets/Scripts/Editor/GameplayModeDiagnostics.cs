/**
 * GameplayModeDiagnostics.cs
 * ------------------------------------------------------
 * Editor 玩法模式诊断 —— 一键对账"注册表里有哪些玩法 × 每个故事声明了哪种玩法"
 *
 * 排查场景：
 *   - 故事在列表里消失/不可用 → 看它的 gameplayMode 是否已注册
 *   - 新增玩法类型后 → 确认自注册生效（切到 Play 模式跑一次 RuntimeInitializeOnLoad）
 *   - 想看哪些故事共用同一玩法 → 分组统计
 *
 * 注意：GameplayModeRegistry 是运行时静态注册表（[RuntimeInitializeOnLoadMethod] 触发），
 * 编辑器模式下没进过 Play 时注册表为空 —— 本工具同时给出清单侧（文件可查）与
 * 注册表侧（需 Play 一次）两个视角，空注册表时明确提示而不是误报。
 *
 * 菜单：曙光 → 玩法模式诊断
 */

using UnityEditor;
using UnityEngine;
using Dawn.Core;
using Dawn.Story;

namespace Dawn.EditorTools
{
    public static class GameplayModeDiagnostics
    {
        [MenuItem("曙光/玩法模式诊断")]
        public static void Diagnose()
        {
            Debug.Log("===== [玩法诊断] manifest 声明 × 注册表对账 =====");

            // 1. 清单侧 —— 每个故事声明的玩法（文件层面永远可查）
            var manifest = StoryPackageCatalog.LoadManifest();
            if (manifest == null || manifest.stories.Count == 0)
            {
                Debug.LogWarning("[玩法诊断] manifest.json 缺失或为空 —— 无法对账");
                return;
            }

            // 2. 注册表侧 —— 运行时注册的玩法（需要进过 Play 才有数据）
            var registered = GameplayModeRegistry.GetRegisteredModeIds();
            if (registered.Count == 0)
            {
                Debug.LogWarning("[玩法诊断] 注册表为空 —— 玩法自注册只在 Play 模式下触发（RuntimeInitializeOnLoadMethod），请先进一次 Play 再跑本诊断");
            }
            else
            {
                Debug.Log($"[玩法诊断] 已注册玩法（{registered.Count} 个）: {string.Join(", ", registered)}");
            }

            // 3. 逐条对账 —— 故事声明的玩法是否可用
            var modeUsage = new System.Collections.Generic.Dictionary<string, int>();
            foreach (var entry in manifest.stories)
            {
                string modeId = GameplayModeRegistry.Normalize(entry.gameplayMode);

                // 统计每种玩法被几个故事使用（同类型多故事共用情况一目了然）
                modeUsage.TryGetValue(modeId, out int count);
                modeUsage[modeId] = count + 1;

                bool registeredOk = registered.Count > 0 && GameplayModeRegistry.Has(modeId);
                string status = registered.Count == 0 ? "？（注册表为空，进 Play 后复查）"
                                : registeredOk ? "✅ 已注册"
                                : "❌ 未注册 —— 该故事在列表中被隐藏";

                Debug.Log($"[玩法诊断] 故事 '{entry.storyId}'《{entry.displayName}》→ 玩法 '{modeId}' {status}");
            }

            // 4. 共用统计
            Debug.Log("===== [玩法诊断] 玩法共用统计 =====");
            foreach (var kv in modeUsage)
            {
                Debug.Log($"[玩法诊断] '{kv.Key}' ← {kv.Value} 个故事共用");
            }

            Debug.Log("===== [玩法诊断] 完成 =====");
        }
    }
}
