/**
 * UIPanel.cs
 * ------------------------------------------------------
 * UI 面板基类 —— 所有 UI 面板（主菜单/暂停/设置/对话/旁白）都继承它
 *
 * 设计思路：
 *   - 基类统一负责 Show/Hide 生命周期、Canvas 分组、手柄焦点恢复
 *   - 子类只关心业务逻辑（按钮点击事件、数据绑定）
 *   - 面板打开时自动把 Canvas 提到最上层（sortingOrder）
 *   - 面板关闭时恢复它打开之前的活动面板焦点（手柄导航需要）
 *
 * 生命周期：
 *   OnPanelOpened()  ← 面板显示时调用（子类重写做初始化）
 *   OnPanelClosed()  ← 面板关闭时调用（子类重写做清理）
 *
 * 用法示例：
 *   public class MainMenuPanel : UIPanel
 *   {
 *       [SerializeField] private Button btnStart;
 *
 *       protected override void OnPanelOpened()
 *       {
 *           btnStart.onClick.AddListener(OnStartClicked);
 *       }
 *
 *       protected override void OnPanelClosed()
 *       {
 *           btnStart.onClick.RemoveAllListeners();
 *       }
 *
 *       private void OnStartClicked()
 *       {
 *           Debug.Log("开始游戏!");
 *           UIManager.Instance.ClosePanel();
 *       }
 *   }
 */

using UnityEngine;
using UnityEngine.EventSystems;
using Dawn.Core;   // CursorManager —— 全局光标仲裁

namespace Dawn.UI
{
    public enum PanelLayer
    {
        /// <summary>最底层 —— 游戏内 HUD（交互提示、对话面板等）</summary>
        HUD = 0,

        /// <summary>主菜单/小说选择 —— 游戏开始前</summary>
        MainMenu = 100,

        /// <summary>游戏中弹窗 —— 设置、暂停菜单、背包等</summary>
        GameplayPopup = 200,

        /// <summary>模态弹窗 —— 确认对话框、错误提示（必须响应）</summary>
        ModalDialog = 300,

        /// <summary>最高层 —— 加载遮罩、全屏过渡</summary>
        Transition = 400
    }

    [RequireComponent(typeof(RectTransform))]
    public abstract class UIPanel : MonoBehaviour
    {
        // ================================================================
        // Inspector —— 子类可以在 Unity Editor 里配置
        // ================================================================

        [Header("面板配置")]
        [Tooltip("面板层级 —— 数值越大越靠上")]
        public PanelLayer layer = PanelLayer.GameplayPopup;

        [Tooltip("是否显示时自动把 Canvas.Group 设为可交互")]
        public bool autoInteractable = true;

        [Tooltip("是否显示时自动把 EventSystem 当前选中物体设为指定 Button")]
        public GameObject defaultSelectedButton;

        // ================================================================
        // 运行时
        // ================================================================

        /// <summary>
        /// 面板当前是否正在显示
        /// </summary>
        public bool IsOpen { get; private set; }

        private CanvasGroup _canvasGroup;
        private GameObject _prevSelected;  // 关闭面板前恢复 EventSystem 选中

        // ================================================================
        // Unity 生命周期
        // ================================================================

        protected virtual void Awake()
        {
            // 确保有 CanvasGroup —— 控制可交互/射线阻挡
            _canvasGroup = GetComponent<CanvasGroup>();
            if (_canvasGroup == null)
            {
                _canvasGroup = gameObject.AddComponent<CanvasGroup>();
            }
        }

        // ================================================================
        // UIManager 调用的入口方法 —— 不建议子类重写，重写 OnPanelOpened/OnPanelClosed
        // ================================================================

        /// <summary>
        /// 显示面板 —— UIManager.OpenPanel() 调用
        /// </summary>
        public void Show()
        {
            if (IsOpen) return;
            IsOpen = true;

            // 【2026-12-06】可点击弹窗层自动向 CursorManager 申请解锁 ——
            // 面板不再各写各的 Cursor，避免"关掉面板鼠标还在/开着面板鼠标被锁"
            if (layer >= PanelLayer.GameplayPopup) CursorManager.PushUnlock(this);

            // 激活 GameObject
            gameObject.SetActive(true);

            // CanvasGroup —— 显示 + 可交互 + 阻挡射线
            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 1f;
                _canvasGroup.blocksRaycasts = true;
                _canvasGroup.interactable = autoInteractable;
            }

            // 层级
            var canvas = GetComponentInParent<Canvas>();
            if (canvas != null)
            {
                canvas.sortingOrder = (int)layer;
            }

            // 记录当前 EventSystem 选中 —— 关闭时恢复
            _prevSelected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;

            // 设置默认选中（手柄/键鼠 Enter 直接可操作）
            if (EventSystem.current != null && defaultSelectedButton != null)
            {
                EventSystem.current.SetSelectedGameObject(defaultSelectedButton);
            }

            OnPanelOpened();
        }

        /// <summary>
        /// 隐藏面板 —— UIManager.ClosePanel() 调用
        /// </summary>
        public void Hide()
        {
            if (!IsOpen) return;
            IsOpen = false;

            OnPanelClosed();

            // 归还解锁申请（放在 OnPanelClosed 之后：暂停菜单恢复 Playing 时
            // 玩家会先重新请求锁定，这里再放行，顺序不会闪一帧）
            if (layer >= PanelLayer.GameplayPopup) CursorManager.PopUnlock(this);

            // CanvasGroup —— 隐藏 + 不可交互 + 不阻挡射线
            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 0f;
                _canvasGroup.blocksRaycasts = false;
                _canvasGroup.interactable = false;
            }

            gameObject.SetActive(false);

            // 恢复之前的 EventSystem 选中
            if (EventSystem.current != null && _prevSelected != null && _prevSelected.activeInHierarchy)
            {
                EventSystem.current.SetSelectedGameObject(_prevSelected);
            }
        }

        // ================================================================
        // 子类重写 —— 面板生命周期
        // ================================================================

        /// <summary>
        /// 面板显示时调用 —— 子类可以在这里绑定按钮事件、初始化数据
        /// </summary>
        protected abstract void OnPanelOpened();

        /// <summary>
        /// 面板关闭时调用 —— 子类可以在这里解绑事件、清理
        /// </summary>
        protected abstract void OnPanelClosed();
    }
}
