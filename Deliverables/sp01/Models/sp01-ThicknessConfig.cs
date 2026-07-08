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
        /// 默认包含 12 种单板厚度和 7 种假边组合。
        /// </summary>
        public List<StandardThickness> StandardThicknesses { get; set; } = BuildDefaults();

        /// <summary>
        /// 构建默认标准板厚列表。
        /// </summary>
        /// <returns>包含所有标准板厚定义的列表。</returns>
        private static List<StandardThickness> BuildDefaults()
        {
            return new List<StandardThickness>
            {
                // ── 单板 ──
                new StandardThickness { Thickness = 3,    Materials = MaterialType.MDF,
                    Description = "3mm密度板" },
                new StandardThickness { Thickness = 3.5,  Materials = MaterialType.MDF,
                    Description = "3.5mm密度板" },
                new StandardThickness { Thickness = 5,    Materials = MaterialType.MDF,
                    Description = "5mm密度板" },
                new StandardThickness { Thickness = 8,    Materials = MaterialType.MDF,
                    Description = "8mm密度板" },
                new StandardThickness { Thickness = 9,    Materials = MaterialType.ParticleBoard,
                    Description = "9mm刨花板" },
                new StandardThickness { Thickness = 12,   Materials = MaterialType.ParticleBoard | MaterialType.MDF,
                    Description = "12mm刨花板/密度板" },
                new StandardThickness { Thickness = 15,   Materials = MaterialType.ParticleBoard | MaterialType.MDF,
                    Description = "15mm刨花板/密度板" },
                new StandardThickness { Thickness = 16,   Materials = MaterialType.ParticleBoard | MaterialType.Plywood | MaterialType.MDF,
                    Description = "16mm刨花板/多层板/密度板" },
                new StandardThickness { Thickness = 18,   Materials = MaterialType.ParticleBoard | MaterialType.Plywood | MaterialType.MDF,
                    Description = "18mm刨花板/多层板/密度板" },
                new StandardThickness { Thickness = 20,   Materials = MaterialType.MDF,
                    Description = "20mm密度板" },
                new StandardThickness { Thickness = 22,   Materials = MaterialType.MDF,
                    Description = "22mm密度板" },
                new StandardThickness { Thickness = 25,   Materials = MaterialType.ParticleBoard | MaterialType.Plywood | MaterialType.MDF,
                    Description = "25mm刨花板/多层板/密度板" },

                // ── 假边 ──
                new StandardThickness { Thickness = 13,   Materials = MaterialType.MDF | MaterialType.ParticleBoard,
                    IsFalseEdge = true, FalseEdgeComposition = (5, 8),
                    Description = "5+8=13假边" },
                new StandardThickness { Thickness = 24,   Materials = MaterialType.ParticleBoard | MaterialType.MDF,
                    IsFalseEdge = true, FalseEdgeComposition = (12, 12),
                    Description = "12+12=24假边" },
                new StandardThickness { Thickness = 27,   Materials = MaterialType.ParticleBoard | MaterialType.MDF,
                    IsFalseEdge = true, FalseEdgeComposition = (12, 15),
                    Description = "12+15=27假边" },
                new StandardThickness { Thickness = 30,   Materials = MaterialType.ParticleBoard | MaterialType.MDF,
                    IsFalseEdge = true, FalseEdgeComposition = (12, 18),
                    Description = "12+18=30假边" },
                new StandardThickness { Thickness = 30,   Materials = MaterialType.ParticleBoard | MaterialType.MDF,
                    IsFalseEdge = true, FalseEdgeComposition = (15, 15),
                    Description = "15+15=30假边" },
                new StandardThickness { Thickness = 32,   Materials = MaterialType.ParticleBoard | MaterialType.MDF,
                    IsFalseEdge = true, FalseEdgeComposition = (15, 18),
                    Description = "15+18=32假边" },
                new StandardThickness { Thickness = 36,   Materials = MaterialType.ParticleBoard | MaterialType.MDF,
                    IsFalseEdge = true, FalseEdgeComposition = (18, 18),
                    Description = "18+18=36假边" },
            };
        }
    }
}
