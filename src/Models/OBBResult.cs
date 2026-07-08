// ============================================================================
// OBBResult.cs
// 定向包围盒（OBB）计算结果
// ============================================================================

using System;
using System.Linq;
using Rhino.Geometry;

namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// OBB 计算结果。
    /// </summary>
    public class OBBResult
    {
        /// <summary>包围盒中心点</summary>
        public Point3d Center { get; set; }

        /// <summary>三轴方向向量（单位化）</summary>
        public Vector3d[] Axes { get; set; } = new Vector3d[3];

        /// <summary>三轴半尺寸（从中心到面的距离）</summary>
        public double[] HalfExtents { get; set; } = new double[3];

        /// <summary>三轴全尺寸（缓存，避免每次访问分配新数组）</summary>
        private double[] _extents;

        /// <summary>三轴全尺寸</summary>
        public double[] Extents
        {
            get
            {
                if (_extents == null)
                    _extents = new[] { HalfExtents[0] * 2, HalfExtents[1] * 2, HalfExtents[2] * 2 };
                return _extents;
            }
        }

        /// <summary>长度（最长轴）</summary>
        public double Length
        {
            get
            {
                var e = Extents;
                return Math.Max(e[0], Math.Max(e[1], e[2]));
            }
        }

        /// <summary>宽度（中间轴）</summary>
        public double Width
        {
            get
            {
                var e = Extents;
                double a = e[0], b = e[1], c = e[2];
                return (a + b + c) - Math.Max(a, Math.Max(b, c)) - Math.Min(a, Math.Min(b, c));
            }
        }

        /// <summary>厚度（最短轴）</summary>
        public double Thickness
        {
            get
            {
                var e = Extents;
                return Math.Min(e[0], Math.Min(e[1], e[2]));
            }
        }

        /// <summary>体积</summary>
        public double Volume
        {
            get
            {
                var e = HalfExtents;
                return e[0] * 2 * e[1] * 2 * e[2] * 2;
            }
        }
    }
}
