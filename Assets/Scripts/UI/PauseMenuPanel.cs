/**
 * PauseMenuPanel.cs
 * ------------------------------------------------------
 * 暂停菜单 —— 游戏中按 ESC / Start 按钮打开
 *
 * 功能：
 *   1. 继续游戏（关闭暂停，恢复 Playing）
 *   2. 打开设置面板（SettingsPanel 关闭后自动恢复本面板）
 *   3. 返回主菜单（清空面板栈 → 打开 MainMenuPanel）
 *   4. 退出到桌面
 *
 * 生产级细节：
 *   - 打开时发 OnGamePauseEvent { isPaused = true }，让 GameManager 切 Paused 状态
 *   - 关闭时发 OnGamePauseEvent { isPaused = false }，恢复 Playing
 *   - Time.timeScale 同步设为 0 / 1 —— 保证动画/物理/协程全部停下
 *   - 手柄 Start 按钮也能打开/关闭（InputProvider.StartPressed）
 */

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Dawn.Core;
using Dawn.Audio;

namespace Dawn.UI
{
    public class PauseMenuPanel : UIPanel
    {
        // ================================================================
        // Inspector —— 按钮拖到这里
        // ================================================================

        [Header("按钮")]
        public Button btnResume;
        public Button btnSettings;
        public Button btnReturnToMenu;
        public Button btnQuit;

        [Header("标题")]
        public TMPro.TMP_Text titleText;

        // ================================================================
        // 面板配置
        // ================================================================
        private void Reset()
        {
            layer = PanelLayer.GameplayPopup;
        }

        // ================================================================
        // 基类钩子
        // ================================================================

        protected override void OnPanelOpened()
        {
            // 所有按钮为 null → 动态创建场景 → 纯代码构建 UI
            if (btnResume == null && btnSettings == null && btnReturnToMenu == null && btnQuit == null)
            {
                AutoBuildUI();
            }

            // Time.timeScale = 0 —— 暂停所有动画/物理/协程
            Time.timeScale = 0f;

            // 通知 GameManager 切状态
            if (GameManager.Instance != null) GameManager.Instance.ChangeState(GameState.Paused);
            EventBus.Publish(new OnGamePauseEvent { isPaused = true });

            // 暂停时解锁鼠标 —— 交给 CursorManager（UIPanel.Show 已自动 PushUnlock），
            // 这里不再直接写 Cursor，避免与其他面板的写入互相覆盖

            // 按钮事件
            if (btnResume != null) btnResume.onClick.AddListener(OnResume);
            if (btnSettings != null) btnSettings.onClick.AddListener(OnSettings);
            if (btnReturnToMenu != null) btnReturnToMenu.onClick.AddListener(OnReturnToMenu);
            if (btnQuit != null) btnQuit.onClick.AddListener(OnQuit);

            if (titleText != null) titleText.text = "游戏暂停";

            // 焦点导航 —— 手柄上下键 + 键盘方向键可在按钮间移动
            var allBtns = new List<Button> { btnResume, btnSettings, btnReturnToMenu, btnQuit };
            allBtns.RemoveAll(b => b == null);
            for (int i = 0; i < allBtns.Count; i++)
            {
                var rt = allBtns[i].GetComponent<RectTransform>();
                var nav = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = i > 0 ? allBtns[i - 1] : null,
                    selectOnDown = i < allBtns.Count - 1 ? allBtns[i + 1] : null,
                    selectOnLeft = allBtns[i],
                    selectOnRight = allBtns[i]
                };
                allBtns[i].navigation = nav;
            }

            // 默认选中"继续游戏"—— 手柄/键盘 Enter 直接可点
            if (btnResume != null && EventSystem.current != null) btnResume.Select();

            // 手柄震动 —— 暂停时震动一下
            AudioManager.Instance?.PlayHaptics(0.1f, 0.3f);

            Debug.Log("[PauseMenuPanel] 暂停菜单打开，Time.timeScale=0");
        }

        protected override void OnPanelClosed()
        {
            // 恢复时间缩放
            Time.timeScale = 1f;

            // 恢复游戏状态
            if (GameManager.Instance != null) GameManager.Instance.ChangeState(GameState.Playing);
            EventBus.Publish(new OnGamePauseEvent { isPaused = false });

            // 光标重锁交给 CursorManager：UIPanel.Hide 会归还解锁申请，
            // 玩家/玩法模式持有的"游玩锁定"随即生效（不再区分 Adventure/FPS）

            if (btnResume != null) btnResume.onClick.RemoveAllListeners();
            if (btnSettings != null) btnSettings.onClick.RemoveAllListeners();
            if (btnReturnToMenu != null) btnReturnToMenu.onClick.RemoveAllListeners();
            if (btnQuit != null) btnQuit.onClick.RemoveAllListeners();

            Debug.Log("[PauseMenuPanel] 暂停菜单关闭，Time.timeScale=1");
        }

