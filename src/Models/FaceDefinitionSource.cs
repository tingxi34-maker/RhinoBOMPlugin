namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 正面定义来源枚举 — 标识板件正面法线的确定方式。
    /// </summary>
    public enum FaceDefinitionSource
    {
        /// <summary>全局两点定义（默认方式，由用户点击的两个点确定产品正面方向）</summary>
        Global = 0,

        /// <summary>用户逐块覆盖定义（为特定板件单独指定正面方向）</summary>
        Override = 1
    }
}
