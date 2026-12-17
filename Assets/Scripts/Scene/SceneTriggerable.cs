/**
 * SceneTriggerable.cs
 * ------------------------------------------------------
 * 场景触发器组件 —— 挂在场景中的 GameObject 上
 *
 * 工作流程：
 *   1. 场景加载后 SceneBootstrap 调用 Activate()
 *   2. Activate() 之后它监听 StoryManager 的 OnTriggerActivationEvent
 *      —— 只有当 StoryManager 发布了"激活这个 triggerId"事件时，
 *         它才开始真正检测玩家碰撞
 *   3. 玩家进入 Trigger Collider → 发 OnPlayerTriggerEvent
 *   4. StoryManager 收到后解除等待，继续下一个剧情节点
 *
 * 为什么需要"StoryManager 先激活"这一层？
 *   —— 避免玩家提前触发剧情。触发器在场景里一直存在，
 *      但只有当剧情节点走到 Trigger 类型时才开始生效。
 *      这是"叙事锁定"机制的基础。
 */

using System;
using UnityEngine;
using Dawn.Core;
using Dawn.Player;   // IInteractable —— 统一可交互接口（实现在 Player/IInteractable.cs）
using Dawn.Story;

namespace Dawn.Scene
{
    [RequireComponent(typeof(Collider))]
    public class SceneTriggerable : MonoBehaviour, IInteractable
    {
        // ================================================================
        // Inspector 配置
        // ================================================================
        [Header("触发器配置")]
        [Tooltip("触发器唯一 ID —— 必须和小说 JSON 里的 triggerId 完全一致")]
        public string triggerId;

        [Tooltip("激活时显示的提示文字（比如 '靠近门'）—— 留空不显示")]
        public string hintText;

        [Tooltip("触发方式")]
        public TriggerType triggerType = TriggerType.OnEnter;

        [Tooltip("触发一次后是否自动禁用 —— 避免玩家重复触发")]
        public bool oneShot = true;

        [Header("自由探索互动（可选）")]
        [Tooltip("自动激活 —— 不等剧情指令，场景加载即可交互（用于非阻塞的探索互动点）")]
        public bool autoActivate = false;

        [Tooltip("探索互动文案 —— 设置后按 E 直接显示这段旁白（不经过剧情引擎，可重复触发）")]
        public string flavorText;

        public enum TriggerType
        {
            OnEnter,        // 玩家进入 Trigger Collider → 触发
            OnInteract,     // 玩家在范围内按交互键 → 触发
            OnDistance      // 玩家进入距离范围 → 触发
        }

        // ================================================================
        // 运行时状态
        // ================================================================
        private bool _isActive;       // StoryManager 是否已激活这个触发器
        private bool _isTriggered;    // 是否已经触发过（配合 oneShot）
        private bool _activated;      // Activate 已调用（幂等守卫 —— SceneBootstrap 与连续空间重置可能重复调用）
        private int _lastFireFrame = -1;   // 同帧去重 —— PlayerInteractor 与自身订阅可能同帧各调一次 Fire
        private float _flavorCooldownUntil;   // 探索旁白显示完之前禁止再次触发（Time.time 基准）
        private Collider _collider;
        private Transform _player;

        // 事件订阅清理
        private Action _unsubActivate;
        private Action _unsubInteractEvt;   // OnInteract 类型 —— 监听玩家按 E

        // ================================================================
        // Unity 生命周期
        // ================================================================

        private void Awake()
        {
            _collider = GetComponent<Collider>();
            if (_collider == null)
            {
                _collider = gameObject.AddComponent<SphereCollider>();
                ((SphereCollider)_collider).radius = 2.5f;
            }
            _collider.isTrigger = true;  // 强制 Trigger 模式

            // 默认禁用 —— 等 SceneBootstrap 调 Activate() 才真正开始监听
            enabled = false;
        }

        private void OnDestroy()
        {
            _unsubActivate?.Invoke();
            _unsubInteractEvt?.Invoke();
        }

        // ================================================================
        // 公共 API —— SceneBootstrap 调用
        // ================================================================