        // ================================================================
        // 按钮事件
        // ================================================================

        protected virtual void OnResume()
        {
            UIManager.Instance.ClosePanel();
        }

        protected virtual void OnSettings()
        {
            // PauseMenu 压栈，SettingsPanel 打开。SettingsPanel 关了自动回来
            UIManager.Instance.OpenPanel<SettingsPanel>();
        }

        protected virtual void OnReturnToMenu()
        {
            // 【2026-12-03 修"返回主菜单残留"】必须先显式退出玩法模式 ——
            // 销毁 FPS 输入/HUD/场景内玩家与 MatchController、解锁光标守护；
            // 旧实现只关面板+切状态，FPS 会话残留 → 重开游戏后镜头还在转、鼠标选不了故事
            if (GameManager.Instance != null) GameManager.Instance.ExitGameplayMode();

            // 清空所有面板 → 切回主菜单场景 → 打开 MainMenuPanel
            UIManager.Instance.ClearAll();
            Time.timeScale = 1f;  // 恢复一下，避免主菜单场景卡住

            // 回主菜单 → 光标必须可见（退出游玩态 + 清空所有面板占用）
            CursorManager.ResetToMenu();

            if (GameManager.Instance != null) GameManager.Instance.ChangeState(GameState.Menu);

            UIManager.Instance.OpenPanel<MainMenuPanel>();
        }

        protected virtual void OnQuit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ================================================================
        // 🧱 自动构建暂停菜单 UI（纯代码，零预制体依赖）
        // ================================================================

        private void AutoBuildUI()
        {
            var rootRect = GetComponent<RectTransform>();
            if (rootRect == null) rootRect = gameObject.AddComponent<RectTransform>();
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;

            // --- 半透明黑背景（能透出游戏画面，突出"暂停中"的感觉） ---
            var bgGo = new GameObject("Background", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(transform, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            bgGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.75f);
            bgGo.transform.SetAsFirstSibling();

            // --- 标题 —— 用 Unity 原生 Text（零 TMP 依赖，动态场景不要求导入 TMP Essentials）---
            // titleText 字段是 TMP_Text，保持 null 即可（OnPanelOpened 里已做 null 安全）
            var titleGo = new GameObject("Title", typeof(RectTransform), typeof(Text));
            titleGo.transform.SetParent(transform, false);
            var titleRt = titleGo.GetComponent<RectTransform>();
            titleRt.anchorMin = titleRt.anchorMax = new Vector2(0.5f, 0.78f);
            titleRt.sizeDelta = new Vector2(600, 60);
            titleRt.anchoredPosition = Vector2.zero;
            var t = titleGo.GetComponent<Text>();
            t.text = "游戏暂停";
            t.alignment = TextAnchor.MiddleCenter;
            t.fontSize = 48;
            t.color = Color.white;
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // --- 四个按钮：继续 / 设置 / 返回主菜单 / 退出 ---
            var btnConfigs = new List<(string text, int order)>
            {
                ("继续游戏", 0),
                ("设置", 1),
                ("返回主菜单", 2),
                ("退出游戏", 3)
            };

            float startY = 0.60f;
            float spacing = 0.10f;
            foreach (var (text, order) in btnConfigs)
            {
                var btn = CreateButton(transform, text, new Vector2(0.5f, startY - order * spacing));
                switch (order)
                {
                    case 0: btnResume = btn; break;
                    case 1: btnSettings = btn; break;
                    case 2: btnReturnToMenu = btn; break;
                    case 3: btnQuit = btn; break;
                }
            }

            Debug.Log("[PauseMenuPanel] ✅ 暂停菜单 UI 自动构建完成（4 按钮 + 标题）");
        }

        // --- 工具方法：创建按钮 ---
        private Button CreateButton(Transform parent, string text, Vector2 anchorPos)
        {
            var go = new GameObject($"Btn_{text}", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorPos;
            rt.anchorMax = anchorPos;
            rt.sizeDelta = new Vector2(320, 60);
            rt.anchoredPosition = Vector2.zero;

            var img = go.GetComponent<Image>();
            img.color = new Color(0.15f, 0.15f, 0.18f, 0.95f);

            var btn = go.GetComponent<Button>();
            btn.transition = Selectable.Transition.ColorTint;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.3f, 0.6f, 1f, 1f);
            colors.pressedColor = new Color(0.2f, 0.5f, 0.9f, 1f);
            colors.selectedColor = new Color(0.3f, 0.6f, 1f, 1f);
            btn.colors = colors;

            // 按钮文字
            var textGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(go.transform, false);
            var textRt = textGo.GetComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = Vector2.zero;
            textRt.offsetMax = Vector2.zero;
            var txt = textGo.GetComponent<Text>();
            txt.text = text;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.fontSize = 24;
            txt.color = Color.white;
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            return btn;
        }
    }
}
