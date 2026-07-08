namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 标准板厚定义 — 包含标称厚度、可用材质、假边信息等。
    /// 用于板厚吸附（将实测厚度四舍五入到最近的标准厚度）。
    /// </summary>
    public class StandardThickness
    {
        /// <summary>
        /// 标称厚度 (mm)。
        /// 对于单板即实际厚度；对于假边为两块板的总厚度（如 12+18=30）。
        /// </summary>
        public double Thickness { get; set; }

        /// <summary>
        /// 可用材质（位标志，可多选）。
        /// 使用 <see cref="MaterialType"/> 的位运算组合，
        /// 如 <c>MaterialType.ParticleBoard | MaterialType.MDF</c> 表示同时适用于刨花板和密度板。
        /// </summary>
        public MaterialType Materials { get; set; }

        /// <summary>
        /// 是否为假边（两块板叠加）。
        /// 假边用于加厚板件边缘的视觉效果，由两块较薄的板叠加而成。
        /// </summary>
        public bool IsFalseEdge { get; set; }

        /// <summary>
        /// 假边组成（如 12+18=30，则 First=12, Second=18）。
        /// 仅当 <see cref="IsFalseEdge"/> 为 <see langword="true"/> 时有值。
        /// </summary>
        public (double first, double second)? FalseEdgeComposition { get; set; }

        /// <summary>
        /// 人类可读描述。
        /// 如 "18mm刨花板/多层板/密度板" 或 "12+18=30假边"。
        /// </summary>
        public string Description { get; set; }
    }
}
