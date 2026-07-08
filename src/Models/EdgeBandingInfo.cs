// ============================================================================
// EdgeBandingInfo.cs
// 封边信息 — 完整模型
//
// 整合自 SP-01 设计文档 + SP-06 实际使用字段
// 版本: v7.0
// ============================================================================

using System.Collections.Generic;

namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 封边信息 — 包含各边封边详情、总长度、厚度和颜色。
    /// </summary>
    public class EdgeBandingInfo
    {
        /// <summary>长边封边描述（上/下）</summary>
        public string LongEdge { get; set; }

        /// <summary>短边封边描述（左/右）</summary>
        public string ShortEdge { get; set; }

        /// <summary>封边长度偏差 (%)</summary>
        public double LengthDeviation { get; set; }

        /// <summary>封边总长度 (mm)</summary>
        public double TotalLength { get; set; }

        /// <summary>封边厚度 (mm)</summary>
        public double Thickness { get; set; }

        /// <summary>封边颜色</summary>
        public string Color { get; set; }

        /// <summary>各边封边详情列表</summary>
        public List<EdgeBandDetail> Edges { get; set; } = new List<EdgeBandDetail>();
    }

    /// <summary>
    /// 单条封边详情
    /// </summary>
    public class EdgeBandDetail
    {
        /// <summary>边位置</summary>
        public EdgePosition Position { get; set; }

        /// <summary>封边长度 (mm)</summary>
        public double Length { get; set; }

        /// <summary>封边厚度 (mm)</summary>
        public double Thickness { get; set; }

        /// <summary>封边材料描述</summary>
        public string Material { get; set; }
    }

    /// <summary>
    /// 封边位置枚举
    /// </summary>
    public enum EdgePosition
    {
        /// <summary>上边（+Y 长边）</summary>
        Top = 0,

        /// <summary>下边（-Y 长边）</summary>
        Bottom = 1,

        /// <summary>左边（-X 短边）</summary>
        Left = 2,

        /// <summary>右边（+X 短边）</summary>
        Right = 3
    }
}
