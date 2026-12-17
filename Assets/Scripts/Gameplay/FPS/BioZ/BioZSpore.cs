/**
 * BioZSpore.cs
 * ------------------------------------------------------
 * 生化孢子运行时实体 —— 僵尸侧史诗技能"生化孢子"的专属子系统
 * （文档 §2.3.1 裁剪项落地：实体 + 三阶段进化 + 毒气输入反转）
 *
 * 语义（PRD 原文的项目化口径）：
 *   带技能的僵尸爪击命中玩家 → 头顶挂孢子；全场单孢子，重复挂接 = 刷新阶段计时
 *     阶段1（0-10s）  持续伤害 4/s，孢子绿色
 *     阶段2（10-20s） 持续伤害 8/s，孢子黄色
 *     阶段3（20s 末） 爆裂毒气：80 伤害 + 输入反转 4s（WASD 180° + 水平鼠标镜像），孢子红色一闪即散
 *   宿主死亡 / 转僵尸形态 → 孢子直接消亡（不爆裂 —— 菌体失去活性）
 *
 * 数值单一事实源：BioZConfig 孢子常量区；DoT 走 TakeDamage 无归属重载
 * （2026-11 统一口径：人类形态被任何僵尸侧伤害致死都走感染转化，孢子毒气同样能"挠死转僵尸"；
 *  宿主转僵尸形态后孢子立即消亡，不会误杀僵尸形态玩家）。
 * 视觉 = WhiteboxFactory 自发光小球，无碰撞体、MinimapHidden 层（与 BioZZones 同零资产口径）。
 * 时间基准 = Time.time（卡牌暂停 timeScale=0 时自然冻结，与冷却/回血同规则）。
 */

using UnityEngine;
using Dawn.Scene;   // WhiteboxFactory

namespace Dawn.Gameplay.FPS
{
    public class BioZSpore : MonoBehaviour
    {
        // ---------------- 全场单孢子 ----------------
        static BioZSpore _active;

        Transform _host;
        FpsPlayerController _hostPc;
        float _attachedAt;
        float _dotTimer;
        int _lastStage = -1;
        Renderer _visual;

        /// <summary>挂孢子（重复挂接刷新计时）—— 宿主必须是存活的人类形态玩家</summary>
        public static void Attach(Transform host)
        {
            if (host == null) return;
            var pc = host.GetComponent<FpsPlayerController>();
            if (pc == null || pc.IsDead || pc.IsZombieForm) return;

            // 旧孢子失去宿主活性 —— 新菌体覆盖旧菌体（阶段从头进化）
            if (_active != null) Destroy(_active.gameObject);

            var go = new GameObject("BioZSpore");
            var spore = go.AddComponent<BioZSpore>();
            spore._host = host;
            spore._hostPc = pc;
            spore._attachedAt = Time.time;
            _active = spore;

            Debug.Log("[BioZ] 🦠 生化孢子已附着 —— 20s 内不解决挂孢僵尸将被毒气反噬");
        }

        void OnDestroy()
        {
            if (_active == this) _active = null;
        }

        void Update()
        {
            // 宿主失效（死亡/转僵尸/离场）→ 孢子消亡
            if (_hostPc == null || _host == null || _hostPc.IsDead || _hostPc.IsZombieForm)
            {
                Destroy(gameObject);
                return;
            }

            Vector3 head = _host.position + Vector3.up * 2.2f;
            transform.position = head;

            float elapsed = Time.time - _attachedAt;
            int stage = elapsed < BioZConfig.SporeStageSeconds ? 0
                      : elapsed < BioZConfig.SporeStageSeconds * 2f ? 1 : 2;

            // 阶段切换视觉（绿 → 黄 → 红）
            if (stage != _lastStage)
            {
                _lastStage = stage;
                if (_visual != null)
                    _visual.material.color = stage == 0 ? new Color(0.4f, 0.9f, 0.35f)
                                   : stage == 1 ? new Color(0.95f, 0.8f, 0.2f)
                                                : new Color(0.95f, 0.3f, 0.25f);
            }

            // 阶段3：爆裂毒气 —— 伤害 + 输入反转，孢子随爆裂消散
            if (stage == 2)
            {
                _hostPc.TakeDamage(BioZConfig.SporeBurstDamage, head);
                _hostPc.ApplyInputInvert(BioZConfig.SporeInvertSeconds);
                ZombieFx.Blood(head, Vector3.up, 10, 1f);
                Debug.Log("[BioZ] 💨 孢子爆裂！毒气致输入反转 4s");
                Destroy(gameObject);
                return;
            }

            // 阶段1/2：每秒 DoT（无归属重载；2026-11 统一口径：人类形态致死一律走感染转化）
            _dotTimer += Time.deltaTime;
            if (_dotTimer >= 1f)
            {
                _dotTimer -= 1f;
                float dps = stage == 0 ? BioZConfig.SporeDotStage1 : BioZConfig.SporeDotStage2;
                _hostPc.TakeDamage(dps, head);
            }
        }

        /// <summary>视觉小球 —— 自发光、无碰撞、不进小地图（Attach 后由首帧 Update 定位）</summary>
        void Awake()
        {
            var box = WhiteboxFactory.CreateBox(gameObject, "Spore", PrimitiveType.Sphere,
                Vector3.zero, Vector3.one * 0.35f, new Color(0.4f, 0.9f, 0.35f),
                emissive: true, emissiveIntensity: 1.2f);
            if (box == null) return;
            var col = box.GetComponent<Collider>();
            if (col != null) Destroy(col);
            _visual = box.GetComponent<Renderer>();
            int hidden = LayerMask.NameToLayer("MinimapHidden");
            if (hidden >= 0)
                foreach (var t in box.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = hidden;
            box.transform.SetParent(transform, false);
        }
    }
}
