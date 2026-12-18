/**
 * GameplayModeDiagnostics.cs
 * ------------------------------------------------------
 * Editor 玩法模式诊断 —— 查看已注册的玩法，确认玩法自注册是否生效。
 * 玩法自注册由 RuntimeInitializeOnLoadMethod 在进入 Play 模式时触发。
 *
 * 菜单：曙光 → 玩法模式诊断
 */

using UnityEditor;
using UnityEngine;
using Dawn.Core;

namespace Dawn.EditorTools
{
    public static class GameplayModeDiagnostics
    {
        [MenuItem("曙光/玩法模式诊断")]
        public static void Diagnose()
        {
            var registered = GameplayModeRegistry.GetRegisteredModeIds();
            if (registered.Count == 0)
            {
                Debug.LogWarning("[玩法诊断] 注册表为空 —— 玩法自注册只在进入 Play 模式时触发，请进入 Play 模式后复查");
            }
            else
            {
                Debug.Log($"[玩法诊断] 已注册玩法（{registered.Count} 个）: {string.Join(", ", registered)}");
            }
        }
    }
}
