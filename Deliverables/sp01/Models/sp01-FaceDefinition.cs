using System.Collections.Generic;
using Rhino.Geometry;

namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 正面定义 — 由用户点击的两个点确定产品正面方向。
    /// 支持全局定义和逐块覆盖定义两种模式。
    /// <para>
    /// 全局定义：通过顶面参考点和底面参考点确定产品整体正面方向。
    /// 覆盖定义：为特定板件单独指定正面方向，覆盖全局设定。
    /// </para>
    /// </summary>
    public class FaceDefinition
    {
        /// <summary>
        /// 第 1 点：顶面参考点（世界坐标）。
        /// 通常为用户在产品顶面点击的参考点。
        /// </summary>
        public Point3d TopPoint { get; set; }

        /// <summary>
        /// 第 2 点：底面参考点（世界坐标）。
        /// 通常为用户在产品底面点击的参考点。
        /// </summary>
        public Point3d BottomPoint { get; set; }

        /// <summary>
        /// 方向向量 = TopPoint - BottomPoint（从底指向顶）。
        /// 用于确定产品的"正面"方向，所有板件的正面法线将参考此向量。
        /// </summary>
        public Vector3d Direction { get; set; }

        /// <summary>
        /// 覆盖定义的板件 ID → 该板件独立的顶/底点。
        /// 当某块板件的正面方向与全局定义不同时，通过此字典进行覆盖。
        /// Key 为板件 ID（<see cref="PanelInfo.Id"/>），
        /// Value 为元组 (top, bottom) 分别对应该板件的顶面和底面参考点。
        /// </summary>
        public Dictionary<string, (Point3d top, Point3d bottom)> PanelOverrides { get; set; }
            = new Dictionary<string, (Point3d, Point3d)>();
    }
}
