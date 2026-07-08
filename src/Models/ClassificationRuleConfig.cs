using System;

namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 分类规则配置 — 集中管理分类阈值与灰色地带参数。
    /// <para>
    /// v7.0 使用 <see cref="Constants"/> 中的硬编码值；
    /// v8.0 计划迁移至 <see cref="Infrastructure.AppConfig"/> 配置优先，
    /// 届时通过 <see cref="FromAppConfig"/> 从 AppConfig 构建实例。
    /// </para>
    /// </summary>
    public class ClassificationRuleConfig
    {
        // ─── 体积阈值 (mm³) ──────────────────────────────────

        /// <summary>
        /// 板件最小体积阈值。
        /// 体积 &gt; 此值 → 直接判定为板件。
        /// 默认 500,000 mm³ (0.5 升)。
        /// </summary>
        public double PanelVolumeThreshold { get; set; }

        /// <summary>
        /// 五金件最大体积阈值。
        /// 体积 &lt; 此值 → 直接判定为五金件。
        /// 默认 50,000 mm³ (0.05 升)。
        /// </summary>
        public double HardwareVolumeThreshold { get; set; }

        // ─── 灰色地带参数 ────────────────────────────────────

        /// <summary>
        /// 灰色地带边长判定阈值 (mm)。
        /// 处于灰色地带（50,000 ~ 500,000 mm³）的几何体：
        /// 最长边 &gt; 此值 → 判定为板件，否则 → 五金件。
        /// 默认 80 mm。
        /// </summary>
        public double GreyZoneEdgeThreshold { get; set; }

        // ─── 退化判定 ────────────────────────────────────────

        /// <summary>
        /// 退化判定 epsilon。
        /// 包围盒任一维度 &lt; 此值时视为零维/退化对象，不参与分类。
        /// 默认 1e-9。
        /// </summary>
        public double DegenerateEpsilon { get; set; }

        // ─── 工厂方法 ────────────────────────────────────────

        /// <summary>
        /// 从全局常量构建默认配置（v7 硬编码值）。
        /// </summary>
        public static ClassificationRuleConfig FromConstants()
        {
            return new ClassificationRuleConfig
            {
                PanelVolumeThreshold    = Constants.PanelVolumeThreshold,       // 500,000 mm³
                HardwareVolumeThreshold = Constants.HardwareVolumeThreshold,    // 50,000 mm³
                GreyZoneEdgeThreshold   = Constants.GreyZoneEdgeThreshold,      // 80 mm
                DegenerateEpsilon       = Constants.DEGENERATE_EPSILON          // 1e-9
            };
        }

        /// <summary>
        /// 从 AppConfig 构建配置（v8 迁移路径）。
        /// AppConfig 中的值优先于 Constants。
        /// </summary>
        /// <param name="appConfig">应用配置实例；若为 null 则回退到常量值。</param>
        public static ClassificationRuleConfig FromAppConfig(Infrastructure.AppConfig appConfig)
        {
            if (appConfig?.Classification == null)
                return FromConstants();

            return new ClassificationRuleConfig
            {
                PanelVolumeThreshold    = appConfig.Classification.PanelVolumeThreshold,
                HardwareVolumeThreshold = appConfig.Classification.HardwareVolumeThreshold,
                GreyZoneEdgeThreshold   = appConfig.Classification.GreyZoneEdgeThreshold,
                DegenerateEpsilon       = Constants.DEGENERATE_EPSILON
            };
        }

        // ─── 校验 ────────────────────────────────────────────

        /// <summary>
        /// 校验配置合理性：确保阈值满足 Hardware &lt; Panel，且所有值为正数。
        /// </summary>
        /// <exception cref="InvalidOperationException">配置不合法时抛出。</exception>
        public void Validate()
        {
            if (PanelVolumeThreshold <= 0)
                throw new InvalidOperationException(
                    $"PanelVolumeThreshold 必须为正数，当前值: {PanelVolumeThreshold}");

            if (HardwareVolumeThreshold <= 0)
                throw new InvalidOperationException(
                    $"HardwareVolumeThreshold 必须为正数，当前值: {HardwareVolumeThreshold}");

            if (HardwareVolumeThreshold >= PanelVolumeThreshold)
                throw new InvalidOperationException(
                    $"HardwareVolumeThreshold ({HardwareVolumeThreshold}) 必须小于 " +
                    $"PanelVolumeThreshold ({PanelVolumeThreshold})，灰色地带区间为空。");

            if (GreyZoneEdgeThreshold <= 0)
                throw new InvalidOperationException(
                    $"GreyZoneEdgeThreshold 必须为正数，当前值: {GreyZoneEdgeThreshold}");

            if (DegenerateEpsilon <= 0)
                throw new InvalidOperationException(
                    $"DegenerateEpsilon 必须为正数，当前值: {DegenerateEpsilon}");
        }
    }
}
