/**
 * VideoSettingsApplier.cs
 * ------------------------------------------------------
 * 画质档位应用 —— 根据 GameSettings.video.qualityTier 应用具体配置
 *
 * 生产级设计：
 *   - 支持 URP RendererFeature/RenderPipelineAsset 的运行时修改
 *   - 每个 QualityTier 对应一组预设配置（MSAA/阴影距离/后处理/纹理分辨率）
 *   - 修改后在 GameSettings 里持久化，下次启动读取
 *   - 兼容 Built-in RP（没有 RenderPipelineAsset 时用 QualitySettings）
 *
 * 注意：URP 的某些设置（如 MSAA）在编辑器里改了需要改回 Play 模式才生效。
 *       运行时改 MSAA 需要 Camera.allowMSAA = true + URP Asset 里 MSAA 设置。
 */

using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Dawn.Core;
using Dawn.Settings;

namespace Dawn.Video
{
    public class VideoSettingsApplier : MonoBehaviour
    {
        // ================================================================
        // 单例
        // ================================================================
        public static VideoSettingsApplier Instance { get; private set; }

        // ================================================================
        // Inspector —— 如果项目用了 URP，把 Renderer 拖到这里
        // ================================================================
        [Header("URP")]
        [Tooltip("URP Renderer 资产 —— 运行时修改它的 MSAA/阴影等")]
        public UniversalRendererData urpRenderer;

        // ================================================================
        // Unity 生命周期
        // ================================================================
        private Action _unsub;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            // 订阅设置变更 —— 存取消闭包
            _unsub = EventBus.Subscribe<OnSettingsChangedEvent>(OnSettingsChanged);
        }

        private void OnDestroy()
        {
            _unsub?.Invoke();
        }

        // ================================================================
        // 设置变更响应
        // ================================================================

        private void OnSettingsChanged(OnSettingsChangedEvent e)
        {
            ApplyQualityTier(e.settings.video.qualityTier);
            ApplyRenderScale(e.settings.video.renderScale);
        }

        // ================================================================
        // 画质档位预设
        // ================================================================

        public void ApplyQualityTier(QualityTier tier)
        {
            // Unity 内置的 Quality Level —— 0=Low, 1=Medium, 2=High, 3=Best, 4=Ultra
            int qualityIndex = Mathf.Clamp((int)tier, 0, 4);
            if (QualitySettings.GetQualityLevel() != qualityIndex)
                QualitySettings.SetQualityLevel(qualityIndex, true);

            // URP 相关 —— 如果拖了 Renderer 资产
            if (urpRenderer != null)
            {
                ApplyURPSettings(tier);
            }

            // Camera MSAA
            var cam = Camera.main;
            if (cam != null)
            {
                cam.allowMSAA = true;
                cam.allowHDR = SettingsManager.Current.video.hdr;
            }
        }

        private void ApplyURPSettings(QualityTier tier)
        {
            // 根据档位设 MSAA
            // MSAA：团结引擎的 URP 版本可能没有 msaaSampleCount 属性
            // 用 QualitySettings 控制 MSAA 级别（Unity 标准 API，所有版本通用）
            QualitySettings.antiAliasing = tier switch
            {
                QualityTier.Low => 1,
                QualityTier.Medium => 2,
                QualityTier.High => 4,
                QualityTier.Ultra => 8,
                _ => 4
            };

            // 阴影距离（QualitySettings 已经设好了，URP Renderer 的阴影级联数也可以在这里改）
        }

        public void ApplyRenderScale(float scale)
        {
            scale = Mathf.Clamp(scale, 0.5f, 2f);

            // 运行时修改 URP Asset 的 RenderScale —— 需要拿到当前的 RenderPipelineAsset
            var urpAsset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urpAsset != null)
            {
                urpAsset.renderScale = scale;
            }
        }
    }
}
