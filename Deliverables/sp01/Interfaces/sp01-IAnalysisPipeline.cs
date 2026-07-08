using System;
using System.Threading;
using Rhino;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Interfaces
{
    /// <summary>
    /// 分析管线接口 — 编排 15 阶段流水线，
    /// 从用户选择到最终 BOM 结果的完整处理流程。
    /// <para>
    /// 管线阶段：块爆炸 → 分类 → 正面定义 → 命名 → 五金配置 → 材质应用 →
    /// 假边检测 → 缓存检查 → 孔位/封边平行分析 → 排孔检测 → 槽位分析 →
    /// BOM 校验 → BOM 生成 → 成本计算 → 尺寸校验
    /// </para>
    /// </summary>
    public interface IAnalysisPipeline
    {
        /// <summary>
        /// 执行完整的分析管线。
        /// </summary>
        /// <param name="selectedObjects">用户选择的 Rhino 对象。</param>
        /// <param name="progress">进度回调 (0.0 ~ 1.0)。可为 null。</param>
        /// <param name="cancellationToken">取消令牌。支持任意阶段取消。</param>
        /// <returns>完整的 BOM 结果。</returns>
        System.Threading.Tasks.Task<BOMResult> RunAsync(
            RhinoObject[] selectedObjects,
            IProgress<double> progress,
            CancellationToken cancellationToken);
    }
}
