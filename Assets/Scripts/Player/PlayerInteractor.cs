/**
 * PlayerInteractor.cs
 * ------------------------------------------------------
 * 玩家交互检测器 —— 挂在玩家身上，监听 OnPlayerInteractEvent 执行交互
 *
 * 工作流程：
 *   1. 每帧检测范围内最近的可交互对象（GetComponentInChildren<IInteractable>）
 *   2. 高亮提示（UI 显示 "[E] 对话" 之类的文字）
 *   3. 玩家按 E → 触发 OnPlayerInteractEvent → 本组件收到后调 target.Interact()
 *
 * 检测方式：
 *   - 第一人称：从相机位置向视线方向 Raycast
 *   - 第三人称：以玩家为中心 SphereCast 扫范围内的 IInteractable
 *   两种方式都配合 InteractLayer 过滤
 */

using System;
using UnityEngine;
using Dawn.Core;

namespace Dawn.Player
{
    public class PlayerInteractor : MonoBehaviour
    {
        // ================================================================
        // Inspector 配置
        // ================================================================

        [Header("交互检测")]
        [Tooltip("最大交互距离 —— 从 GameConfig 读取")]
        public float interactDistance = 3f;

        [Tooltip("射线/SphereCast 半径")]
        public float castRadius = 0.3f;

        [Tooltip("交互检测 Layer —— 只有这些层上的对象才被检测")]
        public LayerMask interactLayer = ~0;

        [Tooltip("面对判定半角（度）—— 视线未直接命中时，视线方向与此夹角内的对象仍算'面对'。8° ≈ 容忍准星轻微偏移，但背对/看别处绝无提示")]
        public float facingAngle = 8f;

        // ================================================================
        // 运行时
        // ================================================================
        private IInteractable _target;       // 当前锁定的可交互对象
        private Camera _cam;
        private Transform _head;

        // 事件订阅（ViewMode 本类从未订阅，死句柄已删）
        private Action _unsubInteract;

        // ================================================================
        // Unity 生命周期
        // ================================================================

        private void Start()
        {
            _cam = Camera.main;
            _head = transform.Find("HeadAnchor") ?? transform;
            interactDistance = GameConfig.Instance.interactDistance;
            interactLayer = GameConfig.Instance.interactLayer;

            _unsubInteract = EventBus.Subscribe<OnPlayerInteractEvent>(e => TryInteract());
        }

        private void OnDestroy()
        {
            _unsubInteract?.Invoke();
        }

        private void Update()
        {
            UpdateTarget();
        }

        // ================================================================
        // 核心逻辑
        // ================================================================

        /// <summary>
        /// 每帧更新当前可交互目标 —— 必须面对才会提示（成熟第一人称游戏标准交互）
        ///
        /// 判定顺序：
        ///   1) 视线 Raycast 直接命中交互物 → 锁定（最精确的"面对"）
        ///   2) 未命中 → 视线锥形角度检测（facingAngle 半角）：
        ///      视线方向与"玩家→对象"夹角在半角内才算面对。
        ///      夹角最小者胜出（最接近准星方向的候选）。
        ///   3) 都不满足 → 无目标，无提示
        /// </summary>
        private void UpdateTarget()
        {
            IInteractable best = null;
            float bestScore = float.MaxValue;   // 分数：视线命中=距离；锥形=夹角。越小越好

            if (_cam == null) { _target = null; return; }

            Vector3 origin = _cam.transform.position;
            Vector3 forward = _cam.transform.forward;

            // 1) 视线 Raycast —— 准星正对交互物本体
            //    显式 Collide：证物/触发区用的是触发器碰撞体，
            //    不受项目全局 queriesHitTriggers 设置影响，保证检测稳定
            if (Physics.Raycast(origin, forward, out RaycastHit hit, interactDistance, interactLayer,
                QueryTriggerInteraction.Collide))
            {
                var aimed = hit.collider.GetComponentInParent<IInteractable>();
                if (aimed != null && aimed.CanInteract())
                {
                    _target = aimed;
                    return;
                }
            }

            // 2) 视线锥形检测 —— Raycast 打在道具边缘/相邻碰撞体上会 miss，
            //    用角度容忍补救：视线与目标方向夹角 ≤ facingAngle 即算"面对"。
            //    注意没有"范围扫描兜底"——背对/看别处时绝不给提示（用户明确要求）
            var hits = Physics.OverlapSphere(_head.position, interactDistance, interactLayer,
                QueryTriggerInteraction.Collide);
            foreach (var c in hits)
            {
                var candidate = c.GetComponentInParent<IInteractable>();
                if (candidate == null || !candidate.CanInteract()) continue;

                Vector3 toObj = c.transform.position - origin;
                float angle = Vector3.Angle(forward, toObj);
                if (angle > facingAngle) continue;   // 不在视野锥内 —— 不算面对

                if (angle < bestScore)
                {
                    best = candidate;
                    bestScore = angle;
                }
            }

            _target = best;
        }

        /// <summary>
        /// 执行交互 —— 被 OnPlayerInteractEvent 触发
        /// </summary>
        private void TryInteract()
        {
            if (_target != null && _target.CanInteract())
            {
                Debug.Log($"[PlayerInteractor] 交互: {_target.GetType().Name}");
                _target.Interact(gameObject);
            }
        }

        /// <summary>
        /// 获取当前锁定的可交互对象 —— UI 用来显示提示文字
        /// </summary>
        public IInteractable CurrentTarget => _target;

        // 绘制范围辅助 —— 方便编辑器调试
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, interactDistance);
        }
    }
}
