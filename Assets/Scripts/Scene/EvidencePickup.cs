/**
 * EvidencePickup.cs
 * ------------------------------------------------------
 * 可收集证物 —— 自由探索解谜的核心交互物
 *
 * 设计规范：
 *   - 玩家面对证物按 E → 复用 DocumentPanel 纸张弹窗展示证物正文
 *     （阅读即暂停的体验与短信/信件一致，统一"读纸上文字"的交互语言）
 *   - 关闭弹窗时：写 StoryFlags flag + 广播 OnEvidenceCollectedEvent
 *     → JournalPanel 笔记列表累加、GoalNode 进度 +1
 *   - 已收集的证物：CanInteract=false（准星提示消失），物件本体压暗标记
 *     （保留在场景里 —— 环境叙事物件不该凭空消失）
 *   - 证物正文来自 story.json evidences 数组（按 evidenceId 注入），
 *     场景构建器零硬编码文案 —— 符合"内容与场景分离"的 StoryPackage 规范
 *
 * 与 SceneTriggerable 的区别：
 *   SceneTriggerable = 触发剧情/探索旁白（不收集）
 *   EvidencePickup   = 收集证物进笔记（不触发剧情节点）
 */

using System;
using UnityEngine;
using Dawn.Core;
using Dawn.Player;
using Dawn.Story;
using Dawn.UI;

namespace Dawn.Scene
{
    public class EvidencePickup : MonoBehaviour, IInteractable
    {
        // ================================================================
        // Inspector 配置
        // ================================================================

        [Header("证物配置")]
        [Tooltip("证物唯一 ID —— 对应 story.json evidences[].id")]
        public string evidenceId;

        [Tooltip("证物标题 —— 笔记列表/纸张弹窗标题显示")]
        public string title;

        [Tooltip("证物正文 —— 纸张弹窗展示的内容（由 story.json 注入）")]
        public string body;

        [Tooltip("拾取后设置的 flag ID —— requireFlags/GoalNode 用它判断收集进度")]
        public string flagId;

        [Header("视觉")]
        [Tooltip("已收集后压暗到的颜色倍率 —— 物件变暗标记'已看过'")]
        [Range(0.2f, 1f)]
        public float collectedDarken = 0.45f;

        // ================================================================
        // 运行时状态
        // ================================================================

        private bool _collected;               // 是否已收集
        private Renderer[] _renderers;         // 本体渲染器 —— 收集后压暗
        private DocumentPanel _docPanel;       // 纸张弹窗引用（延迟查找）
        private float _docPanelFindTime;       // 弹窗可能晚于证物生成 —— 节流重试

        // 关闭弹窗回调 —— 拾取完成链路：弹窗关闭时才写 flag/发事件
        // （保证"读完整段证物才算收集"，与阅读暂停体验一致）
        private Action _unsubDocClosed;

        /// <summary>待收集确认的证物 —— 玩家关掉弹窗时处理它（一次一个）</summary>
        private static EvidencePickup _pendingCollect;

        // ================================================================
        // Unity 生命周期
        // ================================================================

        private void Start()
        {
            _renderers = GetComponentsInChildren<Renderer>();
        }

        private void OnDestroy()
        {
            _unsubDocClosed?.Invoke();
        }

        // ================================================================
        // IInteractable —— 接入 PlayerInteractor 准星提示
        // ================================================================

        public string GetInteractPrompt()
        {
            // 未收集："查看 xxx"；已收集不显示提示（CanInteract=false 已拦截）
            return string.IsNullOrEmpty(title) ? evidenceId : $"查看 {title}";
        }

        public bool CanInteract()
        {
            // 已收集 → 不再可交互（提示消失、按 E 无响应）
            // 文档弹窗打开中 → 屏蔽（阅读暂停期间一切游戏交互冻结）
            return !_collected && !DocumentPanel.IsOpen;
        }

