// ============================================================================
// BOMResult.cs
// 最终 BOM 结果 — 完整模型
//
// 整合自 SP-01 设计文档 + SP-05/SP-06 实际使用字段
// 版本: v7.0
// ============================================================================

using System;
using System.Collections.Generic;
using Rhino;

namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 最终 BOM 结果 — 包含板件、五金件、校验结果、成本等完整数据。
    /// </summary>
    public class BOMResult
    {
        // ── SP-01 设计字段 ──

        /// <summary>板件列表</summary>
        public List<PanelInfo> Panels { get; set; } = new List<PanelInfo>();

        /// <summary>五金件列表</summary>
        public List<HardwareInfo> HardwareItems { get; set; } = new List<HardwareInfo>();

        /// <summary>校验结果列表</summary>
        public List<ValidationResult> ValidationResults { get; set; } = new List<ValidationResult>();

        /// <summary>模型单位信息</summary>
        public UnitSystem OriginalUnit { get; set; }

        /// <summary>单位转换因子（到 mm）</summary>
        public double UnitScaleFactor { get; set; } = 1.0;

        /// <summary>总耗时</summary>
        public TimeSpan ElapsedTime { get; set; }

        /// <summary>分类统计</summary>
        public ClassificationSummary ClassificationSummary { get; set; }

        /// <summary>正面定义（全局 + 逐块覆盖）</summary>
        public FaceDefinition FaceDefinition { get; set; }

        // ── SP-05/SP-06 扩展字段 ──

        /// <summary>
        /// 五金件列表（兼容别名）。
        /// 与 HardwareItems 同步：设置任一方，另一方自动更新。
        /// </summary>
        [Obsolete("请使用 HardwareItems 代替。此属性仅为向后兼容保留。")]
        public List<HardwareInfo> Hardwares
        {
            get => HardwareItems;
            set => HardwareItems = value;
        }

        /// <summary>聚合校验结果（合并所有 ValidationResult）</summary>
        public ValidationResult Validation { get; set; }

        /// <summary>板件行项目列表（用于 Excel 导出）</summary>
        public List<BOMRow> PanelRows { get; set; } = new List<BOMRow>();

        /// <summary>五金行项目列表（用于 Excel 导出）</summary>
        public List<BOMRow> HardwareRows { get; set; } = new List<BOMRow>();

        /// <summary>成本汇总</summary>
        public CostSummary Cost { get; set; }

        /// <summary>BOM 生成时间</summary>
        public DateTime GeneratedAt { get; set; }

        /// <summary>插件版本号</summary>
        public string PluginVersion { get; set; }

        /// <summary>柜体编号</summary>
        public string CabinetNumber { get; set; }

        /// <summary>源文件路径</summary>
        public string SourceFile { get; set; }
    }

    /// <summary>
    /// BOM 行项目 — 用于 Excel 导出的通用行数据结构。
    /// </summary>
    public class BOMRow
    {
        /// <summary>序号</summary>
        public string Sequence { get; set; }

        /// <summary>工艺编码</summary>
        public string Code { get; set; }

        /// <summary>名称</summary>
        public string Name { get; set; }

        /// <summary>材质</summary>
        public string Material { get; set; }

        /// <summary>长度 (mm)</summary>
        public double Length { get; set; }

        /// <summary>宽度 (mm)</summary>
        public double Width { get; set; }

        /// <summary>厚度 (mm)</summary>
        public double Thickness { get; set; }

        /// <summary>面积 (m²)</summary>
        public double Area { get; set; }

        /// <summary>体积 (m³)</summary>
        public double Volume { get; set; }

        /// <summary>密度 (kg/m³)</summary>
        public double Density { get; set; }

        /// <summary>重量 (kg)</summary>
        public double Weight { get; set; }

        /// <summary>数量</summary>
        public int Quantity { get; set; }

        /// <summary>封边描述</summary>
        public string EdgeBanding { get; set; }

        /// <summary>备注</summary>
        public string Remark { get; set; }
    }

    /// <summary>
    /// 成本汇总
    /// </summary>
    public class CostSummary
    {
        /// <summary>货币单位（默认 CNY）</summary>
        public string Currency { get; set; } = "CNY";

        /// <summary>总成本</summary>
        public decimal TotalCost { get; set; }

        /// <summary>板材总成本</summary>
        public decimal TotalMaterialCost { get; set; }

        /// <summary>五金件总成本</summary>
        public decimal TotalHardwareCost { get; set; }

        /// <summary>封边总成本</summary>
        public decimal EdgeBandingCost { get; set; }

        /// <summary>加工费</summary>
        public decimal ProcessingFee { get; set; }

        /// <summary>损耗成本</summary>
        public decimal WasteCost { get; set; }

        /// <summary>人工成本</summary>
        public decimal TotalLaborCost { get; set; }

        /// <summary>成本明细（可选）</summary>
        public Dictionary<string, decimal> CostBreakdown { get; set; }
            = new Dictionary<string, decimal>();
    }
}
