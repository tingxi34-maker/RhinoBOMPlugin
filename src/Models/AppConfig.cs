// ============================================================================
// AppConfig.cs
// 应用配置 — 包含分类、板厚、导出配置
//
// 版本: v7.0
// ============================================================================

namespace RhinoBOMPlugin.Infrastructure
{
    /// <summary>
    /// 应用配置 — 根配置对象。
    /// v7.0 使用硬编码常量（Constants），v8.0 计划迁移至 AppConfig 配置优先。
    /// </summary>
    public class AppConfig
    {
        /// <summary>分类阈值配置</summary>
        public ClassificationConfig Classification { get; set; } = new ClassificationConfig();

        /// <summary>标准板厚配置</summary>
        public Models.ThicknessConfig Thickness { get; set; } = new Models.ThicknessConfig();

        /// <summary>导出配置</summary>
        public Models.ExportConfig Export { get; set; } = new Models.ExportConfig();
    }

    /// <summary>
    /// 分类阈值配置 — v8.0 将优先使用此配置而非 Constants 硬编码值。
    /// </summary>
    public class ClassificationConfig
    {
        /// <summary>板件最小体积阈值（默认与 Constants.PanelVolumeThreshold 一致）</summary>
        public double PanelVolumeThreshold { get; set; } = 500_000;

        /// <summary>五金件最大体积阈值（默认与 Constants.HardwareVolumeThreshold 一致）</summary>
        public double HardwareVolumeThreshold { get; set; } = 50_000;

        /// <summary>灰色地带边长判定阈值（默认与 Constants.GreyZoneEdgeThreshold 一致）</summary>
        public double GreyZoneEdgeThreshold { get; set; } = 80;
    }
}
