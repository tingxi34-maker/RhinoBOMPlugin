namespace RhinoBOMPlugin
{
    /// <summary>
    /// 全局常量 — 集中管理分类阈值、校验阈值、封边容差等硬编码参数。
    /// v7.0 版本使用硬编码常量（Constants），v8.0 计划迁移至可配置化（AppConfig 优先）。
    /// <para>
    /// 所有长度单位为 mm，体积单位为 mm³，除非另有说明。
    /// </para>
    /// </summary>
    public static class Constants
    {
        // ====================================================================
        // 分类阈值 (mm³ / mm)
        // ====================================================================

        /// <summary>板件最小体积阈值 (0.5 升 = 500,000 mm³)。
        /// 体积 > 此值无条件分类为板件。</summary>
        public const double PanelVolumeThreshold = 500_000;

        /// <summary>五金件最大体积阈值 (0.05 升 = 50,000 mm³)。
        /// 体积 &lt; 此值无条件分类为五金件。</summary>
        public const double HardwareVolumeThreshold = 50_000;

        /// <summary>灰色地带边长判定阈值 (mm)。
        /// 灰色地带（50,000 ~ 500,000 mm³）内最长边 ≥ 此值判定为板件，否则五金。</summary>
        public const double GreyZoneEdgeThreshold = 80;

        // ====================================================================
        // 校验阈值
        // ====================================================================

        /// <summary>板件最大长度告警 (mm)。超过此值触发超长告警。</summary>
        public const double OVERSIZE_LENGTH = 6000;

        /// <summary>板件最大宽度告警 (mm)。超过此值触发超宽告警。</summary>
        public const double OVERSIZE_WIDTH = 3000;

        /// <summary>退化判定 epsilon。包围盒三轴跨度全 &lt; 此值判定为零维/点对象。</summary>
        public const double DEGENERATE_EPSILON = 1e-9;

        /// <summary>最小加工宽度 (mm)。板件宽度 &lt; 此值触发加工困难告警。</summary>
        public const double MIN_MACHINING_WIDTH = 45;

        /// <summary>钻孔最小板宽 (mm)。板件宽度 &lt; 此值且需钻孔时触发告警。</summary>
        public const double MIN_DRILL_WIDTH = 50;

        /// <summary>过短长度告警 (mm)。板件长度 &lt; 此值触发过短告警。</summary>
        public const double SHORT_LENGTH_WARNING = 80;

        // ====================================================================
        // 封边偏差告警阈值
        // ====================================================================

        /// <summary>封边长度偏差告警阈值 (5%)。
        /// 封边实际长度与理论长度偏差 ≥ 此比例时触发告警。</summary>
        public const double EDGE_BAND_DEVIATION_WARNING = 0.05;

        // ====================================================================
        // 非等比缩放判定阈值
        // ====================================================================

        /// <summary>非等比缩放判定阈值 (1%)。
        /// 三轴缩放因子偏差 ≥ 此比例时标记为非等比缩放。</summary>
        public const double NON_UNIFORM_SCALE_TOLERANCE = 0.01;
    }
}
