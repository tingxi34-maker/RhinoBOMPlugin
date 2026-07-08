namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 板件六面枚举 — 本地坐标系下板件的六个面，
    /// 用于封边计算、孔位定位和正面法线分析。
    /// </summary>
    public enum FaceSide
    {
        /// <summary>+X 面（右面）</summary>
        Right = 0,

        /// <summary>-X 面（左面）</summary>
        Left = 1,

        /// <summary>+Y 面（前面）</summary>
        Front = 2,

        /// <summary>-Y 面（后面）</summary>
        Back = 3,

        /// <summary>+Z 面（顶面）</summary>
        Top = 4,

        /// <summary>-Z 面（底面）</summary>
        Bottom = 5
    }
}
