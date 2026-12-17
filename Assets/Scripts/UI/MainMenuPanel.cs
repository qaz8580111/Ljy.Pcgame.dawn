/**
 * MainMenuPanel.cs
 * ------------------------------------------------------
 * 主菜单 —— 游戏启动后看到的第一个界面
 *
 * 关键设计：
 *   - **自动构建 UI**：运行时如果所有 Button/TMP_Text 字段都是 null（动态创建时），
 *     自动用纯代码（Unity 原生 uGUI）构建完整的主菜单，不依赖任何预制体或 Editor 配置
 *   - **支持两种模式**：Editor 里手工拖预制体 → 用 Inspector 字段；
 *     运行时动态创建 → 走 AutoBuildMenu()
 */

using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Dawn.Core;
using Dawn.Settings;
using Dawn.Story;

namespace Dawn.UI
{
    public class MainMenuPanel : UIPanel
    {
        // ================================================================
        // Inspector 字段（可选 —— 如果有预制体就拖进来；没有也能跑）
        // ================================================================

        [Header("按钮（可选，留空则自动创建）")]
        public Button btnNewGame;
        public Button btnSettings;
        public Button btnQuit;

        [Header("标题（可选）")]
        public Text titleText;
        public Text versionText;

        private Camera _menuCamera;

        private void Reset()
        {
            layer = PanelLayer.MainMenu;
        }

        // ================================================================
        // 基类钩子
        // ================================================================

        protected override void OnPanelOpened()
        {
            if (_menuCamera == null)
            {
                // 子物体随面板销毁；不使用 MainCamera 标签，FPS 不会复用它。
                var cameraObject = new GameObject("Menu Clear Camera");
                cameraObject.transform.SetParent(transform, false);
                _menuCamera = cameraObject.AddComponent<Camera>();
                _menuCamera.targetDisplay = 0; // Display 1
                _menuCamera.clearFlags = CameraClearFlags.SolidColor;
                _menuCamera.backgroundColor = new Color(0.04f, 0.05f, 0.07f);
                _menuCamera.cullingMask = 0; // 只清屏，不渲染场景物体。
                _menuCamera.depth = -100f;
            }
            _menuCamera.enabled = true;

            Debug.Log("[MainMenuPanel] OnPanelOpened() 被调用了！Panel GO=" + gameObject.name);

            // 【2026-12-06】主菜单必须永远可见鼠标 —— 无条件复位光标仲裁状态，
            // 防止任何异常退出路径残留"游玩锁定"或面板解锁申请
            CursorManager.ResetToMenu();

            // 1. 确保 GameManager 存在
            if (GameManager.Instance == null)
            {
                var go = new GameObject("[GameManager]");
                go.AddComponent<GameManager>();
                Debug.Log("[MainMenuPanel] 补创建 GameManager");
            }

            // 2. 如果所有按钮都是 null → 自动构建 UI（运行时动态创建场景的情况）
            bool allNull = btnNewGame == null && btnSettings == null && btnQuit == null;
            Debug.Log($"[MainMenuPanel] allNull={allNull}  btnNewGame={btnNewGame != null}  Canvas.GetComponentInParent<Canvas>()={GetComponentInParent<Canvas>() != null}");

            if (allNull)
            {
                Debug.Log("[MainMenuPanel] >>> 触发 AutoBuildMenu()");
                AutoBuildMenu();
            }

            // 3. 绑定按钮事件
            if (btnNewGame != null)      { btnNewGame.onClick.AddListener(OnNewGame); Debug.Log("[MainMenuPanel] btnNewGame 绑定成功"); }
            if (btnSettings != null)     btnSettings.onClick.AddListener(OnSettings);
            if (btnQuit != null)         btnQuit.onClick.AddListener(OnQuit);

            // 4. 设置文字
            if (titleText != null)
            {
                titleText.text = "曙光";
                titleText.fontSize = 96;
                titleText.fontStyle = FontStyle.Bold;
                titleText.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 128f);
            }
            if (versionText != null) versionText.text = $"v{Application.version}";

            // 5. GameState 设为 Menu
            if (GameManager.Instance != null) GameManager.Instance.ChangeState(GameState.Menu);

            // 6. 焦点导航 —— 手柄支持
            var firstBtn = btnNewGame != null ? btnNewGame : (btnSettings != null ? btnSettings : btnQuit);
            if (firstBtn != null && EventSystem.current != null)
            {
                firstBtn.Select();
            }

            Debug.Log("[MainMenuPanel] ✅ 主菜单已打开（UI 构建完成）");
        }

