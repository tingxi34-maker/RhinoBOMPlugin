namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 包围盒计算来源枚举 — 标识包围盒数据的获取方式，
    /// 用于诊断包围盒异常时的根因追溯。
    /// </summary>
    public enum BoundingBoxSource
    {
        /// <summary>直接从几何体提取（最准确，优先级最高）</summary>
        DirectExtraction = 0,

        /// <summary>从 JSON 数据解析（块定义序列化数据的回退方案）</summary>
        JsonParsing = 1,

        /// <summary>从变换矩阵估算（当直接提取和 JSON 均失败时使用）</summary>
        MatrixEstimation = 2,

        /// <summary>提取失败（使用单位立方体估算，数据不可靠）</summary>
        Failed = 3
    }
}
