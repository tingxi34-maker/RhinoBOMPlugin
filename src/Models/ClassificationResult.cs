using System;
using System.Collections.Generic;
using System.Linq;

namespace RhinoBOMPlugin.Models
{
    // ========================================================================
    // ClassificationCategory — 分类结果枚举
    // ========================================================================

    /// <summary>
    /// 分类结果枚举 — 对象分类器对每个几何体的最终判定。
    /// </summary>
    public enum ClassificationCategory
    {
        /// <summary>板件 — 体积 &gt; PanelVolumeThreshold，或灰色地带且最长边 ≥ 80mm</summary>
        Panel,

        /// <summary>五金件 — 体积 &lt; HardwareVolumeThreshold，或灰色地带且最长边 &lt; 80mm</summary>
        Hardware,

        /// <summary>已忽略 — 退化几何体（零维）或输入为 null</summary>
        Ignored
    }

    // ========================================================================
    // ClassificationReason — 分类原因枚举
    // ========================================================================

    /// <summary>
    /// 分类原因枚举 — 解释分类器做出特定判定的依据。
    /// 用于诊断日志输出和单元测试断言。
    /// </summary>
    public enum ClassificationReason
    {
        /// <summary>体积超过板件阈值 → 判定为板件</summary>
        VolumeAbovePanelThreshold,

        /// <summary>体积低于五金阈值 → 判定为五金件</summary>
        VolumeBelowHardwareThreshold,

        /// <summary>灰色地带 + 最长边 ≥ 80mm → 判定为板件</summary>
        GreyZoneLongEdge,

        /// <summary>灰色地带 + 最长边 &lt; 80mm → 判定为五金件</summary>
        GreyZoneShortEdge,

        /// <summary>退化几何体（包围盒体积为零或某维 &lt; epsilon）→ 忽略</summary>
        DegenerateGeometry,

        /// <summary>输入项为 null → 忽略</summary>
        NullItem,

        /// <summary>包围盒数据缺失且估算失败 → 忽略</summary>
        BBoxExtractionFailed,

        /// <summary>平面几何体（IsPlanar=true，零厚度）→ 强制分类为五金件</summary>
        PlanarGeometry,

        // ── v7.1 元信息匹配 ──

        /// <summary>图层名匹配五金件关键词 → 判定为五金件</summary>
        MetadataLayerMatch,

        /// <summary>块名匹配已知五金件库 → 判定为五金件</summary>
        MetadataBlockMatch,

        /// <summary>材质名匹配金属类 → 判定为五金件</summary>
        MetadataMaterialMatch,

        /// <summary>对象名匹配五金件关键词 → 判定为五金件</summary>
        MetadataObjectNameMatch
    }

    // ========================================================================
    // ClassificationDetail<TItem> — 单项分类明细
    // ========================================================================

    /// <summary>
    /// 单项分类明细 — 记录每个输入项的分类结果、原因及几何参数。
    /// <para>
    /// <typeparamref name="TItem"/> 为输入项类型，通常为 <see cref="ExplodeResultItem"/>。
    /// 使用泛型便于单元测试使用假数据构造实例。
    /// </para>
    /// </summary>
    /// <typeparam name="TItem">输入几何体项的类型。</typeparam>
    public class ClassificationDetail<TItem>
    {
        /// <summary>原始输入项引用。</summary>
        public TItem Item { get; set; }

        /// <summary>最终分类结果。</summary>
        public ClassificationCategory Category { get; set; }

        /// <summary>分类原因（用于诊断日志和测试断言）。</summary>
        public ClassificationReason Reason { get; set; }

        /// <summary>包围盒体积 (mm³)。<see cref="double.NaN"/> 表示无法计算。</summary>
        public double Volume { get; set; }

        /// <summary>包围盒最长边 (mm)。<see cref="double.NaN"/> 表示无法计算。</summary>
        public double MaxEdge { get; set; }

        /// <summary>包围盒最短边 (mm)。<see cref="double.NaN"/> 表示无法计算。</summary>
        public double MinEdge { get; set; }

        /// <summary>
        /// 来源项索引（对应输入列表中的位置），用于回溯定位。
        /// -1 表示无对应索引（如 null 输入项）。
        /// </summary>
        public int SourceIndex { get; set; } = -1;
    }

    // ========================================================================
    // ClassifierOutput — 分类结果集合
    // ========================================================================

    /// <summary>
    /// 分类结果集合 — 汇总所有分类明细，提供板件/五金件/忽略项的分组视图和统计信息。
    /// <para>
    /// 注意：此类名为 <c>ClassifierOutput</c> 以避免与 v6.0
    /// <c>RhinoBOMPlugin.Core.ClassificationResult</c> 内部结构冲突。
    /// </para>
    /// </summary>
    public class ClassifierOutput
    {
        // ─── 分类明细列表 ──────────────────────────────────

