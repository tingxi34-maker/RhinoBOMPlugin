using System.Collections.Generic;

namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 分类统计摘要 — 汇总对象分类阶段的统计信息，
    /// 用于诊断日志输出和 BOM 结果报告。
    /// </summary>
    public class ClassificationSummary
    {
        /// <summary>参与分类的总项目数（板件 + 五金 + 灰色地带）</summary>
        public int TotalItems { get; set; }

        /// <summary>被分类为板件的数量</summary>
        public int PanelCount { get; set; }

        /// <summary>被分类为五金件的数量</summary>
        public int HardwareCount { get; set; }

        /// <summary>灰色地带项目数量（体积在 50,000 ~ 500,000 mm³ 之间）</summary>
        public int GreyZoneCount { get; set; }

        /// <summary>所有板件的总体积 (mm³)</summary>
        public double TotalPanelVolume { get; set; }

        /// <summary>所有五金件的总体积 (mm³)</summary>
        public double TotalHardwareVolume { get; set; }

        /// <summary>所有项目中的最小体积 (mm³)</summary>
        public double MinVolume { get; set; }

        /// <summary>所有项目中的最大体积 (mm³)</summary>
        public double MaxVolume { get; set; }

        /// <summary>
        /// 包围盒来源分布 — 统计各 <see cref="BoundingBoxSource"/> 类型的数量。
        /// 用于诊断包围盒提取质量问题。
        /// </summary>
        public Dictionary<BoundingBoxSource, int> BoundingBoxSourceDistribution { get; set; }
            = new Dictionary<BoundingBoxSource, int>();
    }
}
