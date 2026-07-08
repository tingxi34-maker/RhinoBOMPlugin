using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Interfaces
{
    /// <summary>
    /// 诊断日志接口 — 提供结构化的日志输出功能。
    /// 所有日志方法必须安全降级（不抛异常），失败时静默跳过。
    /// </summary>
    public interface IDiagnosticsLogger
    {
        /// <summary>
        /// 输出信息级别日志（默认颜色）。
        /// </summary>
        /// <param name="tag">模块标签（如 "Pipeline", "Classifier"）。</param>
        /// <param name="message">日志消息。</param>
        void Info(string tag, string message);

        /// <summary>
        /// 输出警告级别日志（Rhino 命令行橙色）。
        /// </summary>
        /// <param name="tag">模块标签。</param>
        /// <param name="message">日志消息。</param>
        void Warning(string tag, string message);

        /// <summary>
        /// 输出错误级别日志（Rhino 命令行红色）。
        /// </summary>
        /// <param name="tag">模块标签。</param>
        /// <param name="message">日志消息。</param>
        void Error(string tag, string message);

        /// <summary>
        /// 输出分类汇总格式化日志（表格线 + 统计项）。
        /// 格式与 SP-07 §3.1 中示例一致。
        /// </summary>
        /// <param name="summary">分类统计摘要。</param>
        void LogClassificationSummary(ClassificationSummary summary);

        /// <summary>
        /// 输出几何体诊断信息。
        /// 对退化几何体/平面几何体/非等比缩放/镜像分别输出正确级别的日志。
        /// </summary>
        /// <param name="item">待诊断的几何体项。</param>
        void LogGeometryDiagnostics(ExplodeResultItem item);
    }
}