        protected override void OnPanelClosed()
        {
            if (_menuCamera != null) _menuCamera.enabled = false;

            if (btnNewGame != null)      btnNewGame.onClick.RemoveAllListeners();
            if (btnSettings != null)     btnSettings.onClick.RemoveAllListeners();
            if (btnQuit != null)         btnQuit.onClick.RemoveAllListeners();
        }

        // ================================================================
        // 🧱 自动构建主菜单 UI（纯代码，零预制体依赖）
        // ================================================================
        private void AutoBuildMenu()
        {
            Debug.Log("[MainMenuPanel] 开始自动构建 UI...");

            var panelGo = gameObject;
            var rootRect = panelGo.GetComponent<RectTransform>();
            if (rootRect == null) rootRect = panelGo.AddComponent<RectTransform>();
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;

            // --- 背景（深色半透明） ---
            CreateBackground(rootRect);

            // --- 标题 ---
            titleText = CreateLabel(panelGo.transform, "曙光", new Vector2(0.5f, 0.82f), 96, TextAnchor.MiddleCenter, Color.white);

            // --- 按钮列表：开始新游戏进入房间设置 ---
            var buttons = new[] { "开始新游戏", "设置", "退出" };
            float btnStartY = 0.55f;
            float btnSpacing = 0.08f;
            var allBtns = new Button[buttons.Length];
            for (int i = 0; i < buttons.Length; i++)
            {
                var pos = new Vector2(0.5f, btnStartY - i * btnSpacing);
                allBtns[i] = CreateButton(panelGo.transform, buttons[i], pos);
            }
            btnNewGame = allBtns[0];
            btnSettings = allBtns[1];
            btnQuit = allBtns[2];

            // --- 版本号 ---
            versionText = CreateLabel(panelGo.transform, $"v{Application.version}", new Vector2(0.5f, 0.03f), 14, TextAnchor.MiddleCenter, new Color(0.5f, 0.5f, 0.5f));

            // 键盘/手柄导航
            for (int i = 0; i < allBtns.Length; i++)
            {
                var nav = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = i > 0 ? allBtns[i - 1] : null,
                    selectOnDown = i < allBtns.Length - 1 ? allBtns[i + 1] : null,
                    selectOnLeft = allBtns[i],
                    selectOnRight = allBtns[i]
                };
                allBtns[i].navigation = nav;
            }

            Debug.Log("[MainMenuPanel] UI 自动构建完成（3 按钮 + 2 文字标签）");
        }

        // --- 工具方法：创建按钮 ---
        private Button CreateButton(Transform parent, string text, Vector2 anchorPos)
        {
            var go = new GameObject($"Btn_{text}", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorPos;
            rt.anchorMax = anchorPos;
            rt.sizeDelta = new Vector2(280, 56);
            rt.anchoredPosition = Vector2.zero;

            // 按钮背景（浅灰）
            var img = go.GetComponent<Image>();
            img.color = new Color(0.15f, 0.15f, 0.18f, 0.95f);

            // 按钮 Transition（颜色淡入淡出）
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
            txt.fontSize = 22;
            txt.color = Color.white;
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            return btn;
        }

        // --- 工具方法：创建文字标签 ---
        private Text CreateLabel(Transform parent, string text, Vector2 anchorPos, int fontSize, TextAnchor anchor, Color color)
        {
            var go = new GameObject("Label_" + text, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorPos;
            rt.anchorMax = anchorPos;
            rt.sizeDelta = new Vector2(800, 40);
            rt.anchoredPosition = Vector2.zero;

            var txt = go.GetComponent<Text>();
            txt.text = text;
            txt.alignment = anchor;
            txt.fontSize = fontSize;
            txt.color = color;
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            return txt;
        }

        // --- 工具方法：创建背景 ---
        private void CreateBackground(RectTransform parent)
        {
            var go = new GameObject("Background", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.color = new Color(0.05f, 0.05f, 0.08f, 1f);  // 深色背景
            go.transform.SetAsFirstSibling();
        }

        // ================================================================
        // 按钮事件
        // ================================================================

        protected virtual void OnNewGame()
        {
            var entry = StoryPackageCatalog.FindEntry(GameManager.DawnStoryId);
            if (entry == null)
            {
                Debug.LogError("[MainMenuPanel] 故事清单缺少《曙光》条目");
                return;
            }

            FpsRoomPanel.PendingStoryId = entry.storyId;
            UIManager.Instance.OpenPanel<FpsRoomPanel>();
        }

        protected virtual void OnSettings()
        {
            Debug.Log("[MainMenuPanel] 打开设置");
            UIManager.Instance.OpenPanel<SettingsPanel>();
        }

        protected virtual void OnQuit()
        {
            Debug.Log("[MainMenuPanel] 退出游戏");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
