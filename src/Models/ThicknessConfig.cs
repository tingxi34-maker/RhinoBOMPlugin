using System.Collections.Generic;

namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 板厚配置 — 包含标准板厚列表和吸附容差参数。
    /// 用于对象分类阶段的板厚吸附和材质分配。
    /// </summary>
    public class ThicknessConfig
    {
        /// <summary>
        /// 吸附容差 (mm)。实测厚度与标准厚度偏差 ≤ 此值时，吸附到该标准厚度。
        /// 默认 0.5 mm。
        /// </summary>
        public double SnapTolerance { get; set; } = 0.5;

        /// <summary>
        /// 标准板厚列表（含单板 + 假边）。
        /// </summary>
        public List<StandardThickness> StandardThicknesses { get; set; } = BuildDefaults();

        /// <summary>
        /// 构建默认标准板厚列表。
        /// 涵盖：单板厚度（2.8/3/5/8/9/12/15/16/18/20/22/25mm）
        ///       假边组合（5+8/12+12/12+15/12+18/15+15/18+18mm）
        /// </summary>
        private static List<StandardThickness> BuildDefaults()
        {
            return new List<StandardThickness>
            {
                // ── 常规单板 ──
                new StandardThickness { Thickness = 2.8,  Materials = MaterialType.MDF,
                    Description = "2.8mm MDF 密度板" },
                new StandardThickness { Thickness = 3,    Materials = MaterialType.MDF,
                    Description = "3mm MDF 密度板" },
                new StandardThickness { Thickness = 5,    Materials = MaterialType.MDF | MaterialType.Plywood,
                    Description = "5mm MDF/多层板" },
                new StandardThickness { Thickness = 8,    Materials = MaterialType.MDF | MaterialType.ParticleBoard,
                    Description = "8mm MDF/刨花板" },
                new StandardThickness { Thickness = 9,    Materials = MaterialType.MDF | MaterialType.ParticleBoard | MaterialType.Plywood,
                    Description = "9mm MDF/刨花板/多层板" },
                new StandardThickness { Thickness = 12,   Materials = MaterialType.MDF | MaterialType.ParticleBoard | MaterialType.Plywood,
                    Description = "12mm MDF/刨花板/多层板" },
                new StandardThickness { Thickness = 15,   Materials = MaterialType.MDF | MaterialType.ParticleBoard | MaterialType.Plywood,
                    Description = "15mm MDF/刨花板/多层板" },
                new StandardThickness { Thickness = 16,   Materials = MaterialType.MDF | MaterialType.ParticleBoard | MaterialType.Plywood,
                    Description = "16mm MDF/刨花板/多层板" },
                new StandardThickness { Thickness = 18,   Materials = MaterialType.MDF | MaterialType.ParticleBoard | MaterialType.Plywood,
                    Description = "18mm MDF/刨花板/多层板" },
                new StandardThickness { Thickness = 20,   Materials = MaterialType.MDF,
                    Description = "20mm MDF 密度板" },
                new StandardThickness { Thickness = 22,   Materials = MaterialType.MDF,
                    Description = "22mm MDF 密度板" },
                new StandardThickness { Thickness = 25,   Materials = MaterialType.MDF | MaterialType.ParticleBoard | MaterialType.Plywood,
                    Description = "25mm MDF/刨花板/多层板" },

                // ── 假边组合 ─
                new StandardThickness { Thickness = 13,   Materials = MaterialType.MDF,
                    IsFalseEdge = true, FalseEdgeComposition = (5, 8),
                    Description = "5+8=13mm 假边工艺" },
                new StandardThickness { Thickness = 24,   Materials = MaterialType.ParticleBoard | MaterialType.MDF,
                    IsFalseEdge = true, FalseEdgeComposition = (12, 12),
                    Description = "12+12=24mm 假边工艺" },
                new StandardThickness { Thickness = 27,   Materials = MaterialType.ParticleBoard | MaterialType.MDF,
                    IsFalseEdge = true, FalseEdgeComposition = (12, 15),
                    Description = "12+15=27mm 假边工艺" },
                new StandardThickness { Thickness = 30,   Materials = MaterialType.ParticleBoard | MaterialType.MDF,
                    IsFalseEdge = true, FalseEdgeComposition = (12, 18),
                    Description = "12+18=30mm 假边工艺" },
                new StandardThickness { Thickness = 30,   Materials = MaterialType.ParticleBoard | MaterialType.MDF,
                    IsFalseEdge = true, FalseEdgeComposition = (15, 15),
                    Description = "15+15=30mm 假边工艺" },
                new StandardThickness { Thickness = 36,   Materials = MaterialType.ParticleBoard | MaterialType.MDF,
                    IsFalseEdge = true, FalseEdgeComposition = (18, 18),
                    Description = "18+18=36mm 假边工艺" },
            };
        }
    }
}