        public void Interact(GameObject interactor)
        {
            if (_collected) return;
            if (DocumentPanel.IsOpen) return;

            // 查找 DocumentPanel（UIManager 自动创建，可能晚于场景构建）
            if (_docPanel == null)
            {
                if (Time.unscaledTime < _docPanelFindTime) return;
                _docPanelFindTime = Time.unscaledTime + 0.5f;

                _docPanel = FindObjectOfType<DocumentPanel>();
                if (_docPanel == null)
                {
                    Debug.LogError("[EvidencePickup] 找不到 DocumentPanel —— UIManager 未初始化？");
                    return;
                }
            }

            // 登记"待收集" → 打开纸张弹窗展示证物正文
            // flag 在弹窗关闭后写入（Collect），保证读完才算收集
            _pendingCollect = this;
            EnsureDocClosedHook();
            EventBus.Publish(new OnDialogueStartEvent
            {
                speakerName = title,
                text = body,
                duration = 0f,          // 无限时等待玩家关闭（document 模式忽略 duration）
                style = "document"
            });
            Debug.Log($"[EvidencePickup] 打开证物 '{evidenceId}'");
        }

        // ================================================================
        // 收集确认 —— 弹窗关闭后执行
        // ================================================================

        private void EnsureDocClosedHook()
        {
            if (_unsubDocClosed != null) return;   // 已订阅
            _unsubDocClosed = EventBus.Subscribe<OnDocumentClosedEvent>(OnDocClosed);
        }

        private void OnDocClosed(OnDocumentClosedEvent e)
        {
            _unsubDocClosed?.Invoke();
            _unsubDocClosed = null;

            // 只处理当前待收集的证物 —— 静态单槽位保证一次弹窗只确认一份证物
            if (_pendingCollect != this) return;
            _pendingCollect = null;

            // 配对解锁输入 —— 上面 Interact() 用 OnDialogueStartEvent 打开弹窗时，
            // PlayerController 会 _isInputLocked=true（锁移动/视角）。剧情引擎的对话
            // 节点由 StoryManager 在节点结束时补发 OnNodeEndEvent 解锁；证物弹窗
            // 不走剧情引擎，必须自己补发配对事件，否则输入永久锁定（视角僵死）。
            EventBus.Publish(new OnNodeEndEvent { nodeType = NodeType.Dialogue });

            Collect();
        }

        /// <summary>
        /// 收集完成 —— 写 flag + 广播 + 压暗本体
        /// </summary>
        private void Collect()
        {
            if (_collected) return;
            _collected = true;

            // 1) 写 flag —— requireFlags 条件叙事的判断依据
            if (!string.IsNullOrEmpty(flagId))
            {
                StoryFlags.Instance?.SetFlag(flagId);
            }

            // 2) 广播触发器事件 —— GoalNode 的去重计数依据：
            //    证物的 evidenceId 同时作为触发器 ID（story.json Goal 节点的
            //    requiredTriggers 直接引用证物 id，双系统走同一事件流）
            EventBus.Publish(new OnPlayerTriggerEvent { triggerId = evidenceId });

            // 3) 广播收集事件 —— JournalPanel 笔记列表累加
            EventBus.Publish(new OnEvidenceCollectedEvent
            {
                evidenceId = evidenceId,
                title = title
            });

            // 4) 本体压暗 —— "已看过"的视觉标记（不销毁，保留环境叙事）
            if (_renderers != null)
            {
                foreach (var r in _renderers)
                {
                    // 仅处理共享默认材质的副本 —— 避免污染其他对象
                    var mats = r.materials;
                    foreach (var m in mats)
                    {
                        if (m.HasProperty("_BaseColor"))
                        {
                            var c = m.GetColor("_BaseColor");
                            m.SetColor("_BaseColor", c * collectedDarken);
                        }
                        else if (m.HasProperty("_Color"))
                        {
                            var c = m.GetColor("_Color");
                            m.SetColor("_Color", c * collectedDarken);
                        }
                    }
                    r.materials = mats;
                }
            }

            Debug.Log($"[EvidencePickup] 证物已收集 '{evidenceId}'（flag: {flagId}）✓");
        }
    }
}
