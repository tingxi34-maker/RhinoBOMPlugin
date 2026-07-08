// ============================================================================
// EdgeBandingCalculator.cs
// 封边计算器 — 简化版
//
// 规则（根据用户工艺规范）：
// - 常规板件：四边封0.6mm PVC/ABS
// - 背板（BK）：无封边
// - 门板（DO）：可选1.0mm
//
// 版本: v7.2
// ============================================================================

using System;
using Rhino.Geometry;
using RhinoBOMPlugin.Interfaces;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Core
{
    /// <summary>
    /// 封边计算器 — 简化版。
    /// <para>
    /// 根据板件类型自动分配封边：
    /// - 常规板件：四边封0.6mm
    /// - 背板（BK）：无封边
    /// </para>
    /// </summary>
    public class EdgeBandingCalculator : IEdgeBandingCalculator
    {
        // ====================================================================
        // 常量
        // ====================================================================

        /// <summary>默认封边厚度 (mm)</summary>
        private const double DefaultEdgeThickness = 0.6;

        /// <summary>门板封边厚度 (mm)</summary>
        private const double DoorEdgeThickness = 1.0;

        /// <summary>每条边加工余量 (mm)</summary>
        private const double EdgeAllowance = 30;

        // ====================================================================
        // 公共方法
        // ====================================================================

        /// <summary>
        /// 计算板件的封边信息。
        /// </summary>
        public EdgeBandingInfo Calculate(PanelInfo panel, Vector3d? faceNormal)
        {
            if (panel == null)
            {
                return null;
            }

            // 检查是否为背板（无封边）
            if (IsBackPanel(panel))
            {
                return new EdgeBandingInfo
                {
                    Edges = new System.Collections.Generic.List<EdgeBandDetail>(),
                    TotalLength = 0,
                    Thickness = 0,
                    Color = "",
                    LongEdge = "无封边",
                    ShortEdge = "无封边"
                };
            }

            // 确定封边厚度
            double edgeThickness = IsDoorPanel(panel) ? DoorEdgeThickness : DefaultEdgeThickness;

            // 计算四边封边长度（含加工余量）
            // 公式：每条边 = 板件尺寸 + 30mm 加工余量
            double longEdgeLength = panel.Length;  // 长边 = 板件长度
            double shortEdgeLength = panel.Width;  // 短边 = 板件宽度

            // 每条边的封边带长度（含余量）
            double longEdgeWithAllowance = longEdgeLength + EdgeAllowance;
            double shortEdgeWithAllowance = shortEdgeLength + EdgeAllowance;

            var edges = new System.Collections.Generic.List<EdgeBandDetail>
            {
                // 长边（上下）
                new EdgeBandDetail
                {
                    Position = EdgePosition.Top,
                    Length = longEdgeWithAllowance,
                    Thickness = edgeThickness,
                    Material = "PVC"
                },
                new EdgeBandDetail
                {
                    Position = EdgePosition.Bottom,
                    Length = longEdgeWithAllowance,
                    Thickness = edgeThickness,
                    Material = "PVC"
                },
                // 短边（左右）
                new EdgeBandDetail
                {
                    Position = EdgePosition.Left,
                    Length = shortEdgeWithAllowance,
                    Thickness = edgeThickness,
                    Material = "PVC"
                },
                new EdgeBandDetail
                {
                    Position = EdgePosition.Right,
                    Length = shortEdgeWithAllowance,
                    Thickness = edgeThickness,
                    Material = "PVC"
                }
            };

            // 总封边长度 = (H+30)×2 + (W+30)×2
            double totalLength = (longEdgeWithAllowance * 2) + (shortEdgeWithAllowance * 2);

            return new EdgeBandingInfo
            {
                Edges = edges,
                TotalLength = totalLength,
                Thickness = edgeThickness,
                Color = "",
                LongEdge = $"{longEdgeWithAllowance:F1}mm × 2边",
                ShortEdge = $"{shortEdgeWithAllowance:F1}mm × 2边",
                LengthDeviation = 0  // 简化版无偏差
            };
        }

        // ====================================================================
        // 私有方法
        // ====================================================================

        /// <summary>
        /// 通用板件类型检测方法 — 根据 PartType / Name / LayerName 中的关键词判定。
        /// </summary>
        private static bool MatchesPanelType(PanelInfo panel,
            string partTypeCn, string partTypeEn,
            string nameCode, string nameCn,
            string layerCn, string layerEn)
        {
            // 检查 PartType
            if (!string.IsNullOrEmpty(panel.PartType))
            {
                var pt = panel.PartType;
                if (pt.Contains(partTypeCn) || pt.ToUpper().Contains(partTypeEn))
                    return true;
            }

            // 检查 Name
            if (!string.IsNullOrEmpty(panel.Name))
            {
                var name = panel.Name.ToUpper();
                if (name.Contains(nameCode) || name.StartsWith(nameCode.TrimStart('-') + "-") || name.Contains(nameCn))
                    return true;
            }

            // 检查 LayerName
            if (!string.IsNullOrEmpty(panel.LayerName))
            {
                var layer = panel.LayerName.ToLower();
                if (layer.Contains(layerCn) || layer.Contains(layerEn))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 判断是否为背板（根据名称/类型）。
        /// </summary>
        private bool IsBackPanel(PanelInfo panel)
            => MatchesPanelType(panel, "背板", "BACK", "-BK-", "背板", "背板", "back");

        /// <summary>
        /// 判断是否为门板（根据名称/类型）。
        /// </summary>
        private bool IsDoorPanel(PanelInfo panel)
            => MatchesPanelType(panel, "门板", "DOOR", "-DO-", "门板", "门板", "door");
    }
}