        /// <summary>所有输入项的分类明细（含板件、五金件和忽略项）。</summary>
        public List<ClassificationDetail<ExplodeResultItem>> Details { get; set; }
            = new List<ClassificationDetail<ExplodeResultItem>>();

        // ─── 分组视图（只读投影） ─────────────────────────

        /// <summary>分类为板件的明细列表。</summary>
        public IEnumerable<ClassificationDetail<ExplodeResultItem>> Panels
            => Details.Where(d => d.Category == ClassificationCategory.Panel);

        /// <summary>分类为五金件的明细列表。</summary>
        public IEnumerable<ClassificationDetail<ExplodeResultItem>> Hardwares
            => Details.Where(d => d.Category == ClassificationCategory.Hardware);

        /// <summary>被忽略的明细列表（退化/null/提取失败）。</summary>
        public IEnumerable<ClassificationDetail<ExplodeResultItem>> Ignored
            => Details.Where(d => d.Category == ClassificationCategory.Ignored);

        // ─── 统计信息 ─────────────────────────────────────

        /// <summary>板件数量。</summary>
        public int PanelCount => Details.Count(d => d.Category == ClassificationCategory.Panel);

        /// <summary>五金件数量。</summary>
        public int HardwareCount => Details.Count(d => d.Category == ClassificationCategory.Hardware);

        /// <summary>忽略项数量。</summary>
        public int IgnoredCount => Details.Count(d => d.Category == ClassificationCategory.Ignored);

        /// <summary>灰色地带总项数（原因属于灰色地带判定的项）。</summary>
        public int GreyZoneCount => Details.Count(d =>
            d.Reason == ClassificationReason.GreyZoneLongEdge ||
            d.Reason == ClassificationReason.GreyZoneShortEdge);

        /// <summary>灰色地带中判定为板件的数量。</summary>
        public int GreyZoneAsPanelCount => Details.Count(d =>
            d.Reason == ClassificationReason.GreyZoneLongEdge);

        /// <summary>灰色地带中判定为五金件的数量。</summary>
        public int GreyZoneAsHardwareCount => Details.Count(d =>
            d.Reason == ClassificationReason.GreyZoneShortEdge);

        /// <summary>所有输入项的总体积 (mm³)。</summary>
        public double TotalVolume => Details.Sum(d => double.IsNaN(d.Volume) ? 0 : d.Volume);

        /// <summary>板件总体积 (mm³)。</summary>
        public double TotalPanelVolume
            => Panels.Sum(d => double.IsNaN(d.Volume) ? 0 : d.Volume);

        /// <summary>五金件总体积 (mm³)。</summary>
        public double TotalHardwareVolume
            => Hardwares.Sum(d => double.IsNaN(d.Volume) ? 0 : d.Volume);

        /// <summary>
        /// 转换为 <see cref="ClassificationSummary"/> 统计摘要。
        /// </summary>
        public ClassificationSummary ToSummary()
        {
            var validVolumes = Details.Where(d => !double.IsNaN(d.Volume)).Select(d => d.Volume).ToList();

            return new ClassificationSummary
            {
                TotalItems          = Details.Count,
                PanelCount          = PanelCount,
                HardwareCount       = HardwareCount,
                GreyZoneCount       = GreyZoneCount,
                TotalPanelVolume    = TotalPanelVolume,
                TotalHardwareVolume = TotalHardwareVolume,
                MinVolume           = validVolumes.Count > 0 ? validVolumes.Min() : 0,
                MaxVolume           = validVolumes.Count > 0 ? validVolumes.Max() : 0
            };
        }
    }

    // ========================================================================
    // ThicknessSnapResult — 板厚吸附结果
    // ========================================================================

    /// <summary>
    /// 行业板厚吸附结果 — 描述原始厚度与最近标准厚度的匹配情况。
    /// </summary>
    public class ThicknessSnapResult
    {
        /// <summary>原始测量厚度 (mm)。</summary>
        public double RawThickness { get; set; }

        /// <summary>吸附后的标称厚度 (mm)。若未匹配则为 <see cref="RawThickness"/>。</summary>
        public double SnappedThickness { get; set; }

        /// <summary>偏差绝对值 (mm) = |RawThickness - SnappedThickness|。</summary>
        public double Deviation { get; set; }

        /// <summary>是否在容差内成功吸附。</summary>
        public bool Snapped { get; set; }

        /// <summary>匹配到的标准板厚描述（如 "18mm刨花板/多层板/密度板"）。未匹配时为空。</summary>
        public string MatchedDescription { get; set; } = string.Empty;

        /// <summary>
        /// 建议材质。未匹配或匹配到多种材质时为空字符串。
        /// SP-09: "非标板厚 → SuggestedMaterial 留空"。
        /// </summary>
        public string SuggestedMaterial { get; set; } = string.Empty;

        /// <summary>匹配到的标准板厚对象（可为 null）。</summary>
        public StandardThickness MatchedStandard { get; set; }
    }
}
