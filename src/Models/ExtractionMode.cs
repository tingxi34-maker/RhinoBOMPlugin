namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 几何体提取来源模式枚举 — 标识几何体数据的获取路径。
    /// </summary>
    public enum ExtractionMode
    {
        /// <summary>从块实例递归爆炸提取（经过逐层变换累积）</summary>
        BlockExplode = 0,

        /// <summary>散件直通（非块实例的普通几何体，直接计算世界包围盒）</summary>
        Direct = 1
    }
}
