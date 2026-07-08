// ============================================================================
// PipelineFactory.cs
// DI 组合根 — 统一创建分析管线实例
// ============================================================================

using RhinoBOMPlugin.Core;
using RhinoBOMPlugin.Diagnostics;
using RhinoBOMPlugin.Interfaces;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Infrastructure
{
    /// <summary>
    /// 分析管线工厂 — 统一 DI 组合根。
    /// <para>
    /// MainForm 和 BOMCommand 共享同一个工厂方法，
    /// 避免在多处重复构造管线的依赖链。
    /// </para>
    /// </summary>
    public static class PipelineFactory
    {
        /// <summary>
        /// 创建完整的分析管线实例。
        /// </summary>
        /// <param name="logger">诊断日志记录器；为 null 时创建默认实例。</param>
        /// <param name="appConfig">应用配置；为 null 时使用默认常量值。</param>
        /// <returns>配置完成的 <see cref="IAnalysisPipeline"/> 实例。</returns>
        public static IAnalysisPipeline Create(IDiagnosticsLogger logger = null, AppConfig appConfig = null)
        {
            logger = logger ?? new DiagnosticsLogger(verbose: true);
            var extractor = new GeometryExtractor(logger);
            var converter = new UnitConverter(logger);
            var classifier = ObjectClassifierV7.FromAppConfig(appConfig, logger);
            var faceDefProvider = new FaceDefinitionProvider();
            var validator = new sp06_BOMValidator();
            var generator = new sp06_BOMGenerator();
            var edgeCalculator = new EdgeBandingCalculator();

            return new sp05_AnalysisPipeline(
                extractor, converter, classifier,
                faceDefProvider, logger,
                validator, generator, edgeCalculator);
        }
    }
}
