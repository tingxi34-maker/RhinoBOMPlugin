// ============================================================================
// HardwareInfo.cs
// 五金件信息 — 完整模型
//
// 整合自 SP-01 设计文档 + SP-04/SP-05/SP-06 实际使用字段
// 版本: v7.0
// ============================================================================

using System.Collections.Generic;

namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 五金件信息 — 包含名称、规格、关联板件等完整数据。
    /// </summary>
    public class HardwareInfo
    {
        /// <summary>五金件唯一 ID</summary>
        public string Id { get; set; }

        /// <summary>五金件名称（中文）</summary>
        public string Name { get; set; }

        /// <summary>五金件名称（英文）</summary>
        public string NameEn { get; set; }

        /// <summary>规格描述</summary>
        public string Specification { get; set; }

        /// <summary>数量</summary>
        public int Quantity { get; set; } = 1;

        /// <summary>单价（元）</summary>
        public decimal UnitPrice { get; set; }

        /// <summary>体积 (mm³)</summary>
        public double Volume { get; set; }

        /// <summary>关联的板件 ID 列表</summary>
        public List<string> AssociatedPanelIds { get; set; } = new List<string>();

        /// <summary>匹配到的分类规则名称</summary>
        public string MatchedRule { get; set; }

        /// <summary>包围盒 double[6]: [MinX, MinY, MinZ, MaxX, MaxY, MaxZ]</summary>
        public double[] BoundingBox { get; set; }

        /// <summary>中心坐标 double[3]: [CX, CY, CZ]</summary>
        public double[] Center { get; set; }

        /// <summary>关联板件 ID 的逗号分隔文本（便于 Excel 导出）。</summary>
        public string AssociatedPanelsText
            => AssociatedPanelIds != null && AssociatedPanelIds.Count > 0
                ? string.Join(", ", AssociatedPanelIds)
                : string.Empty;
    }
}