        /// <summary>
        /// 由 SceneBootstrap 调用 —— 让这个触发器开始监听 StoryManager 的激活指令
        /// 幂等：重复调用不叠加订阅（连续空间复用场景时 SceneManager 会重置后再次激活）
        /// </summary>
        public void Activate()
        {
            if (_activated) return;   // 幂等守卫
            _activated = true;

            // 订阅：StoryManager 发布激活触发器的指令
            _unsubActivate = EventBus.Subscribe<OnTriggerActivationEvent>(OnActivationRequested);
            // OnInteract 类型：同时监听玩家的交互键事件（PlayerController 按 E 时发布）
            if (triggerType == TriggerType.OnInteract)
            {
                _unsubInteractEvt = EventBus.Subscribe<OnPlayerInteractEvent>(OnPlayerInteract);
            }

            // 自由探索互动 —— 不等剧情指令，场景加载即激活。
            // 自动激活时不广播 6 秒提示（探索点靠 InteractHint 的准星提示即可），
            // 避免一进场景就被一串探索点提示刷屏。
            if (autoActivate)
            {
                _isActive = true;
                enabled = true;
                _player = GameObject.FindWithTag("Player")?.transform;
                Debug.Log($"[SceneTriggerable] 探索互动 '{triggerId}' 已自动激活");
                return;
            }

            Debug.Log($"[SceneTriggerable] 触发器 '{triggerId}' 已就绪，等待剧情激活");
        }

        // ================================================================
        // 事件回调
        // ================================================================

        private void OnActivationRequested(OnTriggerActivationEvent e)
        {
            if (e.triggerId == triggerId)
            {
                // 匹配！激活自己
                _isActive = true;
                enabled = true;
                _player = GameObject.FindWithTag("Player")?.transform;

                // 显示提示文字 —— 6 秒：1.5 秒一闪而过玩家根本注意不到"要按 E"，
                // 这是"不知道怎么继续"的高发投诉点
                if (!string.IsNullOrEmpty(hintText))
                {
                    EventBus.Publish(new OnNarrationEvent
                    {
                        text = hintText,
                        duration = 6f
                    });
                }

                // ★ 关键修复：OnEnter 类型 —— 玩家可能"已经在触发区内"
                //   （出生点落在触发区里，或激活前就走进去了）。
                //   OnTriggerEnter 只在"从外穿入"那一刻触发，人在里面时永远不触发。
                //   激活瞬间做一次重叠检测，在里面就直接触发。
                if (triggerType == TriggerType.OnEnter && _player != null)
                {
                    float dist = Vector3.Distance(transform.position, _player.position);
                    float radius = _collider is SphereCollider sc ? sc.radius : 1.5f;
                    if (dist <= radius)
                    {
                        Debug.Log($"[SceneTriggerable] '{triggerId}' 激活时玩家已在区内 —— 立即触发");
                        Fire();
                        return;
                    }
                }

                Debug.Log($"[SceneTriggerable] 触发器 '{triggerId}' 已激活，开始监听玩家");
            }
        }

        /// <summary>
        /// OnInteract 类型 —— 玩家按交互键时检测是否在触发范围内
        /// </summary>
        private void OnPlayerInteract(OnPlayerInteractEvent e)
        {
            // 探索互动 oneShot=false 可重复触发，_isTriggered 不拦它
            if (!_isActive) return;
            if (_isTriggered && oneShot) return;

            // 缓存的玩家引用可能已失效（场景重建）—— 重新查找
            if (_player == null) _player = GameObject.FindWithTag("Player")?.transform;
            if (_player == null) return;

            float dist = Vector3.Distance(transform.position, _player.position);
            float radius = _collider is SphereCollider sc ? sc.radius : 2f;
            if (dist <= radius)
            {
                Fire();
            }
        }

        // ================================================================
        // 触发逻辑
        // ================================================================

        private void OnTriggerEnter(Collider other)
        {
            if (!_isActive) return;
            if (_isTriggered && oneShot) return;

            // 只响应 Player Tag
            if (other.CompareTag("Player") && triggerType == TriggerType.OnEnter)
            {
                Fire();
            }
        }

        private void Update()
        {
            if (!_isActive) return;
            if (_isTriggered && oneShot) return;

            // OnDistance 类型 —— 实时检测距离
            if (triggerType == TriggerType.OnDistance && _player != null)
            {
                float dist = Vector3.Distance(transform.position, _player.position);
                float radius = _collider is SphereCollider sc ? sc.radius : 2f;
                if (dist <= radius) Fire();
            }
        }

        /// <summary>
        /// 触发成功 —— 广播事件给 StoryManager
        /// </summary>
        private void Fire()
        {
            if (_isTriggered && oneShot) return;
            // 同帧去重 —— 同一帧内多次调用只生效一次
            if (_lastFireFrame == Time.frameCount) return;
            _lastFireFrame = Time.frameCount;
            _isTriggered = true;

            // 探索互动（flavorText）—— 直接显示旁白，不经过剧情引擎：
            // 广播 OnPlayerTriggerEvent 会被 StoryManager 的触发器解析消费，
            // 探索点不属于剧情链路，跳过广播避免意外推进剧情
            if (!string.IsNullOrEmpty(flavorText))
            {
                // 显示时长按文案长度估算 —— 打字机速度约 30 字/秒，留 1.5 秒余韵
                float duration = Mathf.Max(3f, flavorText.Length / 30f + 1.5f);

                // 冷却到旁白显示完（+0.3s 缓冲）—— 期间 CanInteract=false：
                // 提示自动消失、按 E 不响应，杜绝连按 E 反复重放同一段文案
                _flavorCooldownUntil = Time.time + duration + 0.3f;

                EventBus.Publish(new OnNarrationEvent
                {
                    text = flavorText,
                    duration = duration
                });
                Debug.Log($"[SceneTriggerable] 探索互动 '{triggerId}' 显示文案 {duration:F1}s ✓");
                return;
            }

            // 剧情触发器 —— 广播：触发器被激活
            EventBus.Publish(new OnPlayerTriggerEvent { triggerId = triggerId });

            Debug.Log($"[SceneTriggerable] 触发器 '{triggerId}' 已触发 ✓");

            if (oneShot)
            {
                // 禁用自己 —— 等待下一幕 SceneBootstrap 重新激活（或连续空间重置后复活）
                _isActive = false;
                enabled = false;
                _activated = false;   // 解除幂等守卫 —— 允许下一次 Activate 重新订阅
                _unsubActivate?.Invoke();
                _unsubActivate = null;
                _unsubInteractEvt?.Invoke();
                _unsubInteractEvt = null;
            }
        }

        /// <summary>
        /// 重置触发状态 —— SceneManager 连续空间复用场景时调用：
        /// 幕循环重播（如《夜班》act_sleep2 → act_01_wake）需要一次性触发器
        /// 恢复"未触发"状态，随后调 Activate() 完整复活（重新订阅）。
        /// 只重置状态不动 enabled —— 已禁用的由剧情激活指令重新启用
        /// </summary>
        public void ResetTriggerState()
        {
            _isTriggered = false;
            _isActive = false;
            _activated = false;
            _unsubActivate?.Invoke();
            _unsubActivate = null;
            _unsubInteractEvt?.Invoke();
            _unsubInteractEvt = null;
        }

        // ================================================================
        // IInteractable 实现 —— 接入 PlayerInteractor 准星提示系统
        // 使 InteractHint 能在玩家瞄准激活的触发区时显示 "[E] xxx"
        // ================================================================

        public string GetInteractPrompt()
        {
            var text = string.IsNullOrEmpty(hintText) ? triggerId : hintText;
            // InteractHint 会自动加 "[E] " 前缀 —— 提示文案自带的 "[E]" 去掉避免重复
            return text.Replace(" [E]", "").Replace("[E] ", "");
        }

        public bool CanInteract()
        {
            if (!_isActive) return false;
            // 剧情触发器必须已激活且未触发过；探索互动激活即可（可重复）
            if (oneShot && _isTriggered) return false;
            // 探索旁白显示期间 —— 冷却中不可交互（提示随之消失，
            // 显示完自动恢复，玩家能再次查看）
            if (Time.time < _flavorCooldownUntil) return false;
            return true;
        }

        public void Interact(GameObject player)
        {
            if (triggerType != TriggerType.OnInteract) return;
            Fire();
        }
    }
}
